using System;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Generation
{
    /// <summary>
    /// Owns the density field resources and its GPU pipeline. Systems ask for a grid or a
    /// point set to be sampled; the manager binds buffers, enqueues the kernels in
    /// dependency order and never reads data back to the CPU unless explicitly requested
    /// (AsyncGPUReadback, used only by tests, physics preparation and the debug readout).
    ///
    /// When compute shaders are unavailable it falls back to the CPU reference
    /// implementation (<see cref="PlanetDensityCpu"/>) with identical semantics.
    /// </summary>
    public sealed class DensityFieldManager : IDisposable
    {
        // Kernel labels (also used as profiler marker names and cancellation keys).
        public const string KernelSampleGrid = "DensityField.SampleGrid";
        public const string KernelGradients = "DensityField.Gradients";
        public const string KernelSamplePoints = "DensityField.SamplePoints";

        readonly GPUResourceManager _resources;
        readonly ComputeShader _compute;

        int _kSampleGrid = -1;
        int _kGradients = -1;
        int _kSamplePoints = -1;

        bool _hasData;
        int _generationVersion;
        PlanetParameters _parameters;

        public DensityFieldManager(GPUResourceManager resources)
        {
            _resources = resources ?? throw new ArgumentNullException(nameof(resources));

            if (_resources.Capabilities.SupportsCompute)
            {
                _compute = Resources.Load<ComputeShader>("Shaders/DensityField");
                if (_compute == null)
                {
                    InitializationError = "Compute shader 'Resources/Shaders/DensityField.compute' was not found. " +
                                          "Verify that the VoxelPlanetEngine folder was imported completely.";
                }
                else
                {
                    _kSampleGrid = _compute.FindKernel("SampleDensityGrid");
                    _kGradients = _compute.FindKernel("ComputeGradients");
                    _kSamplePoints = _compute.FindKernel("SamplePoints");

                    if (_kSampleGrid < 0 || _kGradients < 0 || _kSamplePoints < 0)
                    {
                        InitializationError = "DensityField.compute is missing one of the kernels " +
                                              "'SampleDensityGrid', 'ComputeGradients', 'SamplePoints'.";
                    }
                }
            }
        }

        /// <summary>True when the GPU path is active; false means the CPU reference path.</summary>
        public bool IsGpuPath => _compute != null && InitializationError == null;

        /// <summary>Non-null when the manager cannot run at all.</summary>
        public string InitializationError { get; private set; }

        public bool HasData => _hasData;
        public int GenerationVersion => _generationVersion;
        public DensityGridDescGPU Grid { get; private set; }
        public ComputeBuffer DensityBuffer { get; private set; }
        public ComputeBuffer GradientBuffer { get; private set; }

        /// <summary>Wall-clock time of the last synchronous (CPU fallback) generation, milliseconds.</summary>
        public double LastCpuGenerationMs { get; private set; }

        /// <summary>Largest number of samples the pool can host for a grid (4 B density + 16 B gradient).</summary>
        public int MaxGridSamples
        {
            get
            {
                long usable = Math.Max(_resources.MemoryBudgetBytes / 2, 1024 * 1024);
                long perSample = 4L + 16L;
                long samples = usable / perSample;
                return (int)Math.Min(samples, 256L * 1024L * 1024L / perSample);
            }
        }

        /// <summary>Bytes a grid with the given sample count occupies on the GPU.</summary>
        public static long BytesForGrid(int sampleCount) => (long)sampleCount * 20L;

        /// <summary>
        /// Samples the density field over a regular grid and computes the Hermite gradients.
        /// The density buffer is left resident on the GPU; nothing is read back.
        /// </summary>
        public bool Generate(in PlanetParameters parameters, in PlanetDescGPU descriptor, in DensityGridDescGPU grid)
        {
            if (InitializationError != null)
            {
                return false;
            }

            int total = grid.SampleCount;
            if (total <= 0 || grid.SizeX < 2 || grid.SizeY < 2 || grid.SizeZ < 2)
            {
                InitializationError = $"Invalid density grid ({grid.SizeX}x{grid.SizeY}x{grid.SizeZ}).";
                return false;
            }
            if (total > MaxGridSamples)
            {
                InitializationError =
                    $"Grid of {total} samples ({BytesForGrid(total) / (1024 * 1024)} MB) exceeds the GPU budget " +
                    $"(max {MaxGridSamples} samples). Reduce SampleResolution or raise VramFraction.";
                return false;
            }

            _parameters = parameters;
            Grid = grid;

            DensityBuffer = _resources.GetPersistent("DensityField.Density", total, sizeof(float), ComputeBufferType.Structured);
            GradientBuffer = _resources.GetPersistent("DensityField.Gradient", total, 16, ComputeBufferType.Structured);

            if (IsGpuPath)
            {
                ScheduleGpuGeneration(descriptor, grid, total);
            }
            else
            {
                GenerateOnCpu(grid, total);
            }

            _hasData = true;
            _generationVersion++;
            InitializationError = null;
            return true;
        }

        void ScheduleGpuGeneration(in PlanetDescGPU descriptor, in DensityGridDescGPU grid, int total)
        {
            ComputeBuffer planetBuffer = _resources.GetPersistent(
                "DensityField.PlanetDesc", 1, PlanetDescGPU.StrideBytes, ComputeBufferType.Structured);
            ComputeBuffer gridBuffer = _resources.GetPersistent(
                "DensityField.GridDesc", 1, DensityGridDescGPU.StrideBytes, ComputeBufferType.Structured);

            _resources.Upload(planetBuffer, descriptor);
            _resources.Upload(gridBuffer, grid);

            // 4x4x4 threads per group, one sample per thread.
            int gx = (grid.SizeX + 3) / 4;
            int gy = (grid.SizeY + 3) / 4;
            int gz = (grid.SizeZ + 3) / 4;

            _resources.Dispatcher.Enqueue(_compute, _kSampleGrid, gx, gy, gz, KernelSampleGrid)
                .Buffer("_Planet", planetBuffer)
                .Buffer("_Grid", gridBuffer)
                .Buffer("_Density", DensityBuffer);

            // Gradients are derived from the sampled grid (never re-evaluated), so a node
            // shared by two consumers always sees identical Hermite data.
            _resources.Dispatcher.Enqueue(_compute, _kGradients, gx, gy, gz, KernelGradients)
                .Buffer("_Grid", gridBuffer)
                .Buffer("_Density", DensityBuffer)
                .Buffer("_Gradient", GradientBuffer);

            Debug.Assert(DensityBuffer.count >= total, "Density buffer smaller than requested grid.");
        }

        void GenerateOnCpu(in DensityGridDescGPU grid, int total)
        {
            var density = new float[total];
            var gradient = new float[total * 4];
            var watch = System.Diagnostics.Stopwatch.StartNew();

            Float3 origin = new Float3(grid.OriginVoxel.x, grid.OriginVoxel.y, grid.OriginVoxel.z);
            PlanetDensityCpu.SampleGrid(_parameters, origin, grid.VoxelSize, grid.SizeX, grid.SizeY, grid.SizeZ, density);
            PlanetDensityCpu.ComputeGridGradients(density, grid.SizeX, grid.SizeY, grid.SizeZ, grid.VoxelSize, gradient);

            DensityBuffer.SetData(density);
            GradientBuffer.SetData(gradient);

            watch.Stop();
            LastCpuGenerationMs = watch.Elapsed.TotalMilliseconds;
            Debug.LogWarning($"[VoxelPlanetEngine] Compute shaders unavailable ({_resources.Capabilities.UnsupportedReason}). " +
                             $"Density field generated on the CPU reference path in {LastCpuGenerationMs:F0} ms.");
        }

        /// <summary>
        /// Asynchronously reads the density grid back. Returns false when readback is not
        /// available. The callback receives a copy owned by the caller and may run on a
        /// later frame.
        /// </summary>
        public bool RequestDensityReadback(Action<float[]> onComplete)
        {
            if (!_hasData || DensityBuffer == null)
            {
                onComplete?.Invoke(null);
                return false;
            }
            if (!_resources.Capabilities.SupportsAsyncReadback)
            {
                onComplete?.Invoke(null);
                return false;
            }

            AsyncGPUReadback.Request(DensityBuffer, request =>
            {
                if (request.hasError)
                {
                    Debug.LogError("[VoxelPlanetEngine] AsyncGPUReadback failed for the density grid.");
                    onComplete?.Invoke(null);
                    return;
                }

                // The pooled buffer is rounded up to its size class, so only the samples
                // that belong to the grid are handed to the caller.
                float[] raw = request.GetData<float>().ToArray();
                int count = Mathf.Min(Grid.SampleCount, raw.Length);
                if (count == raw.Length)
                {
                    onComplete?.Invoke(raw);
                    return;
                }

                var trimmed = new float[count];
                Array.Copy(raw, trimmed, count);
                onComplete?.Invoke(trimmed);
            });
            return true;
        }

        /// <summary>
        /// Samples density and analytic gradient at arbitrary planet-space points on the
        /// GPU and reads the result back asynchronously. Used by physics probes and tests.
        /// </summary>
        public bool SamplePointsAsync(in PlanetDescGPU descriptor, Vector3[] points, Action<Vector4[]> onComplete)
        {
            if (!IsGpuPath || points == null || points.Length == 0)
            {
                onComplete?.Invoke(null);
                return false;
            }
            if (!_resources.Capabilities.SupportsAsyncReadback)
            {
                onComplete?.Invoke(null);
                return false;
            }

            int count = points.Length;
            ComputeBuffer pointBuffer = _resources.GetPersistent(
                "DensityField.Points", count, 16, ComputeBufferType.Structured);
            ComputeBuffer resultBuffer = _resources.GetPersistent(
                "DensityField.PointData", count, 16, ComputeBufferType.Structured);
            ComputeBuffer planetBuffer = _resources.GetPersistent(
                "DensityField.PlanetDesc", 1, PlanetDescGPU.StrideBytes, ComputeBufferType.Structured);

            var packed = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                packed[i] = new Vector4(points[i].x, points[i].y, points[i].z, 0f);
            }

            _resources.Upload(planetBuffer, descriptor);
            _resources.Upload(pointBuffer, packed);

            _resources.Dispatcher.Enqueue(_compute, _kSamplePoints, (count + 63) / 64, 1, 1, KernelSamplePoints)
                .Buffer("_Planet", planetBuffer)
                .Buffer("_Points", pointBuffer)
                .Buffer("_PointData", resultBuffer)
                .Int("_PointCount", count);
            _resources.Dispatcher.Flush();

            AsyncGPUReadback.Request(resultBuffer, request =>
            {
                if (request.hasError)
                {
                    onComplete?.Invoke(null);
                    return;
                }

                Vector4[] raw = request.GetData<Vector4>().ToArray();
                if (raw.Length == count)
                {
                    onComplete?.Invoke(raw);
                    return;
                }

                var trimmed = new Vector4[count];
                Array.Copy(raw, trimmed, count);
                onComplete?.Invoke(trimmed);
            });
            return true;
        }

        public void Dispose()
        {
            DensityBuffer = null;
            GradientBuffer = null;
            _hasData = false;
        }
    }
}
