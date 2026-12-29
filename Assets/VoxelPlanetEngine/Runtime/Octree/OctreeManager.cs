using System;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Octree
{
    /// <summary>
    /// Stage 2: GPU sparse octree over the planet shell.
    ///
    /// The CPU owns lifetime, buffers and dispatch order only. Every structural decision is
    /// made on the GPU:
    ///   * LOD selection from the screen-space error of the camera (with hysteresis),
    ///   * node allocation and deallocation through an atomic free list,
    ///   * subdivision and merging (persistent tree, so LOD changes are incremental),
    ///   * restricted 2:1 balancing,
    ///   * frustum culling and visible-leaf compaction with indirect draw arguments.
    ///
    /// Stage 2 covers the structure and the LOD view; the Dual Contouring mesh that turns
    /// these leaves into planet geometry is Stage 3, and the seams between different LOD
    /// levels are Stage 4.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VoxelPlanetManager))]
    [AddComponentMenu("Voxel Planet/Octree")]
    public sealed class OctreeManager : MonoBehaviour
    {
        [SerializeField]
        OctreeSettings _settings = new OctreeSettings();

        [Header("Debug")]
        [SerializeField]
        bool _logUpdates;

        const int GroupSize = 256;

        VoxelPlanetManager _manager;
        ComputeShader _compute;
        int _kReset = -1;
        int _kBaseline = -1;
        int _kAssign = -1;
        int _kSubdivide = -1;
        int _kPropagate = -1;
        int _kClamp = -1;
        int _kResetLeafCounter = -1;
        int _kMerge = -1;
        int _kCompact = -1;
        int _kBuildArgs = -1;
        int _kBalance = -1;

        ComputeBuffer _planetBuffer;
        ComputeBuffer _nodes;
        ComputeBuffer _children;
        ComputeBuffer _freeStack;
        ComputeBuffer _balance;
        ComputeBuffer _counters;
        ComputeBuffer _leafInstances;
        ComputeBuffer _visibleLeaves;
        GraphicsBuffer _leafDrawArgs;

        bool _initialized;
        bool _collapsed;
        string _failure;

        int _capacity;
        int _maxDepth;
        int _initializedRevision = -1;
        int _uploadedPlanetRevision = -1;
        int _pendingConvergeUpdates;
        int _lastCountersFrame;

        Vector4 _rootCenterSize;
        Vector4 _shell;
        float _rootSize;
        float _sseScale;
        float _voxelResolution;
        int _finestDepth;
        int _lastBiasDepth = -1;

        Vector3 _lastCameraPosition;
        Quaternion _lastCameraRotation;
        int _framesSinceUpdate = 999;
        OctreeCounters? _lastCounters;

        public OctreeSettings Settings => _settings;
        public bool IsInitialized => _initialized;
        public bool IsReady => _initialized && _failure == null && _nodes != null;
        public string Failure => _failure;
        public int Capacity => _capacity;
        public int MaxDepth => _maxDepth;
        public float RootSize => _rootSize;
        public Vector3 RootCenter => new Vector3(_rootCenterSize.x, _rootCenterSize.y, _rootCenterSize.z);
        public float LeafSize => OctreeSettings.LeafSizeFor(_rootSize, _maxDepth);

        /// <summary>Voxel size the depth was derived from (editable resolution near the character).</summary>
        public float VoxelResolution => _voxelResolution;

        /// <summary>Uncapped depth derived from the voxel size (the ladder's finest step).</summary>
        public int FinestDepth => _finestDepth;
        public int UpdateCount { get; private set; }
        public int LastUpdateDispatches { get; private set; }
        /// <summary>Octree counters: x free slots, y node count, z visible leaves, w allocation failures.</summary>
        public ComputeBuffer CounterBuffer => _counters;

        public ComputeBuffer NodeBuffer => _nodes;
        public ComputeBuffer ChildIndexBuffer => _children;
        public ComputeBuffer LeafInstanceBuffer => _leafInstances;

        /// <summary>Node index of every visible leaf slot (written by CompactLeaves).</summary>
        public ComputeBuffer VisibleLeafBuffer => _visibleLeaves;
        public GraphicsBuffer LeafDrawArgs => _leafDrawArgs;
        public OctreeCounters? LastCounters => _lastCounters;

        /// <summary>Bounds of the root cube, used as the render bounds of the leaf draw.</summary>
        public Bounds RootBounds => new Bounds(RootCenter, Vector3.one * _rootSize);

        void Awake()
        {
            _manager = GetComponent<VoxelPlanetManager>();
        }

        /// <summary>
        /// Allocates the octree buffers and resets the tree to a single root node.
        /// Idempotent; returns false with <see cref="Failure"/> set when the GPU path is
        /// unavailable or the planet has not been generated yet.
        /// </summary>
        public bool EnsureInitialized()
        {
            if (_initialized)
            {
                return _failure == null;
            }
            _initialized = true;

            if (_manager == null)
            {
                _manager = GetComponent<VoxelPlanetManager>();
            }
            if (_manager == null)
            {
                return Fail("OctreeManager requires a VoxelPlanetManager on the same GameObject.");
            }
            if (!_manager.EnsureInitialized())
            {
                return Fail(_manager.InitializationError ?? "VoxelPlanetManager failed to initialise.");
            }
            if (!_manager.Planet.IsValid)
            {
                return Fail("The planet must be generated before the octree can be built.");
            }

            GPUCapabilities capabilities = _manager.Resources.Capabilities;
            if (!capabilities.SupportsCompute)
            {
                return Fail("The GPU octree requires compute shaders: " + capabilities.UnsupportedReason);
            }

            _compute = Resources.Load<ComputeShader>("Shaders/Octree");
            if (_compute == null)
            {
                return Fail("Octree.compute is missing under Assets/VoxelPlanetEngine/Resources/Shaders.");
            }

            _kReset = _compute.FindKernel("ResetOctree");
            _kBaseline = _compute.FindKernel("RestoreBaseline");
            _kAssign = _compute.FindKernel("AssignDesiredDepth");
            _kSubdivide = _compute.FindKernel("SubdivideLeaves");
            _kPropagate = _compute.FindKernel("PropagateUp");
            _kClamp = _compute.FindKernel("ClampDown");
            _kResetLeafCounter = _compute.FindKernel("ResetLeafCounter");
            _kMerge = _compute.FindKernel("MergeParents");
            _kCompact = _compute.FindKernel("CompactLeaves");
            _kBuildArgs = _compute.FindKernel("BuildLeafArgs");
            _kBalance = _compute.FindKernel("EnforceBalance");

            if (_kReset < 0 || _kBaseline < 0 || _kAssign < 0 || _kSubdivide < 0 || _kPropagate < 0 ||
                _kClamp < 0 || _kResetLeafCounter < 0 || _kMerge < 0 || _kCompact < 0 || _kBuildArgs < 0 ||
                _kBalance < 0)
            {
                return Fail("Octree.compute is missing required kernels.");
            }

            _settings.Clamp();
            _capacity = _settings.Capacity;

            // One 1D dispatch must cover every node slot; the queue clamps at 65535
            // groups per dimension, which is far above any capacity this stage uses.
            const int maxGroups = 65535;
            int maxCapacity = maxGroups * GroupSize;
            if (_capacity > maxCapacity)
            {
                _capacity = maxCapacity;
            }

            PlanetParameters parameters = _manager.Planet.Parameters;
            var center = new Vector3((float)parameters.CenterX, (float)parameters.CenterY,
                (float)parameters.CenterZ);
            float maxElevation = parameters.ContinentAmplitude + parameters.MountainAmplitude +
                                 parameters.LocalAmplitude + parameters.OverhangAmplitude;
            float outerShell = parameters.Radius + maxElevation + _settings.ShellMargin;
            _rootSize = 2f * outerShell * _settings.RootPadding;
            _rootCenterSize = new Vector4(center.x, center.y, center.z, _rootSize);
            _shell = new Vector4(parameters.Radius, outerShell,
                Mathf.Max(parameters.Radius - _settings.ShellDepth, 0f), _rootSize);

            // Depth follows the editable resolution: near the character the tree must reach the
            // voxel size (a 0.5 m drill hole), and MaxDepth only caps it for memory reasons.
            float voxelResolution = _settings.VoxelResolution > 0f
                ? _settings.VoxelResolution
                : parameters.VoxelSize;
            _finestDepth = OctreeSettings.DeriveMaxDepth(_rootSize, voxelResolution, 0);
            _maxDepth = _settings.MaxDepth > 0
                ? Mathf.Min(_finestDepth, Mathf.Clamp(_settings.MaxDepth, 2, 20))
                : _finestDepth;
            _voxelResolution = voxelResolution;

            try
            {
                GPUResourceManager resources = _manager.Resources;
                _planetBuffer = resources.GetPersistent("Octree.PlanetDesc", 1, PlanetDescGPU.StrideBytes,
                    ComputeBufferType.Structured);
                _nodes = resources.GetPersistent("Octree.Nodes", _capacity, OctreeNodeGPU.StrideBytes,
                    ComputeBufferType.Structured);
                _children = resources.GetPersistent("Octree.Children", _capacity * 8, sizeof(uint),
                    ComputeBufferType.Structured);
                _freeStack = resources.GetPersistent("Octree.FreeStack", _capacity, sizeof(uint),
                    ComputeBufferType.Structured);
                _balance = resources.GetPersistent("Octree.Balance", _capacity, sizeof(int),
                    ComputeBufferType.Structured);
                _counters = resources.GetPersistent("Octree.Counters", 4, sizeof(uint),
                    ComputeBufferType.Structured);
                _leafInstances = resources.GetPersistent("Octree.Leaves", _capacity,
                    VoxelInstanceGPU.StrideBytes, ComputeBufferType.Structured);
                _visibleLeaves = resources.GetPersistent("Octree.VisibleLeaves", _capacity,
                    sizeof(uint), ComputeBufferType.Structured);
            }
            catch (GPUBufferOverflowException exception)
            {
                return Fail(exception.Message);
            }

            if (_leafDrawArgs == null)
            {
                _leafDrawArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 4, sizeof(uint));
            }

            // The surface test in AssignDesiredDepth samples the density field, so the octree
            // needs the same planet descriptor the mesher uses.
            _manager.Resources.Upload(_planetBuffer, _manager.Planet.Descriptor);
            _uploadedPlanetRevision = _manager.Planet.Revision;

            ResetTree();
            _initializedRevision = _manager.Planet.Revision;

            if (_logUpdates)
            {
                Debug.Log($"[VoxelPlanetEngine] Octree: {_capacity} node slots " +
                          $"({(_capacity * (OctreeNodeGPU.StrideBytes + 32)) / (1024 * 1024)} MB), " +
                          $"max depth {_maxDepth}, leaf {LeafSize:F2} m (resolution {_voxelResolution:F2} m), " +
                          $"detail radius {_settings.DetailRadius:F0} m, root {_rootSize:F0} m.");
            }

            return true;
        }

        bool Fail(string reason)
        {
            _failure = reason;
            Debug.LogError($"[VoxelPlanetEngine] Octree: {reason}");
            return false;
        }

        void ResetTree()
        {
            GPUComputeDispatcher dispatcher = _manager.Resources.Dispatcher;
            int groups = (_capacity + GroupSize - 1) / GroupSize;

            _compute.SetInt("_Capacity", _capacity);
            _compute.SetInt("_MaxDepth", _maxDepth);
            _compute.SetVector("_RootCenterSize", _rootCenterSize);

            dispatcher.Enqueue(_compute, _kReset, groups, 1, 1, "Octree.Reset")
                .Buffer("_Nodes", _nodes)
                .Buffer("_FreeStack", _freeStack)
                .Buffer("_Balance", _balance)
                .Buffer("_Counters", _counters);
            dispatcher.Flush();
            UpdateCount = 0;
            _pendingConvergeUpdates = _settings.BalanceIterations + 2;
        }

        /// <summary>
        /// Runs the whole octree update: LOD, allocation, balancing, merging, culling and
        /// compaction. All dispatches are queued and flushed once, so a frame never sees a
        /// half-updated tree.
        /// </summary>
        public bool UpdateOctree(Camera camera)
        {
            if (!EnsureInitialized())
            {
                return false;
            }
            if (camera == null)
            {
                return false;
            }
            if (_manager.Planet.Revision != _initializedRevision)
            {
                ResetTree();
                _initializedRevision = _manager.Planet.Revision;
            }

            GPUResourceManager resources = _manager.Resources;
            GPUComputeDispatcher dispatcher = resources.Dispatcher;
            int groups = (_capacity + GroupSize - 1) / GroupSize;

            if (_planetBuffer != null && _uploadedPlanetRevision != _manager.Planet.Revision)
            {
                resources.Upload(_planetBuffer, _manager.Planet.Descriptor);
                _uploadedPlanetRevision = _manager.Planet.Revision;
            }

            PlanetParameters parameters = _manager.Planet.Parameters;
            var planetCenter = new Vector3((float)parameters.CenterX, (float)parameters.CenterY,
                (float)parameters.CenterZ);

            // Planet space is the planet root's local space; the floating origin moves that root,
            // so the camera has to be expressed relative to it, not to the world origin.
            Vector3 planetOffset = _manager.transform.position;
            Vector3 cameraPlanetSpace = camera.transform.position - planetOffset - planetCenter;
            float verticalFov = camera.fieldOfView * Mathf.Deg2Rad;
            int screenHeight = Mathf.Max(Screen.height, 360);
            _sseScale = 2f * Mathf.Tan(verticalFov * 0.5f) / screenHeight;

            // Distance at which the planet's projected radius equals CollapseScreenPixels.
            float collapseDistance = _settings.CollapseScreenPixels > 0f && _sseScale > 0f
                ? parameters.Radius / (_sseScale * _settings.CollapseScreenPixels)
                : 0f;

            // Frustum planes in planet space: the planet centre is a translation only.
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
            var planeVectors = new Vector4[6];
            for (int i = 0; i < 6; i++)
            {
                Vector3 normal = planes[i].normal;
                float distance = planes[i].distance + Vector3.Dot(normal, planetOffset + planetCenter);
                planeVectors[i] = new Vector4(normal.x, normal.y, normal.z, distance);
            }

            // Globals shared by every dispatch of this update (only _Level varies per
            // dispatch and is therefore captured through the builder).
            _compute.SetInt("_Capacity", _capacity);
            _compute.SetInt("_MaxDepth", _maxDepth);
            _compute.SetInt("_Hysteresis", _settings.HysteresisLevels);
            _compute.SetInt("_FinestDepth", _finestDepth);
            _compute.SetInt("_MaxVisibleLeaves", _settings.MaxVisibleLeaves);
            _compute.SetFloat("_SseScale", _sseScale);
            _compute.SetFloat("_SsePixels", _settings.ScreenSpaceErrorPixels);
            _compute.SetFloat("_CollapseDistance", collapseDistance);
            _compute.SetFloat("_DetailRadius", _settings.DetailRadius);

            // Altitude budget: from orbit the whole planet is in view, so its surface is capped to
            // roughly altitude/100 metre leaves. Without the cap the near levels alone consume every
            // visible-leaf slot and the far hemisphere is never meshed.
            float altitude = Mathf.Max(0f,
                (cameraPlanetSpace - PlanetCoordinates.ToVector3(_manager.Planet.Center)).magnitude - parameters.Radius);
            float minLeaf = Mathf.Max(LeafSize, altitude / 100f);
            int biasDepth = Mathf.Clamp(
                _finestDepth - Mathf.CeilToInt(Mathf.Log(minLeaf / Mathf.Max(LeafSize, 1e-3f), 2f)),
                0, _maxDepth);
            _compute.SetInt("_BiasDepth", biasDepth);

            // A large altitude change moves the whole planet into a different resolution regime.
            // Merging downwards one level per update cannot keep up, so rebuild the tree once: the
            // fresh update refines it from the root at the new LOD in a single pass.
            if (_lastBiasDepth >= 0 && Mathf.Abs(biasDepth - _lastBiasDepth) >= 2)
            {
                ResetTree();
            }
            _lastBiasDepth = biasDepth;

            // Keep leaves just outside the frustum meshed: rotating the camera must not expose a
            // hole where the previous frame's frustum ended.
            _compute.SetFloat("_FrustumPadding", Mathf.Max(LeafSize * 8f, 96f));
            _compute.SetVector("_Camera", new Vector4(cameraPlanetSpace.x, cameraPlanetSpace.y,
                cameraPlanetSpace.z, 0f));
            _compute.SetVector("_RootCenterSize", _rootCenterSize);
            _compute.SetVector("_Shell", _shell);
            _compute.SetVectorArray("_Planes", planeVectors);

            // Far away the planet is a speck: collapse the whole tree to the single root leaf in one
            // deterministic step instead of hoping the merge cascade reaches the root.
            Vector3 planetCenterWorld = planetOffset + PlanetCoordinates.ToVector3(_manager.Planet.Center);
            bool collapsed = collapseDistance > 0f &&
                             (camera.transform.position - planetCenterWorld).magnitude > collapseDistance;
            if (collapsed)
            {
                if (!_collapsed)
                {
                    ResetTree();
                    // Still draw the planet: one coarse leaf, evaluated and compacted once.
                    dispatcher.Enqueue(_compute, _kBaseline, groups, 1, 1, "Octree.Baseline")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Balance", _balance);
                    dispatcher.Enqueue(_compute, _kAssign, groups, 1, 1, "Octree.AssignDesiredDepth")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Planet", _planetBuffer);
                    dispatcher.Enqueue(_compute, _kResetLeafCounter, 1, 1, 1, "Octree.ResetLeafCounter")
                        .Buffer("_Counters", _counters);
                    dispatcher.Enqueue(_compute, _kCompact, groups, 1, 1, "Octree.CompactLeaves")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Counters", _counters)
                        .Buffer("_LeafInstances", _leafInstances)
                        .Buffer("_VisibleLeafIndices", _visibleLeaves)
                        .Int("_OnlyDepth", -1);
                    dispatcher.Enqueue(_compute, _kBuildArgs, 1, 1, 1, "Octree.BuildLeafArgs")
                        .Buffer("_Counters", _counters)
                        .Buffer("_LeafDrawArgs", _leafDrawArgs);
                    dispatcher.Flush();
                    _collapsed = true;
                }
                UpdateCount++;
                _lastCameraPosition = camera.transform.position;
                _lastCameraRotation = camera.transform.rotation;
                _framesSinceUpdate = 0;
                return true;
            }
            _collapsed = false;

            int before = resources.Dispatcher.TotalDispatches > 0 ? dispatcher.PendingCount : 0;

            dispatcher.Enqueue(_compute, _kBaseline, groups, 1, 1, "Octree.Baseline")
                .Buffer("_Nodes", _nodes)
                .Buffer("_Balance", _balance);

            // One update must reach the target LOD: with balancing off an iteration is a single
            // subdivision pass, so the tree refines from the root to the deepest level within the
            // frame instead of crawling one level per update.
            // A full-depth chain costs one dispatch of the whole node pool per level, so the
            // update only walks the levels it must: after a reset (and while converging) the tree
            // grows to its target in one update, otherwise a few levels per update are enough and
            // the rest arrives over the next frames.
            int fullIterations = _settings.EnforceRestrictedBalance
                ? _settings.BalanceIterations
                : Mathf.Clamp(_maxDepth + 3, 1, 24);
            int iterations = _pendingConvergeUpdates > 0
                ? fullIterations
                : Mathf.Min(fullIterations, _settings.SteadyStateIterations);

            // 2:1 over face neighbours must be re-checked after every refinement wave: the mesher
            // only has a seam rule for one-level transitions, so a wave that outruns the balance
            // leaves cracks behind. It runs before the subdivision in every iteration.
            int balancePasses = iterations;

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                // LOD is recomputed at every level, not once per update: children inherit their
                // parent's requirement when they are created, so without this a single update
                // would refine the whole surface to the root's desired depth (the root's nearest
                // point is the camera, so it asks for the finest level).
                dispatcher.Enqueue(_compute, _kAssign, groups, 1, 1, "Octree.AssignDesiredDepth")
                    .Buffer("_Nodes", _nodes)
                    .Buffer("_Planet", _planetBuffer);

                if (_settings.EnforceTwoToOne && iteration < balancePasses)
                {
                    dispatcher.Enqueue(_compute, _kBalance, groups, 1, 1, "Octree.EnforceBalance")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Children", _children)
                        .Buffer("_Balance", _balance);
                }

                dispatcher.Enqueue(_compute, _kSubdivide, groups, 1, 1, "Octree.Subdivide")
                    .Buffer("_Nodes", _nodes)
                    .Buffer("_Children", _children)
                    .Buffer("_FreeStack", _freeStack)
                    .Buffer("_Counters", _counters)
                    .Buffer("_Balance", _balance)
                    .Buffer("_Planet", _planetBuffer);

                // Balancing is Stage 4 work: the sibling-subtree restriction refines entire
                // subtrees next to a deep region, and without transition cells a forced 2:1
                // tree is both expensive and unnecessary. The kernels stay available behind
                // this flag so Stage 4 can switch them on together with the stitcher.
                if (!_settings.EnforceRestrictedBalance)
                {
                    continue;
                }

                // Bottom-up: subtree depth must be final for a level before its parent reads it.
                for (int level = _maxDepth - 1; level >= 0; level--)
                {
                    dispatcher.Enqueue(_compute, _kPropagate, groups, 1, 1, "Octree.PropagateUp")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Children", _children)
                        .Int("_Level", level);
                }

                // Top-down: restrict each child subtree to at most one level below its parent.
                for (int level = 0; level < _maxDepth; level++)
                {
                    dispatcher.Enqueue(_compute, _kClamp, groups, 1, 1, "Octree.ClampDown")
                        .Buffer("_Nodes", _nodes)
                        .Buffer("_Children", _children)
                        .Int("_Level", level);
                }
            }

            // Merging cascades one level per pass (children become leaves only after their own
            // children were merged), so collapsing a deep region takes depth passes.
            int mergePasses = Mathf.Clamp(Mathf.Max(_settings.SteadyStateIterations + 2, 6), 1, 24);
            for (int pass = 0; pass < mergePasses; pass++)
            {
                dispatcher.Enqueue(_compute, _kMerge, groups, 1, 1, "Octree.Merge")
                    .Buffer("_Nodes", _nodes)
                    .Buffer("_Children", _children)
                    .Buffer("_FreeStack", _freeStack)
                    .Buffer("_Counters", _counters);
            }

            dispatcher.Enqueue(_compute, _kResetLeafCounter, 1, 1, 1, "Octree.ResetLeafCounter")
                .Buffer("_Counters", _counters);

            // Depth-ordered compaction, finest first. One pass per level keeps the slot range
            // coherent: a truncated budget loses the coarse far shell, never the near surface.
            for (int depth = _maxDepth; depth >= 0; depth--)
            {
                dispatcher.Enqueue(_compute, _kCompact, groups, 1, 1, "Octree.CompactLeaves")
                    .Buffer("_Nodes", _nodes)
                    .Buffer("_Counters", _counters)
                    .Buffer("_LeafInstances", _leafInstances)
                    .Buffer("_VisibleLeafIndices", _visibleLeaves)
                    .Int("_OnlyDepth", depth);
            }

            dispatcher.Enqueue(_compute, _kBuildArgs, 1, 1, 1, "Octree.BuildLeafArgs")
                .Buffer("_Counters", _counters)
                .Buffer("_LeafDrawArgs", _leafDrawArgs);

            LastUpdateDispatches = dispatcher.PendingCount - before;
            dispatcher.Flush();

            UpdateCount++;
            _lastCameraPosition = camera.transform.position;
            _lastCameraRotation = camera.transform.rotation;
            _framesSinceUpdate = 0;
            return true;
        }

        /// <summary>
        /// Throttled update used by the render loop: refreshes the tree when the camera
        /// moved or turned enough, when the forced convergence budget is not spent yet, or
        /// at least every <see cref="OctreeSettings.MaxFramesBetweenUpdates"/> frames.
        /// </summary>
        public bool UpdateOctreeIfNeeded(Camera camera)
        {
            if (!EnsureInitialized())
            {
                return false;
            }
            if (camera == null)
            {
                return false;
            }

            _framesSinceUpdate++;
            bool forced = _pendingConvergeUpdates > 0;
            if (!forced)
            {
                float movement = (camera.transform.position - _lastCameraPosition).magnitude;
                float rotation = Quaternion.Angle(camera.transform.rotation, _lastCameraRotation);
                bool moved = movement > _rootSize * _settings.UpdateMovementThreshold;
                bool turned = rotation > _settings.UpdateRotationThreshold;
                if (!moved && !turned && _framesSinceUpdate < _settings.MaxFramesBetweenUpdates)
                {
                    return false;
                }
            }

            if (!UpdateOctree(camera))
            {
                return false;
            }
            if (_pendingConvergeUpdates > 0)
            {
                _pendingConvergeUpdates--;
            }
            return true;
        }

        /// <summary>Reads the GPU counters (one small async request).</summary>
        public bool RequestCountersReadback(Action<OctreeCounters> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            int capacity = _capacity;
            AsyncGPUReadback.Request(_counters, request =>
            {
                if (request.hasError)
                {
                    onComplete(new OctreeCounters(-1, capacity, -1, -1));
                    return;
                }
                var data = request.GetData<uint>();
                var counters = new OctreeCounters((int)data[0], capacity, (int)data[2], (int)data[3]);
                _lastCounters = counters;
                _lastCountersFrame = Time.frameCount;
                onComplete(counters);
            });
            return true;
        }

        /// <summary>
        /// Reads the whole node buffer. Diagnostics/tests only - a full readback of a
        /// production-sized tree is tens of megabytes, so it is never part of the render path.
        /// </summary>
        public bool RequestNodesReadback(Action<OctreeNodeGPU[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            int capacity = _capacity;
            AsyncGPUReadback.Request(_nodes, request =>
            {
                if (request.hasError)
                {
                    onComplete(Array.Empty<OctreeNodeGPU>());
                    return;
                }
                OctreeNodeGPU[] all = request.GetData<OctreeNodeGPU>().ToArray();
                if (all.Length > capacity)
                {
                    var trimmed = new OctreeNodeGPU[capacity];
                    Array.Copy(all, trimmed, capacity);
                    all = trimmed;
                }
                onComplete(all);
            });
            return true;
        }

        /// <summary>Reads the visible leaf node indices (one per compacted slot).</summary>
        public bool RequestVisibleLeafIndicesReadback(Action<uint[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            int expected = _settings.MaxVisibleLeaves;
            AsyncGPUReadback.Request(_visibleLeaves, request =>
            {
                if (request.hasError)
                {
                    onComplete(Array.Empty<uint>());
                    return;
                }
                uint[] all = request.GetData<uint>().ToArray();
                if (all.Length > expected)
                {
                    var trimmed = new uint[expected];
                    Array.Copy(all, trimmed, expected);
                    all = trimmed;
                }
                onComplete(all);
            });
            return true;
        }

        /// <summary>Reads the child index buffer (8 per node). Diagnostics/tests only.</summary>
        public bool RequestChildrenReadback(Action<uint[]> onComplete)
        {
            if (!IsReady || onComplete == null)
            {
                return false;
            }
            int expected = _capacity * 8;
            AsyncGPUReadback.Request(_children, request =>
            {
                if (request.hasError)
                {
                    onComplete(Array.Empty<uint>());
                    return;
                }
                uint[] all = request.GetData<uint>().ToArray();
                if (all.Length > expected)
                {
                    var trimmed = new uint[expected];
                    Array.Copy(all, trimmed, expected);
                    all = trimmed;
                }
                onComplete(all);
            });
            return true;
        }

        void OnDestroy()
        {
            // Buffers are owned by the pool; only the GraphicsBuffer is ours to release.
            _nodes = null;
            _children = null;
            _freeStack = null;
            _balance = null;
            _counters = null;
            _leafInstances = null;
            if (_leafDrawArgs != null)
            {
                _leafDrawArgs.Release();
                _leafDrawArgs = null;
            }
            _initialized = false;
        }
    }
}
