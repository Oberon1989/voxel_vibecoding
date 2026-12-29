using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using VoxelPlanetEngine.GPU;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Validates the GPU prefix-sum module that mesh/voxel compaction depends on.
    /// A silent error here produces duplicated or dropped geometry, so the exclusive scan
    /// is compared against a CPU reference over a synthetic flag pattern.
    /// </summary>
    public sealed class PrefixSumGpuTests
    {
        const int MaxBlocks = 1024;
        const int GroupSize = 256;

        [UnityTest]
        public IEnumerator PrefixSum_MatchesCpuExclusiveScan()
        {
            string error = GPUResourceManager.VerifyEnvironment(out GPUCapabilities capabilities);
            if (error != null)
            {
                Assert.Ignore("Compute shaders are unavailable on this machine: " + error);
            }

            var compute = Resources.Load<ComputeShader>("Shaders/PrefixSum");
            Assert.IsNotNull(compute, "PrefixSum.compute is not in Resources.");

            int kClear = compute.FindKernel("ClearBuffer");
            int kBlockSums = compute.FindKernel("ComputeBlockSums");
            int kScan = compute.FindKernel("ScanBlockSums");
            Assert.GreaterOrEqual(kClear, 0);
            Assert.GreaterOrEqual(kBlockSums, 0);
            Assert.GreaterOrEqual(kScan, 0);

            const int blocks = 7; // intentionally not a power of two
            int total = blocks * GroupSize;

            using (var resources = new GPUResourceManager(capabilities, 0.25f))
            {
                ComputeBuffer values = resources.GetPersistent("Test.Values", total, sizeof(uint), ComputeBufferType.Structured);
                ComputeBuffer blockSums = resources.GetPersistent("Test.BlockSums", MaxBlocks, sizeof(uint), ComputeBufferType.Structured);
                ComputeBuffer blockOffsets = resources.GetPersistent("Test.BlockOffsets", MaxBlocks, sizeof(uint), ComputeBufferType.Structured);
                ComputeBuffer scanOutput = resources.GetPersistent("Test.ScanOutput", 1, sizeof(uint), ComputeBufferType.Structured);

                var flags = new uint[total];
                var random = new System.Random(1234);
                uint expectedTotal = 0;
                for (int i = 0; i < total; i++)
                {
                    // Skewed distribution: dense at the start, sparse at the end.
                    flags[i] = random.NextDouble() < (0.8 - 0.7 * i / total) ? 1u : 0u;
                    expectedTotal += flags[i];
                }
                resources.Upload(values, flags);

                GPUComputeDispatcher dispatcher = resources.Dispatcher;

                dispatcher.Enqueue(compute, kClear, MaxBlocks / 64, 1, 1, "Test.ClearBlockSums")
                    .Buffer("_ClearTarget", blockSums);
                dispatcher.Enqueue(compute, kClear, MaxBlocks / 64, 1, 1, "Test.ClearBlockOffsets")
                    .Buffer("_ClearTarget", blockOffsets);

                dispatcher.Enqueue(compute, kBlockSums, blocks, 1, 1, "Test.ComputeBlockSums")
                    .Buffer("_Values", values)
                    .Buffer("_BlockSums", blockSums);

                dispatcher.Enqueue(compute, kScan, 1, 1, 1, "Test.ScanBlockSums")
                    .Buffer("_BlockSums", blockSums)
                    .Buffer("_BlockOffsets", blockOffsets)
                    .Buffer("_ScanOutput", scanOutput);

                dispatcher.Flush();

                uint[] gpuOffsets = null;
                yield return ReadBuffer(blockOffsets, MaxBlocks, data => gpuOffsets = data);
                uint[] gpuTotal = null;
                yield return ReadBuffer(scanOutput, 1, data => gpuTotal = data);

                var expectedOffsets = new uint[blocks];
                uint running = 0;
                for (int b = 0; b < blocks; b++)
                {
                    expectedOffsets[b] = running;
                    uint blockSum = 0;
                    for (int i = 0; i < GroupSize; i++)
                    {
                        blockSum += flags[b * GroupSize + i];
                    }
                    running += blockSum;
                }

                for (int b = 0; b < blocks; b++)
                {
                    Assert.AreEqual(expectedOffsets[b], gpuOffsets[b],
                        $"Block offset {b} does not match the CPU exclusive scan.");
                }
                // The scan writes an exclusive offset for every one of the 1024 slots, so
                // the slot right after the last real block holds the running total. That
                // also proves the block-sum tail was zeroed: garbage there would inflate it.
                Assert.AreEqual(expectedTotal, gpuOffsets[blocks],
                    "The exclusive scan does not report the total at the first unused slot.");

                Assert.AreEqual(expectedTotal, gpuTotal[0],
                    "GPU prefix sum total does not match the number of set flags.");

                Debug.Log($"[VoxelPlanetEngine] Prefix sum parity: {blocks} blocks, {expectedTotal} set flags, " +
                          $"total from GPU = {gpuTotal[0]}.");
            }
        }

        static IEnumerator ReadBuffer(ComputeBuffer buffer, int expectedLength, Action<uint[]> onComplete)
        {
            uint[] result = null;
            bool finished = false;

            AsyncGPUReadback.Request(buffer, request =>
            {
                if (!request.hasError)
                {
                    result = request.GetData<uint>().ToArray();
                }
                finished = true;
            });

            float start = Time.realtimeSinceStartup;
            while (!finished)
            {
                if (Time.realtimeSinceStartup - start > 60f)
                {
                    Assert.Fail("Prefix sum readback timed out.");
                }
                yield return null;
            }

            Assert.IsNotNull(result, "Prefix sum readback failed.");
            Assert.GreaterOrEqual(result.Length, expectedLength);
            onComplete(result);
        }
    }
}
