#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VoxelV2;
using VoxelV2.Prototype;

namespace VoxelPlanetEngine.Tests
{
    // Isolated prototype validation. This test does not modify production
    // buffers and does not call production dispatches.
    public sealed class V2TransitionPrototypeTests
    {
        const string ScenePath = "Assets/VoxelV2/VoxelV2Demo.unity";

        const int NoisySeed = 12345;
        const float NoisyFrequency = 0.00025f;
        const float NoisyHeight = 4000.0f;
        const float NoisyRadius = 30000.0f;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V2TransitionPrototypeDefaultField()
        {
            VoxelGpuHierarchy hierarchy = null;
            yield return LoadHierarchy(result => hierarchy = result);
            yield return WaitForStableLeaves(hierarchy);

            RunAndReport(hierarchy, "DefaultField");
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V2TransitionPrototypeNoisyField()
        {
            VoxelGpuHierarchy hierarchy = null;
            yield return LoadHierarchy(result => hierarchy = result);

            Vector3 target = Camera.main != null
                ? Camera.main.transform.position
                : Vector3.zero;

            hierarchy.Shutdown();
            yield return null;

            bool initialized = hierarchy.Initialize(
                Vector3.zero,
                NoisyRadius,
                NoisySeed,
                NoisyFrequency,
                NoisyHeight,
                target);

            Assert.IsTrue(initialized, "Noisy re-initialization failed.");
            yield return null;
            yield return WaitForStableLeaves(hierarchy);

            RunAndReport(hierarchy, "NoisyField");
        }

        static void RunAndReport(VoxelGpuHierarchy hierarchy, string label)
        {
            var report = V2TransitionPrototypeRunner.Run(hierarchy, label);
            Debug.Log(report.ToLog());

            Assert.AreEqual(0u, report.SeamHashOverflow, "Seam hash overflow.");
            Assert.AreEqual(0u, report.PolygonOverflow, "Polygon overflow.");
            Assert.AreEqual(0u, report.IndexOverflow, "Index overflow.");
            Assert.AreEqual(0u, report.CoarseFaceMissing, "Coarse face not found.");
            Assert.AreEqual(0u, report.KeyPackOverflow, "Seam key packing overflow.");
            Assert.AreEqual(0u, report.MissingProductionVertex, "Missing production vertex.");
            Assert.AreEqual(0u, report.UnsupportedRingCount, "Unsupported ring count.");
            Assert.AreEqual(0u, report.InvalidRingCells, "Invalid ring cell.");
            Assert.AreEqual(0u, report.DuplicateSeamKeys, "Duplicate seam identity.");
            Assert.AreEqual(0u, report.MissingRingEntries, "Missing ring entry.");
            Assert.AreEqual(0u, report.InvalidIndices, "Invalid prototype index.");
            Assert.AreEqual(0u, report.DegenerateTriangles, "Degenerate prototype triangle.");
            Assert.AreEqual(0u, report.DuplicateTriangles, "Duplicate prototype triangle.");
            Assert.AreEqual(0u, report.SeamFaceErrors, "Seam vertex is not on its transition face.");
            Assert.AreEqual(0u, report.PrototypeSharedSame, "Prototype shared edge has same direction.");
            Assert.AreEqual(0u, report.PrototypeNonManifoldEdges, "Prototype edge is non-manifold.");

            Assert.Greater(report.TransitionEdgesFound, 0u, "No transition edges found.");
            Assert.Greater(report.TransitionEdgesEmitted, 0u, "No transition polygons emitted.");
            Assert.Greater(report.SeamCount, 0u, "No seam vertices allocated.");
            Assert.Greater(report.TriangleCount, 0u, "No prototype triangles emitted.");
        }

        static IEnumerator LoadHierarchy(Action<VoxelGpuHierarchy> assign)
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            VoxelGpuHierarchy hierarchy = null;
            for (int i = 0; i < 1800; i++)
            {
                hierarchy = UnityEngine.Object.FindAnyObjectByType<VoxelGpuHierarchy>();
                if (hierarchy != null && hierarchy.IsInitialized)
                    break;
                yield return null;
            }

            Assert.NotNull(hierarchy, "VoxelGpuHierarchy not found.");
            Assert.IsTrue(hierarchy.IsInitialized, "VoxelGpuHierarchy not initialized.");
            assign(hierarchy);
        }

        static IEnumerator WaitForStableLeaves(VoxelGpuHierarchy hierarchy)
        {
            uint stableCount = ReadUInt(hierarchy.ActiveLeafCountBuffer);
            int stableFrames = 0;

            for (int i = 0; i < 1800; i++)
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
#endif
