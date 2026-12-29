using System.Collections;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Debugging;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;
using Debug = UnityEngine.Debug;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Runs the default full-resolution probe (64^3 density samples + the complete
    /// compaction chain) and reports measured numbers. Honest scope: the CPU-side submit
    /// cost, dispatch counts and GPU memory are measured here; true GPU kernel duration
    /// needs a GPU timer/profiler capture and is deliberately not asserted.
    /// </summary>
    public sealed class PerformanceSmokeTests
    {
        [UnityTest]
        public IEnumerator FullResolutionProbe_ReportsTimingsAndMemory()
        {
            string error = GPUResourceManager.VerifyEnvironment(out GPUCapabilities capabilities);
            if (error != null)
            {
                Assert.Ignore("Compute shaders are unavailable on this machine: " + error);
            }

            var planetObject = new GameObject("Voxel Planet (perf)");
            var manager = planetObject.AddComponent<VoxelPlanetManager>();
            var visualizer = planetObject.AddComponent<PlanetDensityVisualizer>();

            Stopwatch watch = Stopwatch.StartNew();
            yield return null;

            // First LateUpdate generates the planet and prepares the visualiser.
            yield return null;
            watch.Stop();

            Assert.IsTrue(manager.Planet.IsValid);
            Assert.IsTrue(visualizer.IsReady, "Visualiser did not prepare: " + visualizer.Failure);

            int sampleCount = manager.Planet.ProbeGrid.SampleCount;
            int blocks = visualizer.BlockCount;
            string report = manager.Resources.GetMemoryReport();

            Debug.Log($"[VoxelPlanetEngine] PERF default probe: grid {sampleCount} samples, " +
                      $"density+gradient {(DensityFieldManager.BytesForGrid(sampleCount) / (1024f * 1024f)):F2} MB, " +
                      $"CPU submit {manager.LastGenerateCpuMs:F2} ms, dispatches {manager.LastFlushDispatches}, " +
                      $"compaction blocks {blocks}, frames to ready {Time.frameCount}, wall {watch.Elapsed.TotalMilliseconds:F0} ms");
            Debug.Log($"[VoxelPlanetEngine] PERF memory: {report}");

            Assert.Greater(sampleCount, 200000, "Expected the default 64^3 probe.");
            Assert.Less(manager.LastGenerateCpuMs, 50.0,
                "CPU submit cost per generation must stay small: generation belongs on the GPU.");

            Object.Destroy(planetObject);
            yield return null;
        }
    }
}
