using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Verifies the GPU density pipeline against the CPU reference implementation.
    /// The GPU is the authoritative path; these tests exist to prove it produces the same
    /// field (and therefore the same surface) as the documented maths.
    /// </summary>
    public sealed class DensityFieldGpuTests
    {
        const float ReadbackTimeoutSeconds = 120f;

        GPUResourceManager _resources;
        DensityFieldManager _density;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            string error = GPUResourceManager.VerifyEnvironment(out GPUCapabilities capabilities);
            if (error != null)
            {
                Assert.Ignore("Compute shaders are unavailable on this machine: " + error);
            }

            _resources = new GPUResourceManager(capabilities, 0.25f);
            _density = new DensityFieldManager(_resources);
            if (_density.InitializationError != null)
            {
                Assert.Ignore("Density field GPU initialisation failed: " + _density.InitializationError);
            }

            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            _density?.Dispose();
            _resources?.Dispose();
            _density = null;
            _resources = null;
        }

        static DensityGridDescGPU BuildSurfaceGrid(in PlanetParameters p, int resolution)
        {
            Vector3 direction = new Vector3(0.35f, 0.18f, 0.92f).normalized;
            Vector3 anchor = PlanetGenerator.AnchorPoint(p, direction);
            float extent = p.VoxelSize * (resolution - 1);
            Vector3 origin = anchor - Vector3.one * extent * 0.5f;
            return DensityGridDescGPU.Create(origin, p.VoxelSize, resolution, resolution, resolution);
        }

        IEnumerator SampleGridOnGpu(PlanetParameters parameters, DensityGridDescGPU grid, Action<float[]> onComplete)
        {
            PlanetDescGPU descriptor = PlanetDescGPU.FromParameters(parameters);
            Assert.IsTrue(_density.Generate(parameters, descriptor, grid), "GPU density generation failed.");
            _resources.Dispatcher.Flush();

            float[] result = null;
            bool finished = false;
            bool requested = _density.RequestDensityReadback(data =>
            {
                result = data;
                finished = true;
            });
            Assert.IsTrue(requested, "Async GPU readback is unavailable, GPU output cannot be verified.");

            float start = Time.realtimeSinceStartup;
            while (!finished)
            {
                if (Time.realtimeSinceStartup - start > ReadbackTimeoutSeconds)
                {
                    Assert.Fail("Density readback timed out.");
                }
                yield return null;
            }

            Assert.IsNotNull(result, "Density readback failed.");
            onComplete(result);
        }

        IEnumerator ReadBuffer<T>(ComputeBuffer buffer, Action<T[]> onComplete) where T : struct
        {
            T[] result = null;
            bool finished = false;
            AsyncGPUReadback.Request(buffer, request =>
            {
                if (!request.hasError)
                {
                    result = request.GetData<T>().ToArray();
                }
                finished = true;
            });

            float start = Time.realtimeSinceStartup;
            while (!finished)
            {
                if (Time.realtimeSinceStartup - start > ReadbackTimeoutSeconds)
                {
                    Assert.Fail("Buffer readback timed out.");
                }
                yield return null;
            }

            Assert.IsNotNull(result, "Buffer readback failed.");
            onComplete(result);
        }

        [UnityTest]
        public IEnumerator Density_MatchesCpuReference()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            const int resolution = 20;
            DensityGridDescGPU grid = BuildSurfaceGrid(p, resolution);

            float[] gpu = null;
            yield return SampleGridOnGpu(p, grid, data => gpu = data);

            var cpu = new float[grid.SampleCount];
            PlanetDensityCpu.SampleGrid(p, new Float3(grid.Origin.x, grid.Origin.y, grid.Origin.z), grid.VoxelSize,
                grid.SizeX, grid.SizeY, grid.SizeZ, cpu);

            double maxDiff = 0d;
            double sum = 0d;
            int worst = 0;
            int signMismatches = 0;
            for (int i = 0; i < gpu.Length; i++)
            {
                double diff = Math.Abs(gpu[i] - cpu[i]);
                sum += diff;
                if (diff > maxDiff)
                {
                    maxDiff = diff;
                    worst = i;
                }
                if ((gpu[i] >= 0f) != (cpu[i] >= 0f))
                {
                    signMismatches++;
                }
            }
            double mean = sum / gpu.Length;

            Debug.Log($"[VoxelPlanetEngine] GPU/CPU density parity over {gpu.Length} samples " +
                      $"(voxel {grid.VoxelSize} m): max |d| = {maxDiff:F5} m, mean = {mean:F7} m, " +
                      $"sign mismatches = {signMismatches}.");

            Assert.Less(maxDiff, 0.5,
                $"GPU density diverges from the CPU reference (index {worst}: gpu={gpu[worst]:F5}, cpu={cpu[worst]:F5}).");
            Assert.Less(mean, 0.02, "Mean GPU/CPU density difference is too large.");
            Assert.AreEqual(0, signMismatches, "Solid/air classification differs between GPU and CPU.");
        }

        [UnityTest]
        public IEnumerator Gradients_MatchCpuReference()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            const int resolution = 16;
            DensityGridDescGPU grid = BuildSurfaceGrid(p, resolution);

            float[] gpuDensity = null;
            yield return SampleGridOnGpu(p, grid, data => gpuDensity = data);

            Vector4[] gpuGradient = null;
            yield return ReadBuffer<Vector4>(_density.GradientBuffer, data => gpuGradient = data);

            var cpuDensity = new float[grid.SampleCount];
            PlanetDensityCpu.SampleGrid(p, new Float3(grid.Origin.x, grid.Origin.y, grid.Origin.z), grid.VoxelSize,
                grid.SizeX, grid.SizeY, grid.SizeZ, cpuDensity);
            var cpuGradient = new float[grid.SampleCount * 4];
            PlanetDensityCpu.ComputeGridGradients(cpuDensity, grid.SizeX, grid.SizeY, grid.SizeZ, grid.VoxelSize, cpuGradient);

            Assert.AreEqual(grid.SampleCount, gpuGradient.Length, "Gradient buffer has the wrong length.");

            double maxGradientDiff = 0d;
            double maxDensityDiff = 0d;
            for (int i = 0; i < grid.SampleCount; i++)
            {
                Vector4 g = gpuGradient[i];
                int o = i * 4;
                maxGradientDiff = Math.Max(maxGradientDiff, Math.Abs(g.x - cpuGradient[o + 0]));
                maxGradientDiff = Math.Max(maxGradientDiff, Math.Abs(g.y - cpuGradient[o + 1]));
                maxGradientDiff = Math.Max(maxGradientDiff, Math.Abs(g.z - cpuGradient[o + 2]));
                maxDensityDiff = Math.Max(maxDensityDiff, Math.Abs(g.w - cpuGradient[o + 3]));
            }

            Debug.Log($"[VoxelPlanetEngine] GPU/CPU gradient parity: max |d grad| = {maxGradientDiff:F5}, " +
                      $"max |d density| = {maxDensityDiff:F5}.");

            Assert.Less(maxGradientDiff, 0.05, "Hermite gradients differ between GPU and CPU.");
            Assert.Less(maxDensityDiff, 0.5, "Interleaved density in the gradient buffer is inconsistent.");
            Assert.AreEqual(gpuDensity[0], gpuGradient[0].w, 1e-4f,
                "Gradient buffer density does not match the density buffer.");
        }

        [UnityTest]
        public IEnumerator Density_IsDeterministicAcrossRuns()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            DensityGridDescGPU grid = BuildSurfaceGrid(p, 14);

            float[] first = null;
            yield return SampleGridOnGpu(p, grid, data => first = data);

            float[] second = null;
            yield return SampleGridOnGpu(p, grid, data => second = data);

            Assert.AreEqual(first.Length, second.Length);
            for (int i = 0; i < first.Length; i++)
            {
                Assert.AreEqual(first[i], second[i],
                    $"GPU density is not deterministic at sample {i}: {first[i]} vs {second[i]}.");
            }
        }

        [UnityTest]
        public IEnumerator PointSampling_MatchesCpuReference()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            PlanetDescGPU descriptor = PlanetDescGPU.FromParameters(p);

            Vector3 direction = new Vector3(0.35f, 0.18f, 0.92f).normalized;
            Vector3 anchor = PlanetGenerator.AnchorPoint(p, direction);

            var points = new Vector3[12];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = anchor + direction * ((i - 6) * p.VoxelSize);
            }

            Vector4[] gpu = null;
            bool finished = false;
            Assert.IsTrue(_density.SamplePointsAsync(descriptor, points, data =>
            {
                gpu = data;
                finished = true;
            }), "GPU point sampling could not be started.");

            float start = Time.realtimeSinceStartup;
            while (!finished)
            {
                if (Time.realtimeSinceStartup - start > ReadbackTimeoutSeconds)
                {
                    Assert.Fail("Point sampling readback timed out.");
                }
                yield return null;
            }
            Assert.IsNotNull(gpu);

            double maxDiff = 0d;
            for (int i = 0; i < points.Length; i++)
            {
                var position = new Float3(points[i].x, points[i].y, points[i].z);
                float cpuDensity = PlanetDensityCpu.SampleDensity(p, position);
                maxDiff = Math.Max(maxDiff, Math.Abs(gpu[i].w - cpuDensity));
            }

            Debug.Log($"[VoxelPlanetEngine] GPU/CPU point sampling parity: max |d| = {maxDiff:F5} m.");
            Assert.Less(maxDiff, 0.5, "Point sampling density differs between GPU and CPU.");
        }
    }
}
