using System;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Debugging
{
    /// <summary>
    /// Stage 1 GPU visualisation of the density field. Every step runs on the GPU:
    /// surface sample classification, prefix sum of the flags, stable compaction into an
    /// instance buffer and generation of the indirect draw arguments. The CPU only binds
    /// buffers and issues one DrawProceduralIndirect; nothing is read back per frame.
    /// </summary>
    [RequireComponent(typeof(VoxelPlanetManager))]
    [AddComponentMenu("Voxel Planet/Density Visualizer")]
    public sealed class PlanetDensityVisualizer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField]
        Shader _shaderOverride;

        [SerializeField, Range(0.2f, 1f)]
        float _boxScale = 0.92f;

        [SerializeField]
        Vector3 _sunDirection = new Vector3(-0.35f, 0.72f, 0.6f);

        [SerializeField]
        Color _sunColor = new Color(1.05f, 1f, 0.92f);

        [SerializeField]
        Color _ambientTop = new Color(0.30f, 0.38f, 0.50f);

        [SerializeField]
        Color _ambientBottom = new Color(0.09f, 0.10f, 0.12f);

        [SerializeField]
        bool _draw = true;

        // Prefix-sum module constants (must match PrefixSum.compute).
        const int GroupSize = 256;
        const int MaxBlocks = 1024;

        VoxelPlanetManager _manager;
        ComputeShader _compactionShader;
        ComputeShader _prefixSumShader;
        Material _material;

        int _kClearBuffer = -1;
        int _kBlockSums = -1;
        int _kScanBlockSums = -1;
        int _kBuildFlags = -1;
        int _kCompact = -1;
        int _kBuildArgs = -1;

        ComputeBuffer _flags;
        ComputeBuffer _blockSums;
        ComputeBuffer _blockOffsets;
        ComputeBuffer _totalCount;
        ComputeBuffer _instances;
        GraphicsBuffer _drawArgs;
        ComputeBuffer _planetBuffer;
        ComputeBuffer _gridBuffer;

        int _preparedRevision = -1;
        int _instanceCapacity;
        int _blocks;
        string _failure;

        /// <summary>True when the visualiser has valid GPU resources and a prepared frame.</summary>
        public bool IsReady => _failure == null && _preparedRevision >= 0;

        public string Failure => _failure;
        public int PreparedRevision => _preparedRevision;
        public int InstanceCapacity => _instanceCapacity;
        public int BlockCount => _blocks;
        public int InstanceDrawCallCount => IsReady ? 1 : 0;

        void Awake()
        {
            _manager = GetComponent<VoxelPlanetManager>();
        }

        void Start()
        {
            LoadResources();
        }

        void LoadResources()
        {
            if (_manager == null)
            {
                _failure = "No VoxelPlanetManager on this GameObject.";
                return;
            }
            if (!_manager.EnsureInitialized())
            {
                _failure = _manager.InitializationError ?? "VoxelPlanetManager failed to initialise.";
                return;
            }

            GPUCapabilities capabilities = _manager.Resources.Capabilities;
            if (!capabilities.SupportsCompute)
            {
                _failure = "The density visualiser requires compute shaders: " + capabilities.UnsupportedReason;
                Debug.LogWarning($"[VoxelPlanetEngine] {_failure}");
                return;
            }

            _compactionShader = Resources.Load<ComputeShader>("Shaders/GPUCompaction");
            _prefixSumShader = Resources.Load<ComputeShader>("Shaders/PrefixSum");
            if (_compactionShader == null || _prefixSumShader == null)
            {
                _failure = "Compaction compute shaders are missing under Assets/VoxelPlanetEngine/Resources/Shaders.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return;
            }

            _kClearBuffer = _prefixSumShader.FindKernel("ClearBuffer");
            _kBlockSums = _prefixSumShader.FindKernel("ComputeBlockSums");
            _kScanBlockSums = _prefixSumShader.FindKernel("ScanBlockSums");
            _kBuildFlags = _compactionShader.FindKernel("BuildVoxelFlags");
            _kCompact = _compactionShader.FindKernel("CompactVoxels");
            _kBuildArgs = _compactionShader.FindKernel("BuildVoxelDrawArgs");

            if (_kClearBuffer < 0 || _kBlockSums < 0 || _kScanBlockSums < 0 ||
                _kBuildFlags < 0 || _kCompact < 0 || _kBuildArgs < 0)
            {
                _failure = "GPUCompaction.compute / PrefixSum.compute are missing required kernels.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return;
            }

            Shader shader = _shaderOverride != null ? _shaderOverride : Resources.Load<Shader>("Shaders/Surface");
            if (shader == null)
            {
                shader = Shader.Find("VoxelPlanet/Surface");
            }
            if (shader == null)
            {
                _failure = "Surface shader 'VoxelPlanet/Surface' could not be loaded.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return;
            }

            _material = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
                name = "VoxelPlanet.Surface (runtime)"
            };

            if (_drawArgs == null)
            {
                // Indirect arguments live in a GraphicsBuffer so the URP render loop can
                // consume them through Graphics.RenderPrimitivesIndirect.
                _drawArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 4, sizeof(uint));
            }
        }

        void LateUpdate()
        {
            if (!_draw || _failure != null || _manager == null)
            {
                return;
            }
            if (_material == null)
            {
                LoadResources();
                if (_failure != null)
                {
                    return;
                }
            }

            PlanetData planet = _manager.Planet;
            DensityFieldManager density = _manager.DensityField;
            if (!planet.IsValid || density == null || !density.HasData || density.DensityBuffer == null)
            {
                return;
            }

            if (planet.Revision != _preparedRevision)
            {
                if (!Prepare(planet, density))
                {
                    return;
                }
            }

            IssueDraw(planet);
        }

        /// <summary>
        /// Allocates (or reuses) persistent buffers for the current grid and enqueues the
        /// whole GPU compaction chain. Called once per planet revision, not per frame.
        /// </summary>
        bool Prepare(PlanetData planet, DensityFieldManager density)
        {
            DensityGridDescGPU grid = planet.ProbeGrid;
            int total = grid.SampleCount;
            int blocks = (total + GroupSize - 1) / GroupSize;

            if (total <= 0 || blocks <= 0)
            {
                _failure = "Probe grid is empty.";
                return false;
            }
            if (blocks > MaxBlocks)
            {
                _failure = $"Probe grid needs {blocks} prefix-sum blocks but the pass supports {MaxBlocks} " +
                           $"({MaxBlocks * GroupSize} samples). Lower SampleResolution.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return false;
            }

            GPUResourceManager resources = _manager.Resources;
            try
            {
                _flags = resources.GetPersistent("Viz.Flags", total, sizeof(uint), ComputeBufferType.Structured);
                _blockSums = resources.GetPersistent("Viz.BlockSums", MaxBlocks, sizeof(uint), ComputeBufferType.Structured);
                _blockOffsets = resources.GetPersistent("Viz.BlockOffsets", MaxBlocks, sizeof(uint), ComputeBufferType.Structured);
                _totalCount = resources.GetPersistent("Viz.TotalCount", 1, sizeof(uint), ComputeBufferType.Structured);
                _planetBuffer = resources.GetPersistent("Viz.PlanetDesc", 1, PlanetDescGPU.StrideBytes, ComputeBufferType.Structured);
                _gridBuffer = resources.GetPersistent("Viz.GridDesc", 1, DensityGridDescGPU.StrideBytes, ComputeBufferType.Structured);

                int capacity = Mathf.Min(total, 4000000);
                _instances = resources.GetPersistent("Viz.Instances", capacity, VoxelInstanceGPU.StrideBytes, ComputeBufferType.Structured);

            }
            catch (GPUBufferOverflowException exception)
            {
                _failure = exception.Message;
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return false;
            }

            if (density.DensityBuffer == null || density.GradientBuffer == null)
            {
                _failure = "Density buffers are not resident.";
                return false;
            }

            resources.Upload(_planetBuffer, planet.Descriptor);
            resources.Upload(_gridBuffer, grid);

            _instanceCapacity = _instances.count;
            _blocks = blocks;

            GPUComputeDispatcher dispatcher = resources.Dispatcher;

            // The fixed 1024-wide scan reads every slot, so both tails must be zeroed.
            dispatcher.Enqueue(_prefixSumShader, _kClearBuffer, MaxBlocks / 64, 1, 1, "Viz.ClearBlockSums")
                .Buffer("_ClearTarget", _blockSums);
            dispatcher.Enqueue(_prefixSumShader, _kClearBuffer, MaxBlocks / 64, 1, 1, "Viz.ClearBlockOffsets")
                .Buffer("_ClearTarget", _blockOffsets);

            // 1) Classify surface samples (density sign change in the spanning cell).
            dispatcher.Enqueue(_compactionShader, _kBuildFlags, blocks, 1, 1, "Viz.BuildVoxelFlags")
                .Buffer("_Grid", _gridBuffer)
                .Buffer("_Density", density.DensityBuffer)
                .Buffer("_Flags", _flags);

            // 2) Per-block sums of the flags.
            dispatcher.Enqueue(_prefixSumShader, _kBlockSums, blocks, 1, 1, "Viz.BlockSums")
                .Buffer("_Values", _flags)
                .Buffer("_BlockSums", _blockSums);

            // 3) Exclusive scan of the block sums + total count.
            dispatcher.Enqueue(_prefixSumShader, _kScanBlockSums, 1, 1, 1, "Viz.ScanBlockSums")
                .Buffer("_BlockSums", _blockSums)
                .Buffer("_BlockOffsets", _blockOffsets)
                .Buffer("_ScanOutput", _totalCount);

            // 4) Stable compaction into the instance buffer.
            dispatcher.Enqueue(_compactionShader, _kCompact, blocks, 1, 1, "Viz.CompactVoxels")
                .Buffer("_Planet", _planetBuffer)
                .Buffer("_Grid", _gridBuffer)
                .Buffer("_Density", density.DensityBuffer)
                .Buffer("_Gradient", density.GradientBuffer)
                .Buffer("_Flags", _flags)
                .Buffer("_BlockOffsets", _blockOffsets)
                .Buffer("_Instances", _instances)
                .Int("_Capacity", _instanceCapacity)
                .Float("_BoxScale", _boxScale);

            // 5) Indirect draw arguments, generated on the GPU.
            dispatcher.Enqueue(_compactionShader, _kBuildArgs, 1, 1, 1, "Viz.BuildDrawArgs")
                .Buffer("_TotalCount", _totalCount)
                .Buffer("_DrawArgs", _drawArgs);

            dispatcher.Flush();
            _preparedRevision = planet.Revision;
            return true;
        }

        void IssueDraw(PlanetData planet)
        {
            _material.SetBuffer("_VoxelInstances", _instances);
            _material.SetVector("_SunDirection", _sunDirection.normalized);
            _material.SetVector("_SunColor", _sunColor);
            _material.SetVector("_AmbientTop", _ambientTop);
            _material.SetVector("_AmbientBottom", _ambientBottom);

            Bounds bounds = planet.ProbeBounds;
            bounds.Expand(planet.Parameters.VoxelSize * 2f);

            var renderParams = new RenderParams(_material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer
            };

            // SRP-safe path: the draw is submitted to the camera rendering loop with the
            // arguments produced by BuildVoxelDrawArgs, so it works in URP with RenderGraph.
            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, _drawArgs, 1, 0);
        }

        /// <summary>
        /// Optional diagnostic readback of the compacted instance count. Never called from
        /// the render path; the profiler uses it on demand.
        /// </summary>
        public bool RequestInstanceCountReadback(Action<int> onComplete)
        {
            if (_totalCount == null || _manager == null || !_manager.Resources.Capabilities.SupportsAsyncReadback)
            {
                onComplete?.Invoke(-1);
                return false;
            }

            AsyncGPUReadback.Request(_totalCount, request =>
            {
                int count = request.hasError ? -1 : (int)request.GetData<uint>()[0];
                onComplete?.Invoke(count);
            });
            return true;
        }

        void OnDestroy()
        {
            if (_material != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_material);
                }
                else
                {
                    DestroyImmediate(_material);
                }
                _material = null;
            }

            // Buffers belong to the manager's pool; drop the references so a destroyed
            // visualiser can never touch recycled buffers.
            _flags = null;
            _blockSums = null;
            _blockOffsets = null;
            _totalCount = null;
            _instances = null;
            if (_drawArgs != null)
            {
                _drawArgs.Release();
                _drawArgs = null;
            }
            _planetBuffer = null;
            _gridBuffer = null;
            _preparedRevision = -1;
        }
    }
}
