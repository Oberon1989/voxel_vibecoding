using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Debugging;
using VoxelPlanetEngine.GPU;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Exercises the whole Stage 1 GPU chain on a real GameObject: density generation,
    /// surface classification, prefix sum, stable compaction, indirect argument generation
    /// and the indirect draw itself. Verifies that surface voxels are actually produced and
    /// that the visualiser reports a usable frame (no shader or binding errors).
    /// </summary>
    public sealed class VisualizerGpuTests
    {
        [UnityTest]
        public IEnumerator Visualizer_CompactsSurfaceVoxelsForIndirectDraw()
        {
            string error = GPUResourceManager.VerifyEnvironment(out GPUCapabilities capabilities);
            if (error != null)
            {
                Assert.Ignore("Compute shaders are unavailable on this machine: " + error);
            }

            var planetObject = new GameObject("Voxel Planet (test)");
            var manager = planetObject.AddComponent<VoxelPlanetManager>();
            var visualizer = planetObject.AddComponent<PlanetDensityVisualizer>();

            manager.Settings.SampleResolution = 24;
            manager.RequestRegenerate();

            // Two frames: the first regenerates the planet and prepares the visualiser,
            // the second draws with the arguments generated on the GPU.
            yield return null;
            yield return null;

            Debug.Log($"[VoxelPlanetEngine] Render pipeline: " +
                      $"{(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.GetType().Name : "Built-in")}");

            Assert.IsTrue(manager.Planet.IsValid, "Planet was not generated.");
            Assert.IsTrue(manager.IsGpuPath, "Expected the GPU path: " + manager.InitializationError);
            Assert.IsNull(visualizer.Failure, "Visualiser failed: " + visualizer.Failure);
            Assert.IsTrue(visualizer.IsReady, "Visualiser did not prepare a frame.");
            Assert.AreEqual(1, visualizer.InstanceDrawCallCount, "Expected exactly one indirect draw call.");

            int instanceCount = -1;
            bool finished = false;
            bool requested = visualizer.RequestInstanceCountReadback(count =>
            {
                instanceCount = count;
                finished = true;
            });
            Assert.IsTrue(requested, "Instance count readback could not be started.");

            float start = Time.realtimeSinceStartup;
            while (!finished)
            {
                if (Time.realtimeSinceStartup - start > 60f)
                {
                    Assert.Fail("Instance count readback timed out.");
                }
                yield return null;
            }

            Debug.Log($"[VoxelPlanetEngine] Visualiser compacted {instanceCount} surface voxels " +
                      $"from {manager.Planet.ProbeGrid.SampleCount} samples " +
                      $"({visualizer.BlockCount} prefix-sum blocks).");

            int sampleCount = manager.Planet.ProbeGrid.SampleCount;
            int capacity = visualizer.InstanceCapacity;

            Object.Destroy(planetObject);
            yield return null;

            Assert.Greater(instanceCount, 0, "No surface voxels were compacted: the isosurface is missing.");
            Assert.LessOrEqual(instanceCount, capacity, "Compaction overflowed the instance buffer.");
            Assert.Less(instanceCount, sampleCount,
                "Surface classification flagged every sample; the sign test is degenerate.");
        }
    }
}
