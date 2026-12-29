using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Tests that protect the contract between C# and HLSL (struct sizes, grid indexing)
    /// and the pool/queue logic. Nothing here touches the GPU, so it must pass on any
    /// machine, including CI runners without a graphics device.
    /// </summary>
    public sealed class GpuLayoutAndPoolTests
    {
        [Test]
        public void StructLayouts_MatchHlslStrides()
        {
            Assert.IsNull(GPUStructLayouts.Validate(), "A C# GPU struct does not match its HLSL stride.");
            Assert.AreEqual(128, GPUStructLayouts.PlanetDescSize);
            Assert.AreEqual(32, GPUStructLayouts.DensityGridDescSize);
            Assert.AreEqual(32, GPUStructLayouts.VoxelInstanceSize);
            Assert.AreEqual(16, GPUStructLayouts.Int4Size);
        }

        [Test]
        public void PlanetDescriptor_PacksEveryParameter()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            p.CenterX = 1000d;
            p.CenterY = -2000d;
            p.CenterZ = 3000d;

            PlanetDescGPU d = PlanetDescGPU.FromParameters(p);

            Assert.AreEqual(1000f, d.CenterRadius.x);
            Assert.AreEqual(-2000f, d.CenterRadius.y);
            Assert.AreEqual(3000f, d.CenterRadius.z);
            Assert.AreEqual(p.Radius, d.CenterRadius.w);

            Assert.AreEqual(p.VoxelSize, d.ScaleParams.x);
            Assert.AreEqual(p.SeaLevel, d.ScaleParams.y);
            Assert.AreEqual(p.SurfaceHeight, d.ScaleParams.z);
            Assert.AreEqual(p.CaveAmplitude, d.ScaleParams.w);

            Assert.AreEqual(p.ContinentScale, d.NoiseFreqs.x);
            Assert.AreEqual(p.RegionalScale, d.NoiseFreqs.y);
            Assert.AreEqual(p.LocalScale, d.NoiseFreqs.z);
            Assert.AreEqual(p.WarpScale, d.NoiseFreqs.w);

            Assert.AreEqual(p.ContinentAmplitude, d.NoiseAmps.x);
            Assert.AreEqual(p.MountainAmplitude, d.NoiseAmps.y);
            Assert.AreEqual(p.LocalAmplitude, d.NoiseAmps.z);
            Assert.AreEqual(p.OverhangAmplitude, d.NoiseAmps.w);

            Assert.AreEqual(p.CaveThreshold, d.NoiseShape.x);
            Assert.AreEqual(p.Caveness, d.NoiseShape.y);
            Assert.AreEqual(p.CaveScale, d.NoiseShape.z);
            Assert.AreEqual(p.OverhangScale, d.NoiseShape.w);

            Assert.AreEqual(p.Seed, d.Ints.X);
            Assert.AreEqual(p.PlanetOctaves, d.Ints.Y);
            Assert.AreEqual(p.RegionalOctaves, d.Ints.Z);
            Assert.AreEqual(p.LocalOctaves, d.Ints.W);

            Assert.AreEqual(1, d.Flags.X, "Caves flag not packed.");
            Assert.AreEqual(1, d.Flags.Y, "Oceans flag not packed.");
            Assert.AreEqual(1, d.Flags.Z, "Overhangs flag not packed.");
            Assert.AreEqual(0, d.Flags.W);

            Assert.AreEqual(p.WarpStrength, d.Extra.x);
            Assert.AreEqual(p.SnowLine, d.Extra.y);
        }

        [Test]
        public void GridDescriptor_MatchesKernelIndexing()
        {
            var origin = new Vector3(10f, -20f, 30f);
            DensityGridDescGPU grid = DensityGridDescGPU.Create(origin, 64f, 4, 5, 6);

            Assert.AreEqual(4, grid.SizeX);
            Assert.AreEqual(5, grid.SizeY);
            Assert.AreEqual(6, grid.SizeZ);
            Assert.AreEqual(120, grid.SampleCount);
            Assert.AreEqual(64f, grid.VoxelSize);

            // Kernel: index = x + Nx * (y + Ny * z)
            Assert.AreEqual(0, grid.SampleIndex(0, 0, 0));
            Assert.AreEqual(3, grid.SampleIndex(3, 0, 0));
            Assert.AreEqual(4, grid.SampleIndex(0, 1, 0));
            Assert.AreEqual(4 * 5, grid.SampleIndex(0, 0, 1));
            Assert.AreEqual(1 + 4 * (2 + 5 * 3), grid.SampleIndex(1, 2, 3));

            // Kernel: position = origin + index * voxelSize
            Vector3 pos = grid.SamplePosition(1, 2, 3);
            Assert.AreEqual(10f + 64f, pos.x, 1e-4f);
            Assert.AreEqual(-20f + 128f, pos.y, 1e-4f);
            Assert.AreEqual(30f + 192f, pos.z, 1e-4f);
        }

        [Test]
        public void BufferPool_SizeClassesArePowerOfTwoMinimum64()
        {
            Assert.AreEqual(64, GPUBufferPool.SizeClassFor(1));
            Assert.AreEqual(64, GPUBufferPool.SizeClassFor(64));
            Assert.AreEqual(128, GPUBufferPool.SizeClassFor(65));
            Assert.AreEqual(1024, GPUBufferPool.SizeClassFor(1000));
            Assert.AreEqual(1024, GPUBufferPool.SizeClassFor(1024));
            Assert.AreEqual(2048, GPUBufferPool.SizeClassFor(1025));
            Assert.AreEqual(262144, GPUBufferPool.SizeClassFor(262144));
            Assert.AreEqual(524288, GPUBufferPool.SizeClassFor(262145));
        }

        [Test]
        public void BufferPool_AccountsBytesPerSizeClass()
        {
            Assert.AreEqual(64L * 4L, GPUBufferPool.BytesFor(64, 4));
            Assert.AreEqual(1024L * 16L, GPUBufferPool.BytesFor(1024, 16));
            Assert.AreEqual(262144L * 20L, GPUBufferPool.BytesFor(262144, 20));
        }

        [Test]
        public void BufferPool_EnforcesMinimumBudgetAndTrimsEmptyPool()
        {
            var pool = new GPUBufferPool(0);
            Assert.GreaterOrEqual(pool.BudgetBytes, 16L * 1024L * 1024L);
            Assert.IsTrue(pool.TrimToBudget());
            Assert.AreEqual(0L, pool.InUseBytes);
            Assert.AreEqual(0L, pool.FreeBytes);
            pool.Dispose();

            pool = new GPUBufferPool(256L * 1024L * 1024L);
            Assert.AreEqual(256L * 1024L * 1024L, pool.BudgetBytes);
            Assert.IsTrue(pool.TrimToBudget(GPUBufferPool.BytesFor(1024, 16)));
            pool.Dispose();
        }

        [Test]
        public void Dispatcher_RejectsWorkWhenComputeIsUnsupported()
        {
            var capabilities = default(GPUCapabilities);
            Assert.IsFalse(capabilities.SupportsCompute);

            var dispatcher = new GPUComputeDispatcher(capabilities);
            dispatcher.Enqueue(null, 0, 1, 1, 1, "Invalid.NullShader");
            Assert.AreEqual(0, dispatcher.PendingCount);
            Assert.AreEqual(1, dispatcher.DroppedDispatches);

            dispatcher.Dispose();
        }

        [Test]
        public void Dispatcher_QueueIsOrderedAndCancellable()
        {
            GPUCapabilities capabilities = GPUCapabilities.Detect();
            if (!capabilities.SupportsCompute)
            {
                Assert.Ignore("No compute device: " + capabilities.UnsupportedReason);
            }

            var shader = Resources.Load<ComputeShader>("Shaders/DensityField");
            Assert.IsNotNull(shader, "DensityField.compute is not in Resources.");

            var dispatcher = new GPUComputeDispatcher(capabilities);
            dispatcher.Enqueue(shader, 0, 1, 1, 1, "Chunk.A");
            dispatcher.Enqueue(shader, 0, 2, 1, 1, "Chunk.B");
            dispatcher.Enqueue(shader, 0, 3, 1, 1, "Chunk.A");

            Assert.AreEqual(3, dispatcher.PendingCount);
            Assert.AreEqual(2, dispatcher.CountPending("Chunk.A"));
            Assert.AreEqual(2, dispatcher.CancelPending("Chunk.A"));
            Assert.AreEqual(1, dispatcher.PendingCount);
            Assert.AreEqual(0, dispatcher.DispatchedThisFrame);

            // Queue is cleared on dispose without dispatching unbound work.
            dispatcher.Dispose();
        }

        [Test]
        public void DensityFieldManager_RejectsOversizedGridsBeforeAllocating()
        {
            var capabilities = GPUCapabilities.Detect();
            using (var resources = new GPUResourceManager(capabilities, 0.25f))
            using (var density = new DensityFieldManager(resources))
            {
                Assert.Greater(density.MaxGridSamples, 0);

                PlanetParameters p = TestPlanets.EarthLike();
                PlanetDescGPU descriptor = PlanetDescGPU.FromParameters(p);
                DensityGridDescGPU huge = DensityGridDescGPU.Create(Vector3.zero, p.VoxelSize, 1024, 1024, 1024);

                Assert.IsFalse(density.Generate(p, descriptor, huge),
                    "An oversized grid must be rejected instead of exhausting GPU memory.");
                StringAssert.Contains("exceeds the GPU budget", density.InitializationError);
            }
        }
    }
}
