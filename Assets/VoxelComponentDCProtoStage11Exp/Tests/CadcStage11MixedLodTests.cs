using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace VoxelComponentDCProtoStage11Exp.Tests
{
    public sealed class CadcStage11MixedLodTests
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
                for (int j = 0; j < 3; j++) set.Add(r.AcceptedIndices[t * 3 + j]);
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

        private static void AssertMultiRootMixed(CadcTestConfig cfg, CadcRunResult r)
        {
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            Assert.IsTrue(r.RegionValid, cfg.Name + " must be accepted, rejectCode=" + r.RejectCode);
            Assert.Greater(r.AcceptedVertexCount, 0, cfg.Name + " vertices");
            Assert.Greater(r.AcceptedTriangleCount, 0, cfg.Name + " triangles");
            Assert.Greater(r.EdgesWithTwoRoots, 0, cfg.Name + " must have local two-root edges");
            Assert.Greater(r.CanonEdgeRoots, 0u, cfg.Name + " canonical roots");
            Assert.Greater(MixedLevelPolygonCount(r), 0, cfg.Name + " mixed-level polygons");
            Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " winding");
            Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " non-manifold");
            Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, cfg.Name + " ownership");
        }

        [Test]
        public void M2_GenuineMultiRootMixedLod()
        {
            var cfg = CadcTestConfigs.M2();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "M2 deterministic across two runs");
            AssertMultiRootMixed(cfg, r);
        }

        [Test]
        public void M11_GenuineMultiRootMixedLod()
        {
            var cfg = CadcTestConfigs.M11();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "M11 deterministic across two runs");
            AssertMultiRootMixed(cfg, r);
        }

        private static void AssertAcceptedClean(CadcTestConfig cfg, CadcRunResult r)
        {
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            Assert.IsTrue(r.RegionValid, cfg.Name + " must be accepted, rejectCode=" + r.RejectCode);
            Assert.Greater(r.AcceptedVertexCount, 0, cfg.Name + " vertices");
            Assert.Greater(r.AcceptedTriangleCount, 0, cfg.Name + " triangles");
            Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " winding");
            Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " non-manifold");
            Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, cfg.Name + " ownership");
        }

        [Test]
        public void M7_TunnelMixedLodAccepted()
        {
            var cfg = CadcTestConfigs.M7();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "M7 deterministic across two runs");
            AssertAcceptedClean(cfg, r);
            Assert.AreEqual(0u, r.CanonFaceUnsupported, "M7 canonical face unsupported count");
            Assert.Greater(MixedLevelPolygonCount(r), 0, "M7 must have mixed-level polygons");
        }

        [Test]
        public void M5_OverhangInvestigation()
        {
            var cfg = CadcTestConfigs.M5();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " deterministic across two runs");
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            if (r.RegionValid) AssertAcceptedClean(cfg, r);
            else { Assert.AreNotEqual(0u, r.RejectCode); Assert.AreEqual(0, r.AcceptedVertexCount); }
        }

        [Test]
        public void M6_CaveRoofInvestigation()
        {
            var cfg = CadcTestConfigs.M6();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " deterministic across two runs");
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            if (r.RegionValid) AssertAcceptedClean(cfg, r);
            else { Assert.AreNotEqual(0u, r.RejectCode); Assert.AreEqual(0, r.AcceptedVertexCount); }
        }

        [Test]
        public void M12_ComplexInvestigation()
        {
            var cfg = CadcTestConfigs.M12();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " deterministic across two runs");
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            if (r.RegionValid) AssertAcceptedClean(cfg, r);
            else { Assert.AreNotEqual(0u, r.RejectCode); Assert.AreEqual(0, r.AcceptedVertexCount); }
        }

        [Test]
        public void M3_MultiComponentInvestigation()
        {
            var cfg = CadcTestConfigs.M3();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " deterministic across two runs");
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            if (r.RegionValid) AssertAcceptedClean(cfg, r);
            else { Assert.AreNotEqual(0u, r.RejectCode); Assert.AreEqual(0, r.AcceptedVertexCount); }
        }

        [Test]
        public void M4_ThinWallInvestigation()
        {
            var cfg = CadcTestConfigs.M4();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, cfg.Name + " deterministic across two runs");
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation must not fail");
            if (r.RegionValid) AssertAcceptedClean(cfg, r);
            else { Assert.AreNotEqual(0u, r.RejectCode); Assert.AreEqual(0, r.AcceptedVertexCount); }
        }

        [Test]
        public void S51_ReferencePathParity()
        {
            const string S51_HASH = "BF2ABF0EDC6144E3E19882B20F217915B2F5D1E850EDF80F4D8E6E71E6BA9B54";
            foreach (var cfg in new[] { CadcTestConfigs.S51REF_I1(), CadcTestConfigs.S51REF_I8() })
            {
                Assert.IsFalse(cfg.TrueMixedLod, "Stage 5.1 reference config must not use Stage 5.3 path");
                Assert.IsTrue(cfg.RefineMixedRootFaces, "Stage 5.1 reference config must use uniform surface refinement");
                var (r, h1, h2) = RunTwice(cfg);
                Assert.AreEqual(h1, h2, cfg.Name + " reference deterministic");
                Assert.IsTrue(r.RegionValid, cfg.Name + " reference must be accepted");
                Assert.AreEqual(6248, r.AcceptedVertexCount, cfg.Name + " reference vertex count");
                Assert.AreEqual(12492, r.AcceptedTriangleCount, cfg.Name + " reference triangle count");
                Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " reference winding conflicts");
                Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " reference non-manifold edges");
                Assert.AreEqual(S51_HASH, h1, cfg.Name + " must match the Stage 5.1 reference hash");
            }
        }

        [Test]
        public void S52_ReferencePathParity()
        {
            const string S52_HASH = "E58DC53B0BD2EB4B8BF55811CB2324BA4973D1BCE16ABE2DF01AE4C7DBF62899";
            foreach (var cfg in new[] { CadcTestConfigs.I1(), CadcTestConfigs.I8() })
            {
                var (r, h1, h2) = RunTwice(cfg);
                Assert.AreEqual(h1, h2, cfg.Name + " deterministic");
                Assert.IsTrue(r.RegionValid, cfg.Name + " must be accepted");
                Assert.AreEqual(5888, r.AcceptedVertexCount, cfg.Name + " reference vertices");
                Assert.AreEqual(11772, r.AcceptedTriangleCount, cfg.Name + " reference triangles");
                Assert.AreEqual(14510, r.CellCountFinal, cfg.Name + " reference cells");
                Assert.AreEqual(1896, MixedLevelPolygonCount(r), cfg.Name + " reference mixed polygons");
                Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " reference winding");
                Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " reference non-manifold");
                Assert.AreEqual(0u, r.GpuWindingBoundaryEdges, cfg.Name + " reference boundary");
                Assert.AreEqual(S52_HASH, h1, cfg.Name + " must match the Stage 5.2 reference hash");
            }
        }
    }
}
