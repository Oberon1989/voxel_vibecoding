using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace VoxelComponentDCProtoStage5_2Exp.Tests
{
    public sealed class CadcStage5_2MixedLodTests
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

        private static int MixedLevelPolygonCount(CadcRunResult r)
        {
            if (r.AcceptedTriangleCount <= 0 || r.AcceptedRootKeys == null) return 0;
            var groups = new Dictionary<uint, HashSet<int>>();
            for (int t = 0; t < r.AcceptedTriangleCount; t++)
            {
                uint rk = r.AcceptedRootKeys[t];
                if (!groups.TryGetValue(rk, out var set)) { set = new HashSet<int>(); groups[rk] = set; }
                for (int j = 0; j < 3; j++)
                {
                    int vi = r.AcceptedIndices[t * 3 + j];
                    set.Add(vi);
                }
            }
            int mixed = 0;
            foreach (var kv in groups)
            {
                int minL = 99, maxL = -1;
                foreach (int vi in kv.Value)
                {
                    uint prov = r.AcceptedProv[vi];
                    int lvl = (int)(prov & 7u);
                    if (lvl < minL) minL = lvl;
                    if (lvl > maxL) maxL = lvl;
                }
                if (maxL - minL == 1) mixed++;
            }
            return mixed;
        }

        private static void AssertMixedOutcome(CadcRunResult r, bool requireAccept, string name, bool requireMixedLevel = true)
        {
            Assert.AreEqual(0u, r.CanonFail, name + " canonical validation must not fail");
            if (r.RegionValid)
            {
                Assert.Greater(r.AcceptedVertexCount, 0, name + " accepted mesh must have vertices");
                Assert.Greater(r.AcceptedTriangleCount, 0, name + " accepted mesh must have triangles");
                Assert.AreEqual((uint)(r.AcceptedTriangleCount * 3), r.DrawArgsIndexCount, name + " draw args");
                Assert.AreEqual(1u, r.DrawArgsInstanceCount, name + " draw instance");
                Assert.Greater(r.GpuWindingChecked, 0u, name + " GPU winding validation must execute");
                Assert.AreEqual(0u, r.GpuWindingConflicts, name + " winding conflicts must be zero");
                Assert.AreEqual(0u, r.GpuNonManifoldEdges, name + " non-manifold edges must be zero");
                Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, name + " edge ownership errors must be zero");
                if (requireMixedLevel)
                {
                    int mixed = MixedLevelPolygonCount(r);
                    Assert.Greater(mixed, 0, name + " must contain genuine mixed-level surface polygons");
                }
            }
            else
            {
                Assert.AreEqual(0, r.AcceptedVertexCount, name + " rejected region must export zero vertices");
                Assert.AreEqual(0, r.AcceptedTriangleCount, name + " rejected region must export zero triangles");
                Assert.AreNotEqual(0u, r.RejectCode, name + " rejected region needs explicit reject code");
                Assert.AreEqual(0u, r.DrawArgsIndexCount, name + " rejected draw index count");
                Assert.AreEqual(0u, r.DrawArgsInstanceCount, name + " rejected draw instance count");
                if (requireAccept) Assert.Fail(name + " was expected to accept with true mixed-LOD geometry");
            }
        }

        private static void RunM(CadcTestConfig cfg, bool requireAccept, bool requireMixedLevel = true)
        {
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " must be deterministic");
            Assert.IsTrue(cfg.TrueMixedLod, cfg.Name + " must use the true mixed-LOD path");
            AssertMixedOutcome(r, requireAccept, cfg.Name, requireMixedLevel);
        }

        [Test] public void M1_SingleCoarseFineBoundary() { RunM(CadcTestConfigs.M1(), true); }
        [Test] public void M2_MultipleRootsAtCoarseFineInterface() { RunM(CadcTestConfigs.M2(), false, false); }
        [Test] public void M3_TwoSheetsAtCoarseFineInterface() { RunM(CadcTestConfigs.M3(), true); }
        [Test] public void M4_ThinWallCrossingBoundary() { RunM(CadcTestConfigs.M4(), true); }
        [Test] public void M5_OverhangCrossingMultipleLods() { RunM(CadcTestConfigs.M5(), false); }
        [Test] public void M6_CaveRoofCrossingBoundary() { RunM(CadcTestConfigs.M6(), false); }
        [Test] public void M7_TunnelAcrossNeighborLods() { RunM(CadcTestConfigs.M7(), false); }
        [Test] public void M8_MultipleComponentsAtInterface() { RunM(CadcTestConfigs.M8(), true); }
        [Test] public void M10_ThreeLevelJunction() { RunM(CadcTestConfigs.M10(), true); }
        [Test] public void M11_MultipleRootsNearSubdivisionBoundary() { RunM(CadcTestConfigs.M11(), false, false); }
        [Test] public void M12_MixedLevelComplexField() { RunM(CadcTestConfigs.M12(), false); }

        [Test]
        public void M9_SharedFaceTraversalOrderIdentical()
        {
            var ca = CadcTestConfigs.M9A();
            var cb = CadcTestConfigs.M9B();
            var cc = CadcTestConfigs.M9C();
            var (ra, h1a, h2a) = RunTwice(ca);
            var (rb, h1b, h2b) = RunTwice(cb);
            var (rc, h1c, h2c) = RunTwice(cc);
            Assert.AreEqual(h1a, h2a, "M9 A deterministic");
            Assert.AreEqual(h1b, h2b, "M9 B deterministic");
            Assert.AreEqual(h1c, h2c, "M9 C deterministic");
            AssertMixedOutcome(ra, true, ca.Name);
            AssertMixedOutcome(rb, true, cb.Name);
            AssertMixedOutcome(rc, true, cc.Name);
            Assert.AreEqual(ra.AcceptedVertexCount, rb.AcceptedVertexCount, "M9 vertex count A/B");
            Assert.AreEqual(ra.AcceptedTriangleCount, rb.AcceptedTriangleCount, "M9 triangle count A/B");
            Assert.AreEqual(ra.AcceptedVertexCount, rc.AcceptedVertexCount, "M9 vertex count A/C");
            Assert.AreEqual(ra.AcceptedTriangleCount, rc.AcceptedTriangleCount, "M9 triangle count A/C");
            Assert.AreEqual(h1a, h1b, "M9 reversed traversal must produce identical canonical output hash");
            Assert.AreEqual(h1a, h1c, "M9 randomized traversal must produce identical canonical output hash");
        }

        [Test]
        public void S51_ReferencePathParity()
        {
            const string S51_HASH = "BF2ABF0EDC6144E3E19882B20F217915B2F5D1E850EDF80F4D8E6E71E6BA9B54";
            foreach (var cfg in new[] { CadcTestConfigs.S51REF_I1(), CadcTestConfigs.S51REF_I8() })
            {
                Assert.IsFalse(cfg.TrueMixedLod, "Stage 5.1 reference config must not use Stage 5.2 path");
                Assert.IsTrue(cfg.RefineMixedRootFaces, "Stage 5.1 reference config must use uniform surface refinement");
                var (r, h1, h2) = RunTwice(cfg);
                Assert.AreEqual(h1, h2, cfg.Name + " reference deterministic");
                Assert.IsTrue(r.RegionValid, cfg.Name + " reference must be accepted");
                Assert.AreEqual(6248, r.AcceptedVertexCount, cfg.Name + " reference vertex count");
                Assert.AreEqual(12492, r.AcceptedTriangleCount, cfg.Name + " reference triangle count");
                Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " reference winding conflicts");
                Assert.AreEqual(S51_HASH, h1, cfg.Name + " must match the Stage 5.1 reference hash");
            }
        }
    }
}
