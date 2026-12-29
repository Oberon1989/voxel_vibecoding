using System;
using System.Linq;
using NUnit.Framework;

namespace VoxelComponentDCProtoStage5_3Exp.Tests
{
    public sealed class CadcProtoTests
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

        private static void AssertDeterministic(string h1, string h2)
        {
            Assert.AreEqual(h1, h2, "Repeated GPU builds must be bitwise/hash identical");
        }

        private static void AssertRejectedExplicitly(CadcRunResult r)
        {
            Assert.IsFalse(r.RegionValid, "Region must be rejected");
            Assert.AreEqual(0, r.AcceptedVertexCount, "Rejected region must export no vertices");
            Assert.AreEqual(0, r.AcceptedTriangleCount, "Rejected region must export no triangles");
            Assert.AreNotEqual(0u, r.RejectCode, "Rejected region must have an explicit reject code");
        }

        private static void AssertAccepted(CadcRunResult r)
        {
            Assert.IsTrue(r.RegionValid, "Supported test must be accepted");
            Assert.Greater(r.AcceptedVertexCount, 0, "Accepted mesh must contain vertices");
            Assert.Greater(r.AcceptedTriangleCount, 0, "Accepted mesh must contain triangles");
        }

        [Test]
        public void T1_ThinWallTwoSheets()
        {
            var cfg = CadcTestConfigs.T1();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
            Assert.Greater(r.WaveTrace[0].EdgeTwo, 0, "Coarse cell must detect two ordered roots on x-parallel edges");
        }

        [Test]
        public void T2_RimOneLoopMultiSheet()
        {
            var cfg = CadcTestConfigs.T2();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            if (r.RegionValid) AssertAccepted(r);
            else AssertRejectedExplicitly(r);
        }

        [Test]
        public void T3_MultipleComponentsInCell()
        {
            var cfg = CadcTestConfigs.T3Adaptive();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
            Assert.AreEqual(14372, r.CellCountFinal, "Final leaf count includes deterministic topology-required refinements");
            Assert.AreEqual(0, r.CellsBlocked, "No mixed-level interface may remain blocked");
        }

        [Test]
        public void T3_UniformBaseline_L5()
        {
            var cfg = CadcTestConfigs.T3();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T4a_MultipleRootsOnEdge()
        {
            var cfg = CadcTestConfigs.T4a();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
            Assert.Greater(r.WaveTrace[0].EdgeTwo, 0, "Coarse edges must detect two ordered roots");
        }

        [Test]
        public void T4b_MultiRootCapacity()
        {
            var cfg = CadcTestConfigs.T4b();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeCap > 0), "Capacity exceedance must be detected and counted");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T5_SaddleStable()
        {
            var cfg = CadcTestConfigs.T5Stable();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
        }

