using System;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Mesh
{
    /// <summary>Result of one mesh rebuild, read back from the GPU counters.</summary>
    public readonly struct MeshCounters
    {
        public readonly int Quads;
        public readonly int Indices;
        public readonly int LeavesMeshed;
        public readonly int IndexOverflows;

        /// <summary>Transition-band polygons emitted at LOD seams (included in <see cref="Quads"/>).</summary>
        public readonly int SeamPolygons;
        public readonly int SeamFaces;
        public readonly int SeamEdges;
        public readonly int SeamWelds;
        public readonly int SeamSkips;
        public readonly int SeamActiveCells;

        public MeshCounters(int quads, int indices, int leavesMeshed, int indexOverflows,
            int seamPolygons = 0, int seamFaces = 0, int seamEdges = 0, int seamWelds = 0,
            int seamSkips = 0, int seamActiveCells = 0)
        {
            Quads = quads;
            Indices = indices;
            LeavesMeshed = leavesMeshed;
            IndexOverflows = indexOverflows;
            SeamPolygons = seamPolygons;
            SeamFaces = seamFaces;
            SeamEdges = seamEdges;
            SeamWelds = seamWelds;
            SeamSkips = seamSkips;
            SeamActiveCells = seamActiveCells;
        }

        public int Triangles => Indices / 3;
        public bool IsValid => IndexOverflows == 0;
    }

    /// <summary>
    /// Stage 3: Dual Contouring + QEF over the visible octree leaves.
    ///
    /// The CPU only binds buffers and enqueues three dispatches. Every leaf is meshed by one
    /// thread group that samples the density field (Hermite data), solves one QEF per cell,
    /// places the vertex inside its cell and connects the cells around sign-changing edges.
    /// The result is a vertex buffer, a normal buffer, an index buffer and the indirect draw
    /// arguments - all produced on the GPU. Seams between leaves and LOD levels are Stage 4.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(OctreeManager))]
    [AddComponentMenu("Voxel Planet/Octree Mesh Builder")]
    public sealed class OctreeMeshBuilder : MonoBehaviour
    {
        [SerializeField]
        OctreeMeshSettings _settings = new OctreeMeshSettings();

        [SerializeField]
        bool _logBuilds;

        VoxelPlanetManager _planet;
        OctreeManager _octree;

        ComputeShader _compute;
        int _kReset = -1;
        int _kBuild = -1;
        int _kArgs = -1;

        ComputeBuffer _planetBuffer;
        ComputeBuffer _vertices;
        ComputeBuffer _normals;
        ComputeBuffer _indices;
        ComputeBuffer _counters;
        GraphicsBuffer _args;

        bool _initialized;
        string _failure;
        int _builtUpdateCount = -1;
        int _builtRevision = -1;
        int _builds;
        int _lastRebuildFrame = -1000;
        MeshCounters? _lastCounters;

        public OctreeMeshSettings Settings => _settings;
        public bool IsInitialized => _initialized;
        public bool IsReady => _initialized && _failure == null && _builds > 0;
        public string Failure => _failure;
        public int BuildCount => _builds;
        public int MaxLeaves => _settings.MaxLeaves;
        public int VertexCapacity => _vertices != null ? _vertices.count : 0;
        public int IndexCapacity => _indices != null ? _indices.count : 0;
        public ComputeBuffer VertexBuffer => _vertices;
        public ComputeBuffer NormalBuffer => _normals;
        public ComputeBuffer IndexBuffer => _indices;
        public GraphicsBuffer DrawArgs => _args;
        public MeshCounters? LastCounters => _lastCounters;

        void Awake()
        {
            _octree = GetComponent<OctreeManager>();
            _planet = GetComponent<VoxelPlanetManager>();
        }

        public bool EnsureInitialized()
        {
            if (_initialized)
            {
                return _failure == null;
            }
            _initialized = true;

            if (_octree == null)
            {
                _octree = GetComponent<OctreeManager>();
            }
            if (_planet == null)
            {
                _planet = GetComponent<VoxelPlanetManager>();
            }
            if (_octree == null || _planet == null)
            {
                return Fail("OctreeMeshBuilder needs a VoxelPlanetManager and an OctreeManager on the same GameObject.");
            }
            if (!_planet.EnsureInitialized())
            {
                return Fail(_planet.InitializationError ?? "VoxelPlanetManager failed to initialise.");
            }
            if (!_octree.EnsureInitialized())
            {
                return Fail(_octree.Failure ?? "Octree initialisation failed.");
            }
            if (!_planet.Planet.IsValid)
            {
                return Fail("The planet must be generated before meshing.");
            }

            _compute = Resources.Load<ComputeShader>("Shaders/DualContouring");
            if (_compute == null)
            {
                return Fail("DualContouring.compute is missing under Assets/VoxelPlanetEngine/Resources/Shaders.");
            }

            _kReset = _compute.FindKernel("ResetMeshCounters");
            _kBuild = _compute.FindKernel("BuildLeafMesh");
            _kArgs = _compute.FindKernel("BuildMeshArgs");
            if (_kReset < 0 || _kBuild < 0 || _kArgs < 0)
            {
                return Fail("DualContouring.compute is missing required kernels.");
            }

            _settings.Clamp();
            try
            {
                GPUResourceManager resources = _planet.Resources;
                _planetBuffer = resources.GetPersistent("Mesh.PlanetDesc", 1, PlanetDescGPU.StrideBytes,
                    ComputeBufferType.Structured);
                _vertices = resources.GetPersistent("Mesh.Vertices", _settings.VertexCapacity, 16,
                    ComputeBufferType.Structured);
                _normals = resources.GetPersistent("Mesh.Normals", _settings.VertexCapacity, 16,
                    ComputeBufferType.Structured);
                _indices = resources.GetPersistent("Mesh.Indices", _settings.IndexCapacity, sizeof(uint),
                    ComputeBufferType.Structured);
                _counters = resources.GetPersistent("Mesh.Counters", 16, sizeof(uint),
                    ComputeBufferType.Structured);
            }
            catch (GPUBufferOverflowException exception)
            {
                return Fail(exception.Message);
            }

            if (_args == null)
            {
                _args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 4, sizeof(uint));
            }

            if (_logBuilds)
            {
                Debug.Log($"[VoxelPlanetEngine] DC mesh: {_settings.MaxLeaves} leaves/rebuild, " +
                          $"{VertexCapacity} vertices, {IndexCapacity / 6} quads capacity.");
            }
            return true;
        }

        bool Fail(string reason)
        {
            _failure = reason;
            Debug.LogError($"[VoxelPlanetEngine] DC mesh: {reason}");
            return false;
        }

        /// <summary>
        /// Refreshes the octree (throttled) and, when it changed, rebuilds the whole mesh with
        /// three dispatches. Returns true when the mesh buffers were rewritten this call.
        /// </summary>
        public bool RebuildMesh(Camera camera, bool force = false)
        {
            if (!EnsureInitialized())
            {
                return false;
            }

            if (camera != null)
            {
                _octree.UpdateOctreeIfNeeded(camera);
            }

            PlanetData planet = _planet.Planet;
            if (!force && _builtUpdateCount == _octree.UpdateCount && _builtRevision == planet.Revision)
            {
                return false;
            }

            // Meshing samples the density field per leaf, so while the camera keeps changing the
            // octree the rebuild is throttled to a few times per second instead of every frame.
            if (!force && _builds > 0 &&
                Time.frameCount - _lastRebuildFrame < Mathf.Max(_settings.MinFramesBetweenRebuilds, 0))
            {
                return false;
            }

            GPUResourceManager resources = _planet.Resources;
            GPUComputeDispatcher dispatcher = resources.Dispatcher;

            if (planet.Revision != _builtRevision)
            {
                resources.Upload(_planetBuffer, planet.Descriptor);
            }

            _compute.SetInt("_MaxLeaves", _settings.MaxLeaves);
            _compute.SetInt("_VertexCapacity", _vertices.count);
            _compute.SetInt("_IndexCapacity", _indices.count);

            // One thread group per leaf slot. A single dispatch is limited to 65535 groups, so the
            // slots are laid out as a 2D grid: row = groupId.y, column = groupId.x.
            int leafSlots = Mathf.Clamp(_settings.MaxLeaves, 1, 262143);
            int groupsX = Mathf.Min(leafSlots, 65535);
            int groupsY = Mathf.Max(1, (leafSlots + groupsX - 1) / groupsX);
            _compute.SetInt("_LeafSlotStride", groupsX);

            dispatcher.Enqueue(_compute, _kReset, 1, 1, 1, "Mesh.ResetCounters")
                .Buffer("_MeshCounters", _counters);

            dispatcher.Enqueue(_compute, _kBuild, groupsX, groupsY, 1, "Mesh.BuildLeafMesh")
                .Buffer("_Planet", _planetBuffer)
                .Buffer("_Nodes", _octree.NodeBuffer)
                .Buffer("_Children", _octree.ChildIndexBuffer)
                .Buffer("_VisibleLeaves", _octree.VisibleLeafBuffer)
                .Buffer("_LeafCounters", _octree.CounterBuffer)
                .Buffer("_VertexPositions", _vertices)
                .Buffer("_VertexNormals", _normals)
                .Buffer("_Indices", _indices)
                .Buffer("_MeshCounters", _counters);

            dispatcher.Enqueue(_compute, _kArgs, 1, 1, 1, "Mesh.BuildArgs")
                .Buffer("_MeshCounters", _counters)
                .Buffer("_MeshArgs", _args);

            dispatcher.Flush();

            _builtUpdateCount = _octree.UpdateCount;
            _builtRevision = planet.Revision;
            _lastRebuildFrame = Time.frameCount;
            _builds++;

            if (_logBuilds)
            {
                Debug.Log($"[VoxelPlanetEngine] DC mesh rebuilt from {_octree.UpdateCount} octree update(s), " +
                          $"{_octree.Settings.MaxVisibleLeaves} visible leaf slots.");
            }
            return true;
        }

        public bool RequestCountersReadback(Action<MeshCounters> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }

            AsyncGPUReadback.Request(_counters, request =>
            {
                if (request.hasError)
                {
                    onComplete(new MeshCounters(-1, -1, -1, -1));
                    return;
                }
                var data = request.GetData<uint>();
                var counters = new MeshCounters((int)data[0], (int)data[1], (int)data[2], (int)data[3],
                    (int)data[4], (int)data[5], (int)data[6], (int)data[7], (int)data[8], (int)data[9]);
                _lastCounters = counters;
                onComplete(counters);
            });
            return true;
        }

        public bool RequestVerticesReadback(Action<Vector4[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            AsyncGPUReadback.Request(_vertices, request =>
            {
                onComplete(request.hasError ? Array.Empty<Vector4>() : request.GetData<Vector4>().ToArray());
            });
            return true;
        }

        public bool RequestNormalsReadback(Action<Vector4[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            AsyncGPUReadback.Request(_normals, request =>
            {
                onComplete(request.hasError ? Array.Empty<Vector4>() : request.GetData<Vector4>().ToArray());
            });
            return true;
        }

        public bool RequestIndicesReadback(Action<uint[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            AsyncGPUReadback.Request(_indices, request =>
            {
                onComplete(request.hasError ? Array.Empty<uint>() : request.GetData<uint>().ToArray());
            });
            return true;
        }

        void OnDestroy()
        {
            // Buffers belong to the pool; only the indirect arguments are ours.
            _planetBuffer = null;
            _vertices = null;
            _normals = null;
            _indices = null;
            _counters = null;
            if (_args != null)
            {
                _args.Release();
                _args = null;
            }
            _initialized = false;
        }
    }
}
