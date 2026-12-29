using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp.Tests
{
    public sealed class CadcStage11IntegrationTests
    {
        private static (CadcRunResult r, string h1, string h2) RunTwice(CadcTestConfig cfg)
        {
            using (var runner = new CadcGpuRunner())
            {
                var r1 = runner.Build(cfg);
                string h1 = CadcEvidence.HashResult(r1);
                var r2 = runner.Build(cfg);
                string h2 = CadcEvidence.HashResult(r2);
                CadcEvidence.Write(cfg, r2, h1, h2);
                return (r2, h1, h2);
            }
        }

        private static void AssertStage5Outcome(CadcRunResult r)
        {
            Assert.AreEqual(0u, r.CanonFail, "Canonical validation must not fail");
            if (r.RegionValid)
            {
                Assert.Greater(r.AcceptedVertexCount, 0, "Accepted mesh must have vertices");
                Assert.Greater(r.AcceptedTriangleCount, 0, "Accepted mesh must have triangles");
                Assert.AreEqual((uint)(r.AcceptedTriangleCount * 3), r.DrawArgsIndexCount,
                    "GPU indirect index count must match accepted triangles");
                Assert.AreEqual(1u, r.DrawArgsInstanceCount, "GPU indirect instance count must be 1 for accepted geometry");
                if (r.GpuWindingChecked > 0u)
                {
                    Assert.AreEqual(0u, r.GpuWindingConflicts, "GPU winding validation must find zero conflicts");
                    Assert.AreEqual(0u, r.GpuNonManifoldEdges, "GPU winding validation must find zero non-manifold edges");
                    Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, "GPU winding validation must find zero edge ownership errors");
                }
            }
            else
            {
                Assert.AreEqual(0, r.AcceptedVertexCount, "Rejected region must export zero vertices");
                Assert.AreEqual(0, r.AcceptedTriangleCount, "Rejected region must export zero triangles");
                Assert.AreNotEqual(0u, r.RejectCode, "Rejected region must have an explicit reject code");
                Assert.AreEqual(0u, r.DrawArgsIndexCount, "Rejected region must generate zero indirect indices");
                Assert.AreEqual(0u, r.DrawArgsInstanceCount, "Rejected region must generate zero indirect instances");
            }
            Assert.Greater(r.BufferMemoryBytes, 0, "Buffer memory accounting must be present");
            Assert.Greater(r.PeakMemoryBytes, r.BufferMemoryBytes - 1, "Peak memory accounting must include buffers");
        }

        private static void RunScenario(CadcTestConfig cfg)
        {
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " must be deterministic");
            AssertStage5Outcome(r);
        }

        [Test] public void I1_PlanetBaseline() { RunScenario(CadcTestConfigs.I1()); }
        [Test] public void I2_PlanetNoise() { RunScenario(CadcTestConfigs.I2()); }
        [Test] public void I3_HighAmplitudeTerrain() { RunScenario(CadcTestConfigs.I3()); }
        [Test] public void I4_CaveSystem() { RunScenario(CadcTestConfigs.I4()); }
        [Test] public void I5_Overhangs() { RunScenario(CadcTestConfigs.I5()); }
        [Test] public void I6_ThinWalls() { RunScenario(CadcTestConfigs.I6()); }
        [Test] public void I7_MultipleComponents() { RunScenario(CadcTestConfigs.I7()); }
        [Test] public void I8_MixedLodPlanet() { RunScenario(CadcTestConfigs.I8()); }
        [Test] public void I9_CrossRegionCave() { RunScenario(CadcTestConfigs.I9()); }
        [Test] public void I10_ComplexMixedLod() { RunScenario(CadcTestConfigs.I10()); }

        [Test]
        public void I10_CaveTermAffectsField()
        {
            using (var runner = new CadcGpuRunner())
            {
                var cave = runner.Build(CadcTestConfigs.I10CaveProbe());
                var noCave = runner.Build(CadcTestConfigs.I10NoCaveProbe());
                CadcEvidence.Write(CadcTestConfigs.I10CaveProbe(), cave, CadcEvidence.HashResult(cave), CadcEvidence.HashResult(cave));
                CadcEvidence.Write(CadcTestConfigs.I10NoCaveProbe(), noCave, CadcEvidence.HashResult(noCave), CadcEvidence.HashResult(noCave));
                Assert.Greater(cave.FieldProbeA, 0.0f, "Cave carve must make the planet center empty (positive field)");
                Assert.Less(noCave.FieldProbeA, 0.0f, "Without cave carve the planet center must be solid (negative field)");
                Assert.AreNotEqual(cave.FieldProbeB, noCave.FieldProbeB, "Cave term must change the field at the probe point");
                if (cave.RegionValid)
                {
                    Assert.AreEqual(0u, cave.GpuWindingConflicts, "Accepted cave-corrected geometry must have zero winding conflicts");
                    Assert.AreEqual(0u, cave.GpuNonManifoldEdges, "Accepted cave-corrected geometry must be manifold");
                }
                else
                {
                    Assert.AreNotEqual(0u, cave.RejectCode, "Rejected cave-corrected geometry must have an explicit reason");
                    Assert.AreEqual(0, cave.AcceptedTriangleCount, "Rejected cave-corrected geometry must export no triangles");
                }
            }
        }

        [Test]
        public void Negative_WindingConflictDetected()
        {
            var cfg = CadcTestConfigs.NegativeWindingConflict();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "Negative test run must be deterministic");
            Assert.Greater(r.GpuWindingChecked, 0u, "GPU winding validator must execute on the negative test");
            Assert.Greater(r.GpuWindingConflicts, 0u, "GPU winding validator must detect the injected orientation conflict");
            Assert.IsTrue(cfg.InjectWindingConflict, "Negative test must be the deliberate injected-conflict config");
        }

        [Test]
        public void S5_CapacityOverflowExplicitReject()
        {
            // GPU capacity overflow must reject explicitly and never corrupt accepted arrays.
            var cfg = CadcTestConfigs.T10cSheetOverflow();
            using (var runner = new CadcGpuRunner())
            {
                var r = runner.Build(cfg);
                Assert.IsFalse(r.RegionValid, "Capacity overflow must reject");
                Assert.AreNotEqual(0u, r.RejectCode, "Capacity overflow needs explicit reject code");
                Assert.AreEqual(0, r.AcceptedVertexCount);
                Assert.AreEqual(0, r.AcceptedTriangleCount);
                Assert.AreEqual(0, r.DrawArgsIndexCount);
                Assert.AreEqual(0u, r.DrawArgsInstanceCount);
                Assert.IsNotNull(r.AcceptedPositions);
                Assert.AreEqual(0, r.AcceptedPositions.Length);
                Assert.AreEqual(0, r.AcceptedIndices.Length);
            }
        }

        [Test]
        public void S5_UnityRenderingAcceptedAndRejected()
        {
            var cfg = CadcTestConfigs.I1();
            CadcRunResult r;
            using (var runner = new CadcGpuRunner()) r = runner.Build(cfg);
            Assert.IsTrue(r.RegionValid, "I1 planet baseline must be accepted for the rendering test");
            var go = new GameObject("Stage5RenderTest");
            try
            {
                var renderer = go.AddComponent<CadcStage11Renderer>();
                renderer.EnsureComponents();
                renderer.ApplyResult(r, cfg.FineDim * 0.015625f);
                Assert.IsTrue(renderer.LastAcceptedBinding);
                Assert.IsTrue(renderer.AcceptedMeshRenderer.enabled);
                Assert.IsNotNull(renderer.AcceptedMeshFilter.sharedMesh);
                Assert.AreEqual(r.AcceptedVertexCount, renderer.AcceptedMeshFilter.sharedMesh.vertexCount);
                Assert.AreEqual(r.AcceptedTriangleCount, renderer.AcceptedMeshFilter.sharedMesh.triangles.Length / 3);
                Assert.IsNotNull(renderer.AcceptedMeshFilter.sharedMesh.normals);
                Assert.AreEqual(r.AcceptedVertexCount, renderer.AcceptedMeshFilter.sharedMesh.normals.Length);
                Assert.IsNotNull(renderer.AcceptedMeshRenderer.sharedMaterial);
                renderer.SetWireframe(true);
                Assert.IsTrue(renderer.WireframeOverlay != null && renderer.WireframeOverlay.activeSelf);
                renderer.SetWireframe(false);
                Assert.IsFalse(renderer.WireframeOverlay.activeSelf);
                renderer.SetLODBoundary(true);
                Assert.IsTrue(renderer.LodBoundaryOverlay != null && renderer.LodBoundaryOverlay.activeSelf);

                // Rejected diagnostic geometry must never bind to the accepted renderer.
                var rejCfg = CadcTestConfigs.SF1_EdgeRootBoundaryExact();
                using (var runner = new CadcGpuRunner())
                {
                    var rr = runner.Build(rejCfg);
                    Assert.IsFalse(rr.RegionValid);
                    renderer.ApplyResult(rr, 0.5f);
                    Assert.IsFalse(renderer.LastAcceptedBinding);
                    Assert.IsFalse(renderer.AcceptedMeshRenderer.enabled);
                    Assert.IsNull(renderer.AcceptedMeshFilter.sharedMesh);
                    Assert.IsTrue(renderer.RejectedDiagnostic != null && renderer.RejectedDiagnostic.activeSelf);
                    StringAssert.Contains("REJECTED", renderer.LastStatus);
                    Assert.AreEqual(rr.RejectCode, renderer.LastRejectCode);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