        [Test]
        public void T5_SaddleAmbiguous()
        {
            var cfg = CadcTestConfigs.T5Ambiguous();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.FaceSaddle > 0), "Ambiguous saddle must be detected");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T6a_GrazingTangent()
        {
            var cfg = CadcTestConfigs.T6a();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeTangent > 0 || w.EdgeNode > 0), "Tangent/node-zero contact must be detected");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T6b_GrazingNearTangent()
        {
            var cfg = CadcTestConfigs.T6b();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeTangent > 0 || w.EdgeNode > 0), "Near-grazing contact must be detected");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T7_LodTransitionThinFeature()
        {
            var cfg = CadcTestConfigs.T7();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.Greater(r.WaveCount, 1, "Initial 2:1 transition must request refinement");
            AssertAccepted(r);
        }

        [Test]
        public void T8_CaveRoofOverhang()
        {
            var cfg = CadcTestConfigs.T8();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
        }

        [Test]
        public void T9_RefinementRequiredSphere()
        {
            var cfg = CadcTestConfigs.T9();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.Greater(r.WaveCount, 1, "Probe evidence must trigger refinement");
            Assert.IsTrue(r.WaveTrace[0].Interior > 0, "Hidden solid must be detected by probes");
            if (r.RegionValid) AssertAccepted(r);
            else AssertRejectedExplicitly(r);
        }

        [Test]
        public void T10a_CriticalTangentZeroSet()
        {
            var cfg = CadcTestConfigs.T10a();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeTangent > 0 || w.EdgeNode > 0 || w.SheetGradient > 0),
                "Critical/tangent zero set must be detected");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T10b_UndersampledCapacity()
        {
            var cfg = CadcTestConfigs.T10b();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeCap > 0), "Edge root capacity must be exceeded");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T10c_SheetCapacityOverflow()
        {
            var cfg = CadcTestConfigs.T10cSheetOverflow();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.SheetCap > 0), "Sheet capacity overflow must be detected");
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T3_LocalRefine_L5()
        {
            var cfg = CadcTestConfigs.T3Local(5);
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertRejectedExplicitly(r);
        }

        [Test]
        public void T3_LocalRefine_L6()
        {
            var cfg = CadcTestConfigs.T3Local(6);
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAccepted(r);
            Assert.AreEqual(14372, r.CellCountFinal, "Final leaf count includes deterministic topology-required refinements");
            Assert.AreEqual(0, r.CellsBlocked, "No mixed-level interface may remain blocked");
        }


        private static void AssertAdaptiveAccepted(CadcRunResult r)
        {
            AssertAccepted(r);
            Assert.AreEqual(0, r.CellsBlocked, "No mixed-level interface may remain blocked");
            Assert.Greater(r.WaveTrace[r.WaveTrace.Count - 1].MixedGrid, 0, "Final grid must still contain mixed levels (not uniform conversion)");
            Assert.Less(r.CellCountFinal, 32768, "Domain must not be globally converted to uniform L6");
        }

        [Test]
        public void A_OneRefinedNextCoarse()
        {
            var cfg = CadcTestConfigs.A_OneRefinedNextCoarse();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void B_MultipleFineNextCoarse()
        {
            var cfg = CadcTestConfigs.B_MultipleFineNextCoarse();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void C_CurvedSurfaceBoundary()
        {
            var cfg = CadcTestConfigs.C_CurvedSurfaceBoundary();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void D_TwoDistinctSheetsBoundary()
        {
            var cfg = CadcTestConfigs.D_TwoDistinctSheetsBoundary();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void E_CaveRoofThinWallBoundary()
        {
            var cfg = CadcTestConfigs.E_CaveRoofThinWallBoundary();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void F_MultipleEdgeRootsNearInterface()
        {
            var cfg = CadcTestConfigs.F_MultipleEdgeRootsNearInterface();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeTwo > 0 || w.Interior > 0),
                "Multiple close roots/interior ambiguity must be detected");
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void G_DomainBoundaryInterface()
        {
            var cfg = CadcTestConfigs.G_DomainBoundaryInterface();
            var (r, h1, h2) = RunTwice(cfg);
            AssertDeterministic(h1, h2);
            AssertAdaptiveAccepted(r);
        }

        [Test]
        public void H_TraversalOrderVariants()
        {
            var ca = CadcTestConfigs.H_TraversalOrderA();
            var cb = CadcTestConfigs.H_TraversalOrderB();
            var (ra, h1a, h2a) = RunTwice(ca);
            var (rb, h1b, h2b) = RunTwice(cb);
            AssertDeterministic(h1a, h2a);
            AssertDeterministic(h1b, h2b);
            AssertAdaptiveAccepted(ra);
            AssertAdaptiveAccepted(rb);
            Assert.AreEqual(ra.CellCountFinal, rb.CellCountFinal, "Traversal order must not change leaf count");
            Assert.AreEqual(ra.AcceptedVertexCount, rb.AcceptedVertexCount, "Traversal order must not change vertex count");
            Assert.AreEqual(ra.AcceptedTriangleCount, rb.AcceptedTriangleCount, "Traversal order must not change triangle count");
        }

        private static void AssertCanonicalOutcome(CadcRunResult r)
        {
            Assert.AreEqual(0u, r.CanonFail, "Canonical shared-face validation must report zero failures");
            if (r.RegionValid) AssertAccepted(r);
            else AssertRejectedExplicitly(r);
        }

        [Test] public void SF1_EdgeRootBoundaryBelow() { var cfg = CadcTestConfigs.SF1_EdgeRootBoundaryBelow(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); Assert.GreaterOrEqual(r.CanonRootedFaces, 1000u); }
        [Test] public void SF1_EdgeRootBoundaryAbove() { var cfg = CadcTestConfigs.SF1_EdgeRootBoundaryAbove(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); Assert.GreaterOrEqual(r.CanonRootedFaces, 1000u); }
        [Test] public void SF1_EdgeRootBoundaryExact() { var cfg = CadcTestConfigs.SF1_EdgeRootBoundaryExact(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertRejectedExplicitly(r); Assert.IsTrue(r.WaveTrace.Any(w => w.EdgeNode > 0), "Exact fine-node boundary root must be detected diagnostically"); }
        [Test] public void SF2_OneCoarseFaceMultipleFine() { var cfg = CadcTestConfigs.SF2_OneCoarseFaceMultipleFine(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); }
        [Test] public void SF3_MultipleRootsSharedFace() { var cfg = CadcTestConfigs.SF3_MultipleRootsSharedFace(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); }
        [Test] public void SF4_TwoSheetsSharedFace() { var cfg = CadcTestConfigs.SF4_TwoSheetsSharedFace(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); }
        [Test] public void SF5_ThinWallSharedFace() { var cfg = CadcTestConfigs.SF5_ThinWallSharedFace(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); }
        [Test] public void SF6_NearBoundaryTraversalOrders() { var ca=CadcTestConfigs.SF6_TraversalA(); var cb=CadcTestConfigs.SF6_TraversalB(); var (ra,h1a,h2a)=RunTwice(ca); var (rb,h1b,h2b)=RunTwice(cb); AssertDeterministic(h1a,h2a); AssertDeterministic(h1b,h2b); AssertAdaptiveAccepted(ra); AssertAdaptiveAccepted(rb); Assert.AreEqual(ra.AcceptedVertexCount, rb.AcceptedVertexCount); Assert.AreEqual(ra.AcceptedTriangleCount, rb.AcceptedTriangleCount); }
        [Test] public void SF7_DomainBoundarySharedFace() { var cfg = CadcTestConfigs.SF7_DomainBoundarySharedFace(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); }
        [Test] public void SF8_MultipleRefinementWaves() { var cfg = CadcTestConfigs.SF8_MultipleRefinementWaves(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertAdaptiveAccepted(r); Assert.Greater(r.WaveCount, 1); }

        [Test] public void N1_LowFrequencyHighAmplitudeNoise() { var cfg=CadcTestConfigs.N1(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N2_FiveOctaveFBM() { var cfg=CadcTestConfigs.N2(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N3_HighFrequencyNearLimit() { var cfg=CadcTestConfigs.N3(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N4_MultipleZeroCrossingsOnEdge() { var cfg=CadcTestConfigs.N4(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N5_MultipleSheetsInCellNoise() { var cfg=CadcTestConfigs.N5(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N6_NoisePlusThinWall() { var cfg=CadcTestConfigs.N6(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N7_LargeCaveCurvedRoof() { var cfg=CadcTestConfigs.N7(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N8_InterconnectedCaveTunnelNetwork() { var cfg=CadcTestConfigs.N8(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N9_OverhangUndersideSurface() { var cfg=CadcTestConfigs.N9(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N10_ThinShellControlledThickness() { var cfg=CadcTestConfigs.N10(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N11_TwoCloselySpacedSurfaces() { var cfg=CadcTestConfigs.N11(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N12_MultipleDisconnectedComponents() { var cfg=CadcTestConfigs.N12(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N13_CaveRoofOverhangIntersection() { var cfg=CadcTestConfigs.N13(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N14_TunnelCrossingRegionBoundary() { var cfg=CadcTestConfigs.N14(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N15_FBMCrossingL5L6() { var cfg=CadcTestConfigs.N15(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N16_ThinWallCrossingL5L6() { var cfg=CadcTestConfigs.N16(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N17_CaveRoofOverhangCrossingL5L6() { var cfg=CadcTestConfigs.N17(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N18_MultipleRootsNearInterface() { var cfg=CadcTestConfigs.N18(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N19_TwoSheetsCrossingInterface() { var cfg=CadcTestConfigs.N19(); var (r,h1,h2)=RunTwice(cfg); AssertDeterministic(h1,h2); AssertCanonicalOutcome(r); }
        [Test] public void N20_TraversalOrderVariants() { var ca=CadcTestConfigs.N20A(); var cb=CadcTestConfigs.N20B(); var (ra,h1a,h2a)=RunTwice(ca); var (rb,h1b,h2b)=RunTwice(cb); AssertDeterministic(h1a,h2a); AssertDeterministic(h1b,h2b); AssertCanonicalOutcome(ra); AssertCanonicalOutcome(rb); Assert.AreEqual(ra.RegionValid, rb.RegionValid); Assert.AreEqual(ra.CellCountFinal, rb.CellCountFinal); Assert.AreEqual(ra.AcceptedVertexCount, rb.AcceptedVertexCount); Assert.AreEqual(ra.AcceptedTriangleCount, rb.AcceptedTriangleCount); }
    }
}
