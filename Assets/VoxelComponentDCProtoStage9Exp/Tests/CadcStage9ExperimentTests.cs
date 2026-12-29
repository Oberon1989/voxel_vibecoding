using NUnit.Framework;

namespace VoxelComponentDCProtoStage9Exp.Tests
{
    public sealed class CadcStage9ExperimentTests
    {
        [Test]
        public void MultiRootEdgeExperiment_Valid()
        {
            var r = CadcStage9Experiments.RunMultiRootEdge();
            Assert.IsTrue(r.Passed, string.Join("; ", r.Errors.ToArray()));
            Assert.AreEqual(4, r.RootCount);
            Assert.IsTrue(r.CapacityOverflow);
        }

        [Test]
        public void MultiContourFaceExperiment_Valid()
        {
            var r = CadcStage9Experiments.RunMultiContourFace();
            Assert.IsTrue(r.Passed, string.Join("; ", r.Errors.ToArray()));
            Assert.AreEqual(2, r.ContourCount);
        }

        [Test]
        public void MultiSheetCellExperiment_Valid()
        {
            var r = CadcStage9Experiments.RunMultiSheetCell();
            Assert.IsTrue(r.Passed, string.Join("; ", r.Errors.ToArray()));
            Assert.AreEqual(3, r.SheetCount);
            Assert.AreEqual(3, r.ComponentCount);
            Assert.IsTrue(r.CapacityOverflow);
        }

        [Test]
        public void CanonicalPolygonCycleExperiment_Valid()
        {
            var r = CadcStage9Experiments.RunCanonicalPolygonCycle();
            Assert.IsTrue(r.Passed, string.Join("; ", r.Errors.ToArray()));
            Assert.AreEqual(10, r.TriangleCount);
        }

        [Test]
        public void MixedLodMultiContourExperiment_Valid()
        {
            var r = CadcStage9Experiments.RunMixedLodMultiContour();
            Assert.IsTrue(r.Passed, string.Join("; ", r.Errors.ToArray()));
            Assert.AreEqual(2, r.ContourCount);
            Assert.AreEqual(2, r.SheetCount);
        }

        [Test]
        public void AllExperiments_Deterministic()
        {
            var a = CadcStage9Experiments.RunAll();
            var b = CadcStage9Experiments.RunAll();
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Name, b[i].Name);
                Assert.AreEqual(a[i].Passed, b[i].Passed);
                Assert.AreEqual(a[i].RootCount, b[i].RootCount);
                Assert.AreEqual(a[i].ContourCount, b[i].ContourCount);
                Assert.AreEqual(a[i].SheetCount, b[i].SheetCount);
                Assert.AreEqual(a[i].TriangleCount, b[i].TriangleCount);
            }
        }
    }
}
