using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VoxelV2;

namespace VoxelPlanetEngine.Tests
{
    public sealed class V2MeshIntegrityTests
    {
        const string ScenePath = "Assets/VoxelV2/VoxelV2Demo.unity";

        // Deterministic noisy field for the second test.
        const int NoisySeed = 12345;
        const float NoisyFrequency = 0.00025f;
        const float NoisyHeight = 4000.0f;
        const float NoisyRadius = 30000.0f;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V2MeshHasNoHoles()
        {
#if UNITY_EDITOR
            VoxelGpuHierarchy hierarchy = null;
            yield return LoadHierarchy(result => hierarchy = result);

            // Determinism: the demo camera is static and is the LOD target, so the
            // octree split depends only on the target position and the noise seed.
            // Wait until the active leaf count stops changing before analysing.
            yield return WaitForStableLeaves(hierarchy);

            VoxelPlanet planet = UnityEngine.Object.FindAnyObjectByType<VoxelPlanet>();
            if (planet != null && planet.Definition != null)
            {
                Debug.Log($"[V2MeshIntegrity] Determinism: center={planet.Definition.PlanetCenter} " +
                          $"radius={planet.Definition.PlanetRadius} seed={planet.Definition.NoiseSeed} " +
                          $"frequency={planet.Definition.NoiseFrequency} height={planet.Definition.NoiseHeight} " +
                          $"camera={Camera.main.transform.position}");
            }

            hierarchy.DiagValidateQuadrants();

            hierarchy.DiagValidateFaceRows();

            hierarchy.DiagBuildBoundaryDecisions();

            ValidateClosedManifoldMesh(hierarchy, "DefaultField");
#else
            Assert.Ignore("Mesh integrity checks need the editor.");
            yield break;
#endif
        }

        // Same production GPU pipeline, deterministic noisy density field.
        // The field is re-initialized on the same hierarchy: no CPU mesh path.
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V2NoisySurfaceHasNoHoles()
        {
#if UNITY_EDITOR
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

            Debug.Log($"[V2MeshIntegrity] Noisy field: seed={NoisySeed} " +
                      $"frequency={NoisyFrequency} height={NoisyHeight} radius={NoisyRadius}");

            ValidateClosedManifoldMesh(hierarchy, "NoisyField");
#else
            Assert.Ignore("Mesh integrity checks need the editor.");
            yield break;
#endif
        }

#if UNITY_EDITOR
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

            // Let the last mesh build land.
            for (int i = 0; i < 10; i++)
                yield return null;
        }

