using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10DensityTopologyEvidence
    {
        public string Stage = "Stage13C10_C3";
        public List<CadcStage13C10UnifiedResult> Results = new List<CadcStage13C10UnifiedResult>();
    }

    public sealed class CadcStage13C10DensityTopologyTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        private static List<CadcStage13C10UnifiedConfig> TopologyConfigs()
        {
            var l = new List<CadcStage13C10UnifiedConfig>();
            l.Add(CadcStage13C10UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.5f, 0.17f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 108, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C09_Cave", 9, P(0.5625f, 0.50f, 0.50f, 0.22f, 0.60f, 0.50f, 0.50f, 0.06f, 0.45f), 109, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C11_ThinWall", 11, P(0f, 0f, 1f, 0.50f, 0.070f), 111, 0.5f, 0.14f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C13_Overhang", 13, P(0.55f, 0.47f, 0.50f, 0.15f, 0.57f, 0.60f, 0.50f, 0.085f, 0.015f), 113, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C19_ShellMultiRoot", 19, P(0.71f, 0.50f, 0.50f, 0.13f, 0.022f), 119, 0.5f, 0.044f, 0, 1, "ACCEPT"));
            return l;
        }

        [Test]
        public void CadcStage13C10Density_Topology()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage13C10DensityTopologyEvidence();
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                foreach (var c in TopologyConfigs())
                {
                    var r = runner.Build(c);
                    ev.Results.Add(r);
                    Debug.Log("[C3] " + c.Name + " flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " contours=" + r.Contours.Count + " verts=" + r.AcceptedVertexCount + " tris=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash);
                }
            }
            File.WriteAllText(Path.Combine(dir, "c3_topology_evidence.json"), JsonUtility.ToJson(ev, true));
            var sphere = ev.Results.Find(x => x.Name == "C01_Sphere");
            Assert.AreEqual(0u, sphere.RegionFlags, "sphere must be accepted with no reject flags");
            Assert.Greater(sphere.AcceptedTriangleCount, 0u);
        }
    }
}
