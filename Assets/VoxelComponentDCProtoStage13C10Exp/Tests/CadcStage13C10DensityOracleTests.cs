using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10DensityOracleEvidence
    {
        public string Stage = "Stage13C10_C1";
        public bool RepeatIdentical;
        public List<CadcStage13C10DensitySampleResult> Results = new List<CadcStage13C10DensitySampleResult>();
    }

    public sealed class CadcStage13C10DensityOracleTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        private static List<CadcStage13C10UnifiedConfig> OracleConfigs()
        {
            var l = new List<CadcStage13C10UnifiedConfig>();
            l.Add(CadcStage13C10UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.5f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C02_SphereLowNoise", 2, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.30f, 0f, 1f), 102, 0.31f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C05_MultiFreqNoise", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.03f, 0.35f, 0f, 2f), 105, 0.72f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.045f, 0.45f), 108, 0.5f, 0.08f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C09_Cave", 9, P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.50f, 0.040f, 0.5f), 109, 0.5f, 0.08f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C11_ThinWall", 11, P(0f, 0f, 1f, 0.50f, 0.070f), 111, 0.5f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C13_Overhang", 13, P(0.55f, 0.47f, 0.50f, 0.15f, 0.57f, 0.60f, 0.50f, 0.085f, 0.015f), 113, 0.5f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C14_MultipleComponents", 14, P(0.32f, 0.50f, 0.50f, 0.11f, 0.68f, 0.50f, 0.50f, 0.11f, 0f, 0f, 0f, 0f), 114, 0.5f, 0.10f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C19_ShellMultiRoot", 19, P(0.60f, 0.50f, 0.50f, 0.16f, 0.045f), 119, 0.5f, 0.08f, 0, 1, "ORACLE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C15_NearZeroPos", 15, P(0f, 1f, 0f, 0.5001f), 115, 0.5f, 0.10f, 0, 1, "ORACLE"));
            return l;
        }

        [Test]
        public void CadcStage13C10Density_OracleSamples()
        {
            const int nx = 16, ny = 16, nz = 16;
            var pts = new float[nx * ny * nz * 3];
            int idx = 0;
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        pts[idx++] = (x + 0.37f) / 16f;
                        pts[idx++] = (y + 0.61f) / 16f;
                        pts[idx++] = (z + 0.23f) / 16f;
                    }
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage13C10DensityOracleEvidence();
            bool repeatOk = true;
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                foreach (var c in OracleConfigs())
                {
                    var a = runner.SampleDensity(c, pts);
                    var b = runner.SampleDensity(c, pts);
                    for (int i = 0; i < a.Values.Count; i++)
                    {
                        if (a.Values[i] != b.Values[i] || a.GradX[i] != b.GradX[i] || a.GradY[i] != b.GradY[i] || a.GradZ[i] != b.GradZ[i]) repeatOk = false;
                        Assert.IsFalse(float.IsNaN(a.Values[i]) || float.IsInfinity(a.Values[i]), c.Name + " density finite");
                        Assert.IsFalse(float.IsNaN(a.GradLen[i]) || float.IsInfinity(a.GradLen[i]), c.Name + " gradient finite");
                    }
                    ev.Results.Add(a);
                }
            }
            ev.RepeatIdentical = repeatOk;
            File.WriteAllText(Path.Combine(dir, "c1_density_oracle.json"), JsonUtility.ToJson(ev, true));
            Assert.IsTrue(repeatOk, "density oracle deterministic within process");
        }
    }
}
