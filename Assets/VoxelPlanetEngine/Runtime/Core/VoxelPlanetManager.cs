using System;
using System.Diagnostics;
using UnityEngine;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;
using Debug = UnityEngine.Debug;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Entry point of the engine. Owns the GPU resource manager, the density field
    /// pipeline and the planet state, submits the generation dispatches and flushes the
    /// dispatch queue once per frame. It deliberately contains no generation maths: the
    /// CPU only configures, submits and manages lifetime.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Voxel Planet/Planet Manager")]
    public sealed class VoxelPlanetManager : MonoBehaviour
    {
        [Header("Planet")]
        [SerializeField]
        PlanetSettings _settings = new PlanetSettings();

        [Header("Lifecycle")]
        [SerializeField]
        bool _generateOnStart = true;

        [SerializeField]
        bool _logCapabilities = true;

        [SerializeField]
        bool _regenerateOnSettingsChange = true;

        public PlanetSettings Settings => _settings;

        /// <summary>Current planet state (parameters, descriptor, probe grid).</summary>
        public PlanetData Planet { get; } = new PlanetData();

        public GPUResourceManager Resources { get; private set; }
        public DensityFieldManager DensityField { get; private set; }
        public GPUComputeDispatcher Dispatcher => Resources != null ? Resources.Dispatcher : null;

        /// <summary>Non-null when the engine could not initialise its GPU path.</summary>
        public string InitializationError { get; private set; }

        public bool IsInitialized => Resources != null;

        /// <summary>True when compute shaders drive generation; false on the CPU reference fallback.</summary>
        public bool IsGpuPath => DensityField != null && DensityField.IsGpuPath;

        /// <summary>CPU-side cost of the last generation request (submission + upload), milliseconds.</summary>
        public double LastGenerateCpuMs { get; private set; }

        /// <summary>Dispatches submitted by the last flush.</summary>
        public int LastFlushDispatches { get; private set; }

        public event Action<PlanetData> PlanetGenerated;

        bool _initialized;
        bool _regenerateRequested;
        bool _loggedFallback;

        void Awake()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// Idempotent initialisation. Detects capabilities once and builds the resource
        /// manager; never called per frame.
        /// </summary>
        public bool EnsureInitialized()
        {
            if (_initialized)
            {
                return InitializationError == null;
            }
            _initialized = true;

            _settings.Clamp();

            string environmentError = GPUResourceManager.VerifyEnvironment(out GPUCapabilities capabilities);
            Resources = new GPUResourceManager(capabilities, _settings.VramFraction);
            DensityField = new DensityFieldManager(Resources);

            if (_logCapabilities)
            {
                Debug.Log($"[VoxelPlanetEngine] GPU: {capabilities}");
                Debug.Log($"[VoxelPlanetEngine] {Resources.GetMemoryReport()}");
            }

            if (environmentError != null)
            {
                InitializationError = environmentError;
                Debug.LogWarning($"[VoxelPlanetEngine] GPU generation unavailable ({environmentError}). " +
                                 "Using the CPU reference path; see Documentation/STAGE1_GPU_CORE.md.");
            }
            else if (DensityField.InitializationError != null)
            {
                InitializationError = DensityField.InitializationError;
                Debug.LogError($"[VoxelPlanetEngine] {InitializationError}");
            }

            if (_generateOnStart && InitializationError == null)
            {
                Generate();
            }
            return InitializationError == null;
        }

        /// <summary>
        /// Builds the descriptor and submits the density field generation. All heavy work
        /// is dispatched to the GPU; only parameters and buffer bindings cross to the CPU.
        /// </summary>
        public bool Generate()
        {
            if (!EnsureInitialized())
            {
                return false;
            }

            Stopwatch watch = Stopwatch.StartNew();

            if (!PlanetGenerator.TryBuildProbe(_settings, out PlanetParameters parameters,
                    out PlanetDescGPU descriptor, out DensityGridDescGPU grid, out string error))
            {
                InitializationError = error;
                Planet.Invalidate();
                Debug.LogError($"[VoxelPlanetEngine] Invalid planet configuration: {error}");
                return false;
            }

            if (!DensityField.Generate(parameters, descriptor, grid))
            {
                InitializationError = DensityField.InitializationError;
                Planet.Invalidate();
                Debug.LogError($"[VoxelPlanetEngine] Density generation failed: {InitializationError}");
                return false;
            }

            // GPU path: the queue holds SampleGrid followed by Gradients. Flushing now
            // executes them in order with no synchronisation and no readback.
            Resources.Dispatcher.Flush();
            LastFlushDispatches = Resources.Dispatcher.DispatchedThisFrame;

            watch.Stop();
            LastGenerateCpuMs = watch.Elapsed.TotalMilliseconds;

            Planet.Rebuild(parameters, descriptor, grid, _settings.SurfaceAnchorDirection);
            PlanetGenerated?.Invoke(Planet);
            return true;
        }

        /// <summary>Requests regeneration at the next LateUpdate (safe from Inspector/UI callbacks).</summary>
        public void RequestRegenerate()
        {
            _regenerateRequested = true;
        }

        public void ApplySettings(PlanetSettings settings)
        {
            if (settings == null)
            {
                return;
            }
            _settings = settings;
            _settings.Clamp();
            RequestRegenerate();
        }

        void LateUpdate()
        {
            if (_regenerateRequested)
            {
                _regenerateRequested = false;
                Generate();
            }

            // Executes work queued by other systems (visualiser, later octree/streaming).
            if (Resources != null && Resources.Dispatcher.PendingCount > 0)
            {
                Resources.Dispatcher.Flush();
                LastFlushDispatches = Resources.Dispatcher.DispatchedThisFrame;
            }
        }

        void OnValidate()
        {
            if (_settings == null)
            {
                _settings = new PlanetSettings();
            }
            _settings.Clamp();

            if (Application.isPlaying && _regenerateOnSettingsChange)
            {
                _regenerateRequested = true;
            }
        }

        void OnDestroy()
        {
            DensityField?.Dispose();
            Resources?.Dispose();
            Resources = null;
            DensityField = null;
        }

        /// <summary>One-line diagnostics used by the profiler overlay.</summary>
        public string DescribeState()
        {
            string path = IsGpuPath ? "GPU (compute)" : "CPU reference fallback";
            return $"Path: {path}\nError: {(InitializationError ?? "none")}";
        }
    }
}
