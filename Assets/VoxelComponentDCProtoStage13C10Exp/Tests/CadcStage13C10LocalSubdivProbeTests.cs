using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    public sealed class CadcStage13C10LocalSubdivProbeTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        [Test]
        public void CadcStage13C10_LocalSubdivProbe()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var cfg = CadcStage13C10UnifiedConfig.Density("C10_IntersectingTunnels", 10,
                P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f),
                110, 0.5f, 0.08f, 0, 1, "ACCEPT");
            int[] parents = new[] { 199750, 201286, 298054, 299590 };
            CadcStage13C10SubdivProbeResult a, b;
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                a = runner.RunLocalSubdivProbe(cfg, parents);
                b = runner.RunLocalSubdivProbe(cfg, parents);
            }
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "c10_subdiv_probe_run1.json"), JsonUtility.ToJson(a, true));
            File.WriteAllText(Path.Combine(dir, "c10_subdiv_probe_run2.json"), JsonUtility.ToJson(b, true));
            string ja = JsonUtility.ToJson(a), jb = JsonUtility.ToJson(b);
            Debug.Log("[SUBDIV] cells=" + a.Cells.Count + " roots=" + a.Roots.Count + " repeatIdentical=" + (ja == jb) + " maxUav=" + a.MaxUavBound);
            int valid = 0, empty = 0, rejected = 0;
            foreach (var c in a.Cells)
            {
                if (c.Status == 0u) valid++;
                else if (c.Status == 0xFFFFFFFFu) empty++;
                else rejected++;
                if (c.Status != 0xFFFFFFFFu)
                    Debug.Log("[SUBDIV] parent=" + c.ParentKey + " child=" + c.ChildIndex + " roots=" + c.RootCount +
                        " status=" + c.Status + " x=" + c.X.ToString("F5") + " y=" + c.Y.ToString("F5") + " z=" + c.Z.ToString("F5") +
                        " res=" + c.Residual.ToString("F6") + " geo=" + c.GeomErr.ToString("F6") + " envExcess=" + c.EnvExcess.ToString("F6"));
            }
            Debug.Log("[SUBDIV] valid=" + valid + " empty=" + empty + " rejected=" + rejected);
            Assert.AreEqual(32, a.Cells.Count);
            Assert.IsTrue(ja == jb, "subdivision probe must be deterministic");
            Assert.AreEqual(0, rejected, "all non-empty child cells should pass QEF");
            Assert.Greater(valid, 0);
        }
    }
}
