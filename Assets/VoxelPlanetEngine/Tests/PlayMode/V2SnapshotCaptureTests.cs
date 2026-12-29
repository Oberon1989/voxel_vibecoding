using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VoxelV2;

namespace VoxelPlanetEngine.Tests
{
    // Diagnostic PlayMode test for the GPU snapshot capture.
    //
    // It freezes the hierarchy, captures the octree state with AsyncGPUReadback,
    // writes a versioned snapshot file, re-reads it and checks the hash. A second
    // capture of the unchanged hierarchy must produce the same hash.
    public sealed class V2SnapshotCaptureTests
    {
        const string ScenePath = "Assets/VoxelV2/VoxelV2Demo.unity";

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V2SnapshotCaptureIsValid()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            VoxelGpuHierarchy hierarchy = null;

            for (int i = 0; i < 1800; i++)
            {
                hierarchy = Object.FindAnyObjectByType<VoxelGpuHierarchy>();
                if (hierarchy != null && hierarchy.IsInitialized)
                    break;
                yield return null;
            }

            Assert.NotNull(hierarchy, "VoxelGpuHierarchy not found.");
            Assert.IsTrue(hierarchy.IsInitialized, "VoxelGpuHierarchy not initialized.");

            // Wait for a stable topology: the leaf count must stop changing.
            uint stableCount = ReadUInt(hierarchy.ActiveLeafCountBuffer);
            int stableFrames = 0;

            for (int i = 0; i < 2400; i++)
            {
                uint count = ReadUInt(hierarchy.ActiveLeafCountBuffer);

                if (count == stableCount)
                {
                    stableFrames++;
                    if (stableFrames >= 120)
                        break;
                }
                else
                {
                    stableCount = count;
                    stableFrames = 0;
                }

                yield return null;
            }

            for (int i = 0; i < 10; i++)
                yield return null;

            int generation = hierarchy.TopologyGeneration;

            Debug.Log($"[V2SnapshotCapture] start generation={generation} leaves={stableCount} " +
                      $"stableFrames={stableFrames}");

            yield return hierarchy.DiagCaptureSnapshotCoroutine();

            VoxelGpuHierarchy.SnapshotCaptureResult first = hierarchy.LastSnapshot;

            Debug.Log($"[V2SnapshotCapture] first {hierarchy.DescribeLastSnapshot()}");

            Assert.IsNotNull(first, "No capture result.");
            Assert.IsTrue(first.ok, $"Capture failed at stage={first.stage} error={first.error}");
            Assert.IsNotNull(first.path, "Snapshot path is null.");
            Assert.IsTrue(System.IO.File.Exists(first.path), $"Snapshot file missing: {first.path}");
            Assert.Greater(first.bytes, 0L, "Snapshot file is empty.");
            Assert.AreEqual(9, first.bufferCount, "Unexpected captured buffer count.");
            Assert.AreEqual(generation, hierarchy.TopologyGeneration,
                "Topology generation changed during capture.");

            // The written file must verify again on a fresh read.
            uint verifyHash;
            string verifyError;

            Assert.IsTrue(hierarchy.VerifySnapshotFile(first.path, out verifyHash, out verifyError),
                $"Snapshot verification failed: {verifyError}");
            Assert.AreEqual(first.hash, verifyHash, "Hash differs after re-reading the file.");

            // A second capture of the unchanged hierarchy must be identical.
            yield return hierarchy.DiagCaptureSnapshotCoroutine();

            VoxelGpuHierarchy.SnapshotCaptureResult second = hierarchy.LastSnapshot;

            Debug.Log($"[V2SnapshotCapture] second {hierarchy.DescribeLastSnapshot()}");

            Assert.IsNotNull(second, "No second capture result.");
            Assert.IsTrue(second.ok, $"Second capture failed at stage={second.stage} error={second.error}");
            Assert.AreEqual(first.hash, second.hash,
                "Two captures of the unchanged hierarchy produced different hashes.");
            Assert.AreEqual(first.bytes, second.bytes, "Snapshot sizes differ between captures.");

            Debug.Log($"[V2SnapshotCapture] PASS path={first.path} bytes={first.bytes} " +
                      $"hash=0x{first.hash:X8} buffers={first.bufferCount}");
#else
            Assert.Ignore("Snapshot capture needs the editor.");
            yield break;
#endif
        }

        static uint ReadUInt(GraphicsBuffer buffer)
        {
            if (buffer == null) return 0u;
            uint[] tmp = new uint[1];
            buffer.GetData(tmp, 0, 0, 1);
            return tmp[0];
        }
    }
}
