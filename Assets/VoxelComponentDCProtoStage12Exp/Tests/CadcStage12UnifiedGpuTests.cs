using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage12Exp
{
    public sealed class CadcStage12UnifiedGpuTests
    {
        private static string EvidenceDir()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage12", "phaseB_evidence", "unified_evidence");
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Test]
        public void CadcStage12Unified_BuildAllConfigs()
        {
            string dir = EvidenceDir();
            var results = new List<CadcStage12UnifiedResult>();
            using (var runner = new CadcStage12UnifiedRunner())
            {
                foreach (var c in CadcStage12UnifiedConfig.All())
                {
                    var r = runner.Build(c);
                    results.Add(r);
                    File.WriteAllText(Path.Combine(dir, c.Name + ".json"), JsonUtility.ToJson(r, true));
                }
            }
            var sb = new StringBuilder();
            sb.AppendLine("Stage12 Phase B unified GPU run summary");
            foreach (var r in results)
                sb.AppendLine(r.Name + " expected=" + r.Expected + " flags=" + r.RegionFlags + " roots=" + r.Roots.Count +
                              " contours=" + r.Contours.Count + " sheets=" + r.SheetVerts.Count + " polys=" + r.Polys.Count +
                              " V=" + r.AcceptedVertexCount + " T=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash +
                              " maxUav=" + r.MaxUavBound + " dispatches=" + r.DispatchCount);
            File.WriteAllText(Path.Combine(dir, "run_summary.txt"), sb.ToString());

            var map = new Dictionary<string, CadcStage12UnifiedResult>();
            foreach (var r in results) map[r.Name] = r;
            foreach (var r in results)
            {
                if (r.Expected.StartsWith("REJECT"))
                {
                    Assert.AreEqual(0u, r.AcceptedTriangleCount, r.Name + " rejected case must export zero triangles");
                    Assert.AreEqual(0u, r.AcceptedVertexCount, r.Name + " rejected case must export zero vertices");
                }
                else if (r.Expected.StartsWith("ACCEPT"))
                {
                    Assert.Greater(r.AcceptedTriangleCount, 0u, r.Name + " accepted must export triangles");
                    Assert.AreEqual(0u, r.RegionFlags & 0x7FFu, r.Name + " accepted flags must have no rejection bits, got " + r.RegionFlags);
                }
            }
            Assert.AreEqual(16u, map["U5_FiveSheetCapacityOverflow"].RegionFlags & 16u, "U5 cell capacity overflow flag");
            Assert.AreEqual(2u, map["UZero_ExactZeroNode"].RegionFlags & 2u, "UZero node flag");
            Assert.AreEqual(map["U4_FourRoots_FourContours_FourSheets_MixedLOD"].GeometryHash,
                map["U4_ReversedTraversal"].GeometryHash, "reversed traversal geometry hash");
        }
    }
}