        // Closed manifold validation. The test surface is a planet inside the
        // octree root, so every directed mesh edge must be matched by exactly
        // one opposite directed edge.
        static void ValidateClosedManifoldMesh(VoxelGpuHierarchy hierarchy, string label)
        {
            uint activeLeaves = ReadUInt(hierarchy.ActiveLeafCountBuffer);
            uint minLod = ReadUInt(hierarchy.ActiveLeafMinLodBuffer);
            uint maxLod = ReadUInt(hierarchy.ActiveLeafMaxLodBuffer);
            uint rawFlags = ReadUInt(hierarchy.MeshOverflowFlagsBuffer);
            uint overflow = rawFlags & 0x0000FFFFu;

            Debug.Log($"[V2MeshIntegrity] {label} ActiveLeaves={activeLeaves} " +
                      $"LOD=[{minLod}..{maxLod}] Overflow=0x{overflow:X4}");

            Assert.Greater(activeLeaves, 0u, "No active leaves were produced.");
            Assert.Greater(maxLod, minLod, "Only one LOD level was exercised.");

            uint[] idxBuf = new uint[1];
            hierarchy.IndexCountBuffer.GetData(idxBuf, 0, 0, 1);
            uint[] vtxBuf = new uint[1];
            if (hierarchy.VertexCountBuffer != null)
                hierarchy.VertexCountBuffer.GetData(vtxBuf, 0, 0, 1);

            int indexCount = (int)idxBuf[0];
            int vertexCount = (int)vtxBuf[0];

            Assert.Greater(vertexCount, 0, "Mesh has no vertices.");
            Assert.Greater(indexCount, 0, "Mesh has no indices.");
            Assert.AreEqual(0, indexCount % 3, "Index count is not a multiple of 3.");

            // Canonical pipeline counters. Validation only.
            uint[] canon = hierarchy.DiagReadCanonicalAudit();
            Debug.Log($"[V2MeshIntegrity] {label} Canonical: decisions={canon[0]} owned={canon[1]} " +
                      $"quads={canon[2]} tris={canon[3]} missingVertex={canon[4]} " +
                      $"ringBelow3={canon[5]} skippedFiner={canon[6]} notOwner={canon[7]} " +
                      $"overflow={canon[8]} degenerate={canon[9]} indices={canon[10]} " +
                      $"nonFinite={canon[11]} ring3={canon[12]} ring4={canon[13]} " +
                      $"domainRing={canon[14]}");

            Assert.Greater(canon[0], 0u, "Canonical pipeline produced no decisions.");
            Assert.Greater(canon[1], 0u, "Canonical pipeline owned no edges.");
            Assert.Greater(canon[2], 0u, "No quads were produced.");
            Assert.Greater(canon[3], 0u, "No triangles were produced at LOD transitions.");
            Assert.Greater(canon[6], 0u, "No coarse/fine boundary transitions were exercised.");
            Assert.AreEqual(0u, canon[4], "Incident cell without a dual vertex (missing transition vertex).");
            Assert.AreEqual(0u, canon[5], "Incident ring had fewer than three cells.");
            Assert.AreEqual(0u, canon[8], "Canonical decision buffer overflow.");
            Assert.AreEqual(0u, canon[11], "Non-finite density sample on a canonical edge.");
            Assert.AreEqual(0u, canon[7], "Canonical edge discovered by more than one owner.");
            Assert.AreEqual(0u, canon[9], "Degenerate canonical polygon was skipped.");

            var analysis = V2FrameCapture.AnalyzeMesh(hierarchy);
            Debug.Log($"[V2MeshIntegrity] {label} Analysis: verts={analysis.VertexCount} " +
                      $"tris={analysis.TriangleCount} boundaryEdges={analysis.BoundaryEdgeCount} " +
                      $"flippedTris={analysis.FlippedTriangleCount} " +
                      $"degenerateTris={analysis.DegenerateTriangleCount} " +
                      $"duplicateTris={analysis.DuplicateTriangleCount} " +
                      $"invalidIndices={analysis.InvalidIndexCount} " +
                      $"nonManifoldEdges={analysis.NonManifoldEdgeCount} " +
                      $"inconsistentWindingEdges={analysis.InconsistentWindingEdgeCount}");

            Assert.AreEqual(0u, overflow, "Mesh overflow flags are set.");
            Assert.AreEqual(0, analysis.BoundaryEdgeCount,
                $"Mesh has {analysis.BoundaryEdgeCount} open edges (holes).");
            Assert.AreEqual(0, analysis.FlippedTriangleCount,
                $"Mesh has {analysis.FlippedTriangleCount} triangles with inward normals.");
            Assert.AreEqual(0, analysis.DegenerateTriangleCount,
                $"Mesh has {analysis.DegenerateTriangleCount} degenerate triangles.");
            Assert.AreEqual(0, analysis.DuplicateTriangleCount,
                $"Mesh has {analysis.DuplicateTriangleCount} duplicate triangles.");
            Assert.AreEqual(0, analysis.InvalidIndexCount,
                $"Mesh has {analysis.InvalidIndexCount} triangles with invalid vertex indices.");
            Assert.AreEqual(0, analysis.NonManifoldEdgeCount,
                $"Mesh has {analysis.NonManifoldEdgeCount} edges with more than two incident triangles.");
            Assert.AreEqual(0, analysis.InconsistentWindingEdgeCount,
                $"Mesh has {analysis.InconsistentWindingEdgeCount} edges with inconsistent winding.");
        }
#endif

        static uint ReadUInt(GraphicsBuffer buffer)
        {
            if (buffer == null) return 0u;
            uint[] tmp = new uint[1];
            buffer.GetData(tmp, 0, 0, 1);
            return tmp[0];
        }
    }
}
