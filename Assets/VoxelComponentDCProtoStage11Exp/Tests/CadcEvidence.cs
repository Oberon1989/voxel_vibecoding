using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp.Tests
{
    public static class CadcEvidence
    {
        public static string EvidenceDir
        {
            get
            {
                string root = Path.GetDirectoryName(Application.dataPath);
                string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage11", "exp_evidence");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string HashResult(CadcRunResult r)
        {
            using (var sha = SHA256.Create())
            {
                var ms = new MemoryStream();
                void U(uint v) { ms.Write(BitConverter.GetBytes(v), 0, 4); }
                U((uint)r.CellCountFinal);
                U(r.RegionValid ? 1u : 0u);
                U(r.BudgetRejected ? 1u : 0u);
                U(r.RejectCode);
                U((uint)r.AcceptedVertexCount);
                U((uint)r.AcceptedTriangleCount);
                if (r.AcceptedPositions != null)
                {
                    var bytes = new byte[r.AcceptedPositions.Length * 4];
                    Buffer.BlockCopy(r.AcceptedPositions, 0, bytes, 0, bytes.Length);
                    ms.Write(bytes, 0, bytes.Length);
                }
                if (r.AcceptedIndices != null)
                {
                    var bytes = new byte[r.AcceptedIndices.Length * 4];
                    Buffer.BlockCopy(r.AcceptedIndices, 0, bytes, 0, bytes.Length);
                    ms.Write(bytes, 0, bytes.Length);
                }
                if (r.AcceptedProv != null)
                {
                    var bytes = new byte[r.AcceptedProv.Length * 4];
                    Buffer.BlockCopy(r.AcceptedProv, 0, bytes, 0, bytes.Length);
                    ms.Write(bytes, 0, bytes.Length);
                }
                if (r.AcceptedRootKeys != null)
                {
                    var rkBytes = new byte[r.AcceptedRootKeys.Length * 4];
                    Buffer.BlockCopy(r.AcceptedRootKeys, 0, rkBytes, 0, rkBytes.Length);
                    ms.Write(rkBytes, 0, rkBytes.Length);
                }
                var keys = new List<uint>(r.CellStatusHistogram.Keys);
                keys.Sort();
                foreach (var k in keys) { U(k); U((uint)r.CellStatusHistogram[k]); }
                U((uint)r.MaxSheetsPerCell);
                U((uint)r.EdgesWithTwoRoots);
                U((uint)r.EdgesWithAnyRoot);
                foreach (var w in r.WaveTrace)
                {
                    U((uint)w.CellCount); U(w.EdgeTwo); U(w.EdgeCap); U(w.FaceSaddle); U(w.FacePattern);
                    U(w.SheetCap); U(w.SheetSplit); U(w.Interior); U(w.QefRes); U(w.QefIll); U(w.QefEnv);
                    U(w.TriTotal); U(w.P8Fail); U(w.PolyFail); U(w.OrientFail);
                    U((uint)w.RefinedCells); U((uint)w.MixedGrid); U(w.TopoRefine);
                }
                ms.Flush();
                byte[] hash = sha.ComputeHash(ms.ToArray());
                var hex = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) hex.Append(b.ToString("X2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        private static string Esc(string s) => s == null ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        public static void Write(CadcTestConfig cfg, CadcRunResult r, string hash1, string hash2)
        {
            string dir = EvidenceDir;
            string safe = cfg.Name;
            string jsonPath = Path.Combine(dir, safe + ".json");
            string objPath = Path.Combine(dir, safe + ".obj");
            string provPath = Path.Combine(dir, safe + "_prov.bin");
            string rootsPath = Path.Combine(dir, safe + "_roots.bin");
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.AppendFormat(inv, "  \"name\": \"{0}\",\n", Esc(cfg.Name));
            sb.AppendFormat(inv, "  \"fieldMode\": {0},\n", cfg.FieldMode);
            sb.AppendFormat(inv, "  \"fieldParam\": {0:R},\n", cfg.FieldParam);
            sb.AppendFormat(inv, "  \"domainMin\": [{0:R}, {1:R}, {2:R}],\n", cfg.DomainMinX, cfg.DomainMinY, cfg.DomainMinZ);
            sb.AppendFormat(inv, "  \"fineDim\": {0},\n", cfg.FineDim);
            sb.AppendFormat(inv, "  \"initLevel\": {0},\n", cfg.InitLevel);
            sb.AppendFormat(inv, "  \"maxLevel\": {0},\n", cfg.MaxLevel);
            sb.AppendFormat(inv, "  \"depthCapLevel\": {0},\n", cfg.DepthCapLevel);
            sb.AppendFormat(inv, "  \"initialMixedT7\": {0},\n", cfg.InitialMixedT7 ? "true" : "false");
            sb.AppendFormat(inv, "  \"hMin\": {0:R},\n", CadcTestConfigs.HMin);
            sb.AppendFormat(inv, "  \"eMax\": {0:R},\n", cfg.EMax);
            sb.AppendFormat(inv, "  \"eRootWorld\": {0:R},\n", cfg.ErootWorld);
            sb.AppendFormat(inv, "  \"thetaChart\": {0:R},\n", cfg.ThetaChart);
            sb.AppendFormat(inv, "  \"thetaNum\": {0:R},\n", cfg.ThetaNum);
            sb.AppendFormat(inv, "  \"gMin\": {0:R},\n", cfg.Gmin);
            sb.AppendFormat(inv, "  \"gEdgeMin\": {0:R},\n", cfg.GedgeMin);
            sb.AppendFormat(inv, "  \"kappaMax\": {0:R},\n", cfg.KappaMax);
            sb.AppendFormat(inv, "  \"lf\": {0:R},\n", cfg.Lf);
            sb.AppendFormat(inv, "  \"epsF\": {0:R},\n", cfg.EpsF);
            sb.AppendFormat(inv, "  \"epsG\": {0:R},\n", cfg.EpsG);
            sb.AppendFormat(inv, "  \"epsZero\": {0:R},\n", cfg.EpsZero);
            sb.AppendFormat(inv, "  \"saddleMargin\": {0:R},\n", cfg.SaddleMargin);
            sb.AppendFormat(inv, "  \"thetaMinSin2\": {0:R},\n", cfg.ThetaMinSin2);
            sb.AppendFormat(inv, "  \"sheetCap\": {0},\n", cfg.SheetCap);
            sb.AppendFormat(inv, "  \"expectedOutcome\": \"{0}\",\n", Esc(cfg.ExpectedOutcome));
            sb.AppendFormat(inv, "  \"regionValid\": {0},\n", r.RegionValid ? "true" : "false");
            sb.AppendFormat(inv, "  \"budgetRejected\": {0},\n", r.BudgetRejected ? "true" : "false");
            sb.AppendFormat(inv, "  \"rejectCode\": {0},\n", r.RejectCode);
            sb.AppendFormat(inv, "  \"cellCountFinal\": {0},\n", r.CellCountFinal);
            sb.AppendFormat(inv, "  \"waveCount\": {0},\n", r.WaveCount);
            sb.AppendFormat(inv, "  \"acceptedVertices\": {0},\n", r.AcceptedVertexCount);
            sb.AppendFormat(inv, "  \"acceptedTriangles\": {0},\n", r.AcceptedTriangleCount);
            sb.AppendFormat(inv, "  \"acceptedRootKeys\": {0},\n", r.AcceptedRootKeys != null ? r.AcceptedRootKeys.Length : 0);
            sb.AppendFormat(inv, "  \"localAdaptive\": {0},\n", cfg.LocalAdaptive ? "true" : "false");
            sb.AppendFormat(inv, "  \"s5Preset\": {0},\n", cfg.S5Preset);
            sb.AppendFormat(inv, "  \"seed\": {0},\n", cfg.Seed);
            sb.AppendFormat(inv, "  \"region3x3\": {0},\n", cfg.Region3x3 ? "true" : "false");
            sb.AppendFormat(inv, "  \"refineMixedRootFaces\": {0},\n", cfg.RefineMixedRootFaces ? "true" : "false");
            sb.AppendFormat(inv, "  \"trueMixedLod\": {0},\n", cfg.TrueMixedLod ? "true" : "false");
            sb.AppendFormat(inv, "  \"enableWindingValidation\": {0},\n", cfg.EnableWindingValidation ? "true" : "false");
            sb.AppendFormat(inv, "  \"gpuMixedRefineRequests\": {0},\n", r.TotalMixedRefineRequests);
            sb.AppendFormat(inv, "  \"gpuEdgeRecords\": {0},\n", r.FinalCounters != null && r.FinalCounters.Length > 64 ? r.FinalCounters[64] : 0u);
            sb.AppendFormat(inv, "  \"injectedWindingConflict\": {0},\n", cfg.InjectWindingConflict ? "true" : "false");
            sb.AppendFormat(inv, "  \"gpuWindingConflicts\": {0},\n", r.GpuWindingConflicts);
            sb.AppendFormat(inv, "  \"gpuNonManifoldEdges\": {0},\n", r.GpuNonManifoldEdges);
            sb.AppendFormat(inv, "  \"gpuEdgeOwnershipErrors\": {0},\n", r.GpuEdgeOwnershipErrors);
            sb.AppendFormat(inv, "  \"gpuWindingChecked\": {0},\n", r.GpuWindingChecked);
            sb.AppendFormat(inv, "  \"gpuWindingBoundaryEdges\": {0},\n", r.GpuWindingBoundaryEdges);
            sb.AppendFormat(inv, "  \"fieldProbeA\": {0:R},\n", r.FieldProbeA);
            sb.AppendFormat(inv, "  \"fieldProbeB\": {0:R},\n", r.FieldProbeB);
            sb.AppendFormat(inv, "  \"drawArgsIndexCount\": {0},\n", r.DrawArgsIndexCount);
            sb.AppendFormat(inv, "  \"drawArgsInstanceCount\": {0},\n", r.DrawArgsInstanceCount);
            sb.AppendFormat(inv, "  \"rejectedCells\": {0},\n", r.RejectedCells);
            sb.AppendFormat(inv, "  \"bufferMemoryBytes\": {0},\n", r.BufferMemoryBytes);
            sb.AppendFormat(inv, "  \"peakMemoryBytes\": {0},\n", r.PeakMemoryBytes);
            sb.AppendFormat(inv, "  \"latticeLevel\": {0},\n", cfg.LatticeLevel);
            sb.AppendFormat(inv, "  \"maxExpLevel\": {0},\n", cfg.MaxExpLevel);
            sb.AppendFormat(inv, "  \"maxSheetsPerCell\": {0},\n", r.MaxSheetsPerCell);
            sb.AppendFormat(inv, "  \"edgesWithTwoRoots\": {0},\n", r.EdgesWithTwoRoots);
            sb.AppendFormat(inv, "  \"edgesWithAnyRoot\": {0},\n", r.EdgesWithAnyRoot);
            sb.AppendFormat(inv, "  \"cellsWithRoots\": {0},\n", r.CellsWithRoots);
            sb.AppendFormat(inv, "  \"cellsBlocked\": {0},\n", r.CellsBlocked);
            sb.AppendFormat(inv, "  \"canonicalEdgeRoots\": {0},\n", r.CanonEdgeRoots);
            sb.AppendFormat(inv, "  \"canonicalRootedFaces\": {0},\n", r.CanonRootedFaces);
            sb.AppendFormat(inv, "  \"canonicalArcs\": {0},\n", r.CanonArcs);
            sb.AppendFormat(inv, "  \"canonicalFaceUnsupported\": {0},\n", r.CanonFaceUnsupported);
            sb.AppendFormat(inv, "  \"canonicalFaceAmbiguous\": {0},\n", r.CanonFaceAmbiguous);
            sb.AppendFormat(inv, "  \"canonicalChecked\": {0},\n", r.CanonChecked);
            sb.AppendFormat(inv, "  \"canonicalFail\": {0},\n", r.CanonFail);
            sb.AppendFormat(inv, "  \"canonicalFallbackOk\": {0},\n", r.CanonFallbackOk);
            sb.AppendFormat(inv, "  \"canonicalFallbackFail\": {0},\n", r.CanonFallbackFail);
            sb.AppendFormat(inv, "  \"totalMs\": {0},\n", r.TotalTicksMs);
            double densityMs = 0, octreeMs = 0, topologyMs = 0, qefMs = 0, validationMs = 0, compactionMs = 0, indirectMs = 0;
            if (r.PassMs != null)
            {
                foreach (var kv in r.PassMs)
                {
                    string k = kv.Key; double v = kv.Value;
                    if (k == "C0_FineField") densityMs += v;
                    if (k.StartsWith("P0_") || k.StartsWith("P7_") || k == "C3_FaceOwnership") octreeMs += v;
                    if (k == "P1_Edges" || k == "P2_AdaptiveFaces" || k == "P2_Faces" || k == "P3_Sheets" || k == "P5_Match" || k == "P6_AdaptivePolygons" || k == "P6_Polygons" || k == "C5_PreResolve" || k == "C4_CanonicalValidate") topologyMs += v;
                    if (k == "P4_QEF") qefMs += v;
                    if (k == "P8_Validate") validationMs += v;
                    if (k == "P9_Compact") compactionMs += v;
                    if (k == "S5_DrawArgs") indirectMs += v;
                }
            }
            sb.AppendFormat(inv, "  \"pipelineStats\": {{\"densityEvalMs\": {0}, \"octreeMs\": {1}, \"topologyMs\": {2}, \"qefMs\": {3}, \"validationMs\": {4}, \"compactionMs\": {5}, \"indirectArgsMs\": {6}}},\n",
                densityMs, octreeMs, topologyMs, qefMs, validationMs, compactionMs, indirectMs);
            sb.AppendFormat(inv, "  \"determinism\": {{\"hashRun1\": \"{0}\", \"hashRun2\": \"{1}\", \"equal\": {2}}},\n", hash1, hash2, hash1 == hash2 ? "true" : "false");

            sb.Append("  \"cellStatusHistogram\": {");
            var sk = new List<uint>(r.CellStatusHistogram.Keys); sk.Sort();
            for (int i = 0; i < sk.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": {1}", sk[i], r.CellStatusHistogram[sk[i]]);
            }
            sb.Append("},\n");
            sb.Append("  \"sheetCountHistogram\": {");
            var shk = new List<int>(r.SheetCountHistogram.Keys); shk.Sort();
            for (int i = 0; i < shk.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": {1}", shk[i], r.SheetCountHistogram[shk[i]]);
            }
            sb.Append("},\n");
            sb.Append("  \"edgeStatusHistogram\": {");
            var ek = new List<uint>(r.EdgeStatusHistogram.Keys); ek.Sort();
            for (int i = 0; i < ek.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": {1}", ek[i], r.EdgeStatusHistogram[ek[i]]);
            }
            sb.Append("},\n");
            sb.Append("  \"faceStatusHistogram\": {");
            var fk = new List<uint>(r.FaceStatusHistogram.Keys); fk.Sort();
            for (int i = 0; i < fk.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": {1}", fk[i], r.FaceStatusHistogram[fk[i]]);
            }
            sb.Append("},\n");
            sb.Append("  \"passMs\": {");
            int pi = 0;
            foreach (var kv in r.PassMs)
            {
                if (pi++ > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": {1:R}", kv.Key, kv.Value);
            }
            sb.Append("},\n");
            sb.Append("  \"finalCounters\": [");
            for (int i = 0; i < r.FinalCounters.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(r.FinalCounters[i]);
            }
            sb.Append("],\n");
            sb.Append("  \"waveTrace\": [\n");
            for (int i = 0; i < r.WaveTrace.Count; i++)
            {
                var w = r.WaveTrace[i];
                sb.AppendFormat(inv, "    {{\"wave\": {0}, \"cells\": {1}, \"edgeTotal\": {2}, \"edgeTwo\": {3}, \"edgeAnyRoot\": {4}, \"edgeSimple\": {5}, \"edgeCap\": {6}, \"edgeTangent\": {7}, \"edgeNode\": {8}, \"edgeUndet\": {9}, \"faceSaddle\": {10}, \"facePattern\": {11}, \"sheetGradient\": {12}, \"sheetCap\": {13}, \"sheetSplit\": {14}, \"interior\": {15}, \"qefRes\": {16}, \"qefIll\": {17}, \"qefEnv\": {18}, \"crossLod\": {19}, \"triTotal\": {20}, \"cellsRoot\": {21}, \"boundarySkip\": {22}, \"polyFail\": {23}, \"p8Fail\": {24}, \"orientFail\": {25}, \"degen\": {26}, \"nonFinite\": {27}, \"refinedCells\": {28}, \"mixedGrid\": {29}, \"topoRefine\": {30}, \"canonChecked\": {31}, \"canonFail\": {32}, \"canonRootedFaces\": {33}, \"canonArcs\": {34}, \"windingConflicts\": {35}, \"nonManifoldEdges\": {36}, \"mixedRefine\": {37}}}",
                    w.Wave, w.CellCount, w.EdgeTotal, w.EdgeTwo, w.EdgeAnyRoot, w.EdgeSimple, w.EdgeCap, w.EdgeTangent,
                    w.EdgeNode, w.EdgeUndet, w.FaceSaddle, w.FacePattern, w.SheetGradient, w.SheetCap, w.SheetSplit,
                    w.Interior, w.QefRes, w.QefIll, w.QefEnv, w.CrossLod, w.TriTotal, w.CellsRoot, w.BoundarySkip,
                    w.PolyFail, w.P8Fail, w.OrientFail, w.Degen, w.NonFinite, w.RefinedCells, w.MixedGrid, w.TopoRefine,
                    w.CanonChecked, w.CanonFail, w.CanonRootedFaces, w.CanonArcs,
                    w.WindingConflicts, w.NonManifoldEdges, w.MixedRefine);
                sb.Append(i + 1 < r.WaveTrace.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            File.WriteAllText(jsonPath, sb.ToString(), new UTF8Encoding(false));

            // OBJ export of accepted geometry only.
            using (var w = new StreamWriter(objPath, false, new UTF8Encoding(false)))
            {
                w.WriteLine("# CADC prototype accepted mesh: " + cfg.Name);
                w.WriteLine("# vertices: " + r.AcceptedVertexCount + " triangles: " + r.AcceptedTriangleCount);
                for (int i = 0; i < r.AcceptedVertexCount; i++)
                {
                    w.WriteLine(string.Format(inv, "v {0:F8} {1:F8} {2:F8}",
                        r.AcceptedPositions[i * 3], r.AcceptedPositions[i * 3 + 1], r.AcceptedPositions[i * 3 + 2]));
                }
                for (int t = 0; t < r.AcceptedTriangleCount; t++)
                {
                    w.WriteLine(string.Format(inv, "f {0} {1} {2}",
                        r.AcceptedIndices[t * 3] + 1, r.AcceptedIndices[t * 3 + 1] + 1, r.AcceptedIndices[t * 3 + 2] + 1));
                }
            }
            // Provenance: uint32 per accepted vertex (packed cell key + sheet ordinal<<24).
            if (r.AcceptedProv != null && r.AcceptedProv.Length > 0)
            {
                var bytes = new byte[r.AcceptedProv.Length * 4];
                Buffer.BlockCopy(r.AcceptedProv, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(provPath, bytes);
            }
            else
            {
                File.WriteAllBytes(provPath, new byte[0]);
            }
            // Canonical root key per accepted triangle.
            if (r.AcceptedRootKeys != null && r.AcceptedRootKeys.Length > 0)
            {
                var rb = new byte[r.AcceptedRootKeys.Length * 4];
                Buffer.BlockCopy(r.AcceptedRootKeys, 0, rb, 0, rb.Length);
                File.WriteAllBytes(rootsPath, rb);
            }
            else
            {
                File.WriteAllBytes(rootsPath, new byte[0]);
            }
            WriteWireSidecar(cfg, r);
        }

        private static void WriteWireSidecar(CadcTestConfig cfg, CadcRunResult r)
        {
            string path = Path.Combine(EvidenceDir, cfg.Name + "_wire.json");
            var inv = CultureInfo.InvariantCulture;
            var wd = CadcStage11WireBuilder.BuildFromResult(r);
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.AppendFormat(inv, "  \"name\": \"{0}\",\n", Esc(cfg.Name));
            sb.AppendFormat(inv, "  \"accepted\": {0},\n", r.RegionValid ? "true" : "false");
            sb.Append("  \"source_note\": \"render-only vertex expansion from actual GPU accepted triangle indices and positions; same triangle count and topology; barycentric per triangle corner only\",\n");
            sb.AppendFormat(inv, "  \"triangle_count\": {0},\n", wd.TriangleCount);
            sb.AppendFormat(inv, "  \"expanded_triangle_count\": {0},\n", wd.TriangleCount);
            sb.AppendFormat(inv, "  \"expanded_vertex_count\": {0},\n", wd.ExpandedVertexCount);
            sb.Append("  \"barycentric_scheme\": \"per-triangle-corner-barycentric\",\n");
            sb.Append("  \"wireframe_uses_actual_indices\": true,\n");
            sb.AppendFormat(inv, "  \"expanded_positions_sha256\": \"{0}\",\n", wd.ExpandedPositionsSha256);
            sb.AppendFormat(inv, "  \"component_count\": {0},\n", wd.ComponentCount);
            sb.Append("  \"triangle_indices\": [");
            for (int i = 0; i < wd.TriangleIndices.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(wd.TriangleIndices[i].ToString(inv));
            }
            sb.Append("],\n");
            sb.Append("  \"wire_edges\": [");
            for (int i = 0; i < wd.EdgeKeys.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(wd.EdgeKeys[i]).Append("\"");
            }
            sb.Append("],\n");
            sb.Append("  \"triangle_lod\": [");
            for (int i = 0; i < wd.TriangleLod.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(wd.TriangleLod[i]).Append("\"");
            }
            sb.Append("],\n");
            sb.Append("  \"triangle_component\": [");
            for (int i = 0; i < wd.TriangleComponent.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(wd.TriangleComponent[i].ToString(inv));
            }
            sb.Append("],\n");
            sb.AppendFormat(inv, "  \"lod_palette\": {{\"L5\": \"{0}\", \"L6\": \"{1}\", \"mixed\": \"{2}\"}},\n",
                CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L5Color),
                CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L6Color),
                CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.MixedColor));
            sb.Append("  \"component_palette\": [");
            for (int i = 0; i < CadcStage11WireBuilder.ComponentPalette.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"").Append(CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentPalette[i])).Append("\"");
            }
            sb.Append("]\n}\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
