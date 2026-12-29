using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10DensityRootEvidence
    {
        public string Stage = "Stage13C10_C2";
        public List<CadcStage13C10UnifiedResult> Results = new List<CadcStage13C10UnifiedResult>();
    }

    public sealed class CadcStage13C10DensityRootTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        private static List<CadcStage13C10UnifiedConfig> RootConfigs()
        {
            var l = new List<CadcStage13C10UnifiedConfig>();
            l.Add(CadcStage13C10UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.5f, 0.10f, 0, 0, "ROOT_PROBE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 108, 0.5f, 0.08f, 0, 0, "ROOT_PROBE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C09_Cave", 9, P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.50f, 0.025f, 0.5f), 109, 0.5f, 0.08f, 0, 0, "ROOT_PROBE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C19_ShellMultiRoot", 19, P(0.71f, 0.50f, 0.50f, 0.13f, 0.022f), 119, 0.5f, 0.044f, 0, 0, "ROOT_PROBE"));
            return l;
        }

        [Test]
        public void CadcStage13C10Density_RootExtraction()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage13C10DensityRootEvidence();
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                foreach (var c in RootConfigs())
                {
                    var r = runner.Build(c);
                    ev.Results.Add(r);
                    Assert.Greater(r.Roots.Count, 0, c.Name + " must extract density roots");
                    Assert.AreEqual(0u, r.RegionFlags & 8192u, c.Name + " must be within sampling policy");
                    int multiEdges = (int)r.Counters[3];
                    if (c.Name == "C19_ShellMultiRoot") Assert.Greater(multiEdges, 0, "shell must produce multiple roots on at least one edge");
                    foreach (var rt in r.Roots)
                    {
                        Assert.IsFalse(float.IsNaN(rt.T) || float.IsInfinity(rt.T));
                        float nl = Mathf.Sqrt(rt.Nx * rt.Nx + rt.Ny * rt.Ny + rt.Nz * rt.Nz);
                        Assert.AreEqual(1f, nl, 2e-3f, c.Name + " Hermite normal unit length");
                        Assert.Greater(rt.GradLen, 1e-4f, c.Name + " gradient length");
                    }
                }
            }
            File.WriteAllText(Path.Combine(dir, "c2_root_evidence.json"), JsonUtility.ToJson(ev, true));
        }
    }
}
