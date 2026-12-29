using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10ReproEvidence
    {
        public string Stage = "Stage13_C10_Reproduction";
        public List<CadcStage13C10UnifiedResult> Results = new List<CadcStage13C10UnifiedResult>();
    }

    public sealed class CadcStage13C10C10ReproductionTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        public static CadcStage13C10UnifiedConfig OriginalC10(int reverse)
        {
            // Exact Stage 12 Phase C C10 configuration from Stage12_PhaseC_FieldMatrix.json.
            return CadcStage13C10UnifiedConfig.Density("C10_IntersectingTunnels", 10,
                P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f),
                110, 0.5f, 0.08f, reverse, 1, "ACCEPT");
        }

        [Test]
        public void CadcStage13C10_C10Reproduction()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage13C10ReproEvidence();
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                var r = runner.Build(OriginalC10(0));
                ev.Results.Add(r);
                Debug.Log("[REPRO] flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " contours=" + r.Contours.Count +
                    " polys=" + r.Polys.Count + " accV=" + r.AcceptedVertexCount + " accT=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash);
            }
            File.WriteAllText(Path.Combine(dir, "c10_reproduction_raw.json"), JsonUtility.ToJson(ev, true));
            var x = ev.Results[0];
            Assert.AreEqual(2592u, x.RegionFlags, "original C10 rejection flags must match");
            Assert.AreEqual(0u, x.AcceptedVertexCount, "original C10 has zero accepted vertices");
            Assert.AreEqual(0u, x.AcceptedTriangleCount, "original C10 has zero accepted triangles");
        }
    }
}
