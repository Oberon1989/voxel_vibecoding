using NUnit.Framework;

namespace VoxelComponentDCProtoStage10Exp.Tests
{
    public sealed class CadcStage10TopologyTests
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

        private static void AssertCleanOutcome(CadcTestConfig cfg)
        {
            var r = RunTwice(cfg).r;
            Assert.AreEqual(0u, r.CanonFail, cfg.Name + " canonical validation");
            if (r.RegionValid)
            {
                Assert.Greater(r.AcceptedVertexCount, 0);
                Assert.Greater(r.AcceptedTriangleCount, 0);
                Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " winding");
                Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " non-manifold");
                Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, cfg.Name + " ownership");
            }
            else
            {
                Assert.AreNotEqual(0u, r.RejectCode, cfg.Name + " explicit reject");
                Assert.AreEqual(0, r.AcceptedVertexCount, cfg.Name + " rejected V");
                Assert.AreEqual(0, r.AcceptedTriangleCount, cfg.Name + " rejected T");
            }
        }

        [Test]
        public void S7_ZeroExactRejected()
        {
            var cfg = CadcTestConfigs.S7_ZeroExact();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "exact-zero deterministic");
            Assert.IsFalse(r.RegionValid, "exact zero node shared face must reject explicitly");
            Assert.AreNotEqual(0u, r.RejectCode);
            Assert.AreEqual(0, r.AcceptedVertexCount);
            Assert.AreEqual(0, r.AcceptedTriangleCount);
        }

        [Test]
        public void S7_ZeroPositivePerturbAccepted()
        {
            var cfg = CadcTestConfigs.S7_ZeroPositivePerturb();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "positive 1e-6 perturbation deterministic");
            Assert.IsTrue(r.RegionValid, "small positive perturbation must classify by sign, rejectCode=" + r.RejectCode);
            AssertCleanOutcome(cfg);
        }

        [Test]
        public void S7_ZeroNegativePerturbAccepted()
        {
            var cfg = CadcTestConfigs.S7_ZeroNegativePerturb();
            var (r, h1, h2) = RunTwice(cfg);
            Assert.AreEqual(h1, h2, "negative 1e-6 perturbation deterministic");
            Assert.IsTrue(r.RegionValid, "small negative perturbation must classify by sign, rejectCode=" + r.RejectCode);
            AssertCleanOutcome(cfg);
        }

        [Test]
        public void S7_CombinedFeatureFields()
        {
            foreach (var cfg in new[]
            {
                CadcTestConfigs.S7_ThinWallWithNoise(),
                CadcTestConfigs.S7_IntersectingTunnels(),
                CadcTestConfigs.S7_MultiComponentMixed(),
                CadcTestConfigs.S7_TunnelMixedClone()
            })
            {
                var (r, h1, h2) = RunTwice(cfg);
                Assert.AreEqual(h1, h2, cfg.Name + " deterministic");
                AssertCleanOutcome(cfg);
            }
        }
    }
}
