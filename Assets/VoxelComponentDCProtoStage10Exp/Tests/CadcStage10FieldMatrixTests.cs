using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage10Exp.Tests
{
    [Serializable]
    public sealed class Stage10FieldRecord
    {
        public string name;
        public string expected_outcome;
        public int field_mode;
        public float field_param;
        public int init_level;
        public int max_level;
        public bool true_mixed_lod;
        public bool accepted;
        public uint reject_code;
        public bool budget_rejected;
        public int wave_count;
        public int vertices;
        public int triangles;
        public int cell_count_final;
        public int max_sheets_per_cell;
        public int edges_with_any_root;
        public int edges_with_two_roots;
        public int rejected_cells;
        public uint gpu_winding_conflicts;
        public uint gpu_nonmanifold_edges;
        public uint gpu_edge_ownership_errors;
        public uint gpu_winding_boundary_edges;
        public uint gpu_winding_checked;
        public uint canon_edge_roots;
        public uint canon_rooted_faces;
        public uint canon_fail;
        public uint total_mixed_refine_requests;
        public string geometry_hash;
        public bool deterministic_fresh_runner;
        public long buffer_memory_bytes;
        public long peak_memory_bytes;
        public long cpu_observed_ms;
        public uint[] final_counters;
        public float[] accepted_positions;
        public int[] accepted_indices;
        public uint[] accepted_prov;
        public uint[] accepted_root_keys;
    }

    public sealed class CadcStage10FieldMatrixTests
    {
        private static string Hash(CadcRunResult r)
        {
            using (var sha = SHA256.Create())
            {
                var ms = new MemoryStream();
                Action<uint> U = delegate(uint v) { ms.Write(BitConverter.GetBytes(v), 0, 4); };
                U(r.RegionValid ? 1u : 0u); U(r.RejectCode); U(r.BudgetRejected ? 1u : 0u);
                U((uint)r.AcceptedVertexCount); U((uint)r.AcceptedTriangleCount);
                for (int i = 0; i < r.FinalCounters.Length; i++) U(r.FinalCounters[i]);
                if (r.AcceptedPositions != null)
                {
                    var b = new byte[r.AcceptedPositions.Length * 4];
                    Buffer.BlockCopy(r.AcceptedPositions, 0, b, 0, b.Length); ms.Write(b, 0, b.Length);
                }
                if (r.AcceptedIndices != null)
                {
                    var b = new byte[r.AcceptedIndices.Length * 4];
                    Buffer.BlockCopy(r.AcceptedIndices, 0, b, 0, b.Length); ms.Write(b, 0, b.Length);
                }
                if (r.AcceptedProv != null)
                {
                    var b = new byte[r.AcceptedProv.Length * 4];
                    Buffer.BlockCopy(r.AcceptedProv, 0, b, 0, b.Length); ms.Write(b, 0, b.Length);
                }
                if (r.AcceptedRootKeys != null)
                {
                    var b = new byte[r.AcceptedRootKeys.Length * 4];
                    Buffer.BlockCopy(r.AcceptedRootKeys, 0, b, 0, b.Length); ms.Write(b, 0, b.Length);
                }
                return BitConverter.ToString(sha.ComputeHash(ms.ToArray())).Replace("-", "");
            }
        }

        private static string Dir
        {
            get
            {
                string root = Path.GetDirectoryName(Application.dataPath);
                string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage10", "field_evidence");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static List<CadcTestConfig> Matrix()
        {
            return new List<CadcTestConfig>
            {
                CadcTestConfigs.M1(), CadcTestConfigs.M2(), CadcTestConfigs.M3(), CadcTestConfigs.M4(),
                CadcTestConfigs.M5(), CadcTestConfigs.M6(), CadcTestConfigs.M7(), CadcTestConfigs.M8(),
                CadcTestConfigs.M9A(), CadcTestConfigs.M9B(), CadcTestConfigs.M9C(), CadcTestConfigs.M10(),
                CadcTestConfigs.M11(), CadcTestConfigs.M12(),
                CadcTestConfigs.I2(), CadcTestConfigs.I3(), CadcTestConfigs.I4(), CadcTestConfigs.I5(),
                CadcTestConfigs.I6(), CadcTestConfigs.I7(), CadcTestConfigs.I9(), CadcTestConfigs.I10(),
                CadcTestConfigs.S7_ThinWallWithNoise(), CadcTestConfigs.S7_IntersectingTunnels(),
                CadcTestConfigs.S7_MultiComponentMixed(), CadcTestConfigs.S7_TunnelMixedClone(),
                CadcTestConfigs.S7_ZeroExact(), CadcTestConfigs.S7_ZeroPositivePerturb(), CadcTestConfigs.S7_ZeroNegativePerturb(),
                CadcTestConfigs.N2(), CadcTestConfigs.N3(), CadcTestConfigs.N4(), CadcTestConfigs.N5(),
                CadcTestConfigs.N6(), CadcTestConfigs.N7(), CadcTestConfigs.N8(), CadcTestConfigs.N9(), CadcTestConfigs.N10()
            };
        }

        private sealed class Rec
        {
            public CadcTestConfig Cfg;
            public CadcRunResult R;
            public string Hash;
        }

        [Test]
        public void S10_ComplexFieldMatrix_ExactPresets_RecordedAndDeterministic()
        {
            var configs = Matrix();
            var first = new List<Rec>();
            // One runner for pass 1; the legacy runner preallocates about 1 GB of GPU buffers.
            // Creating dozens of runners in one process exhausts the integrated GPU budget.
            using (var runner = new CadcGpuRunner())
            {
                foreach (var cfg in configs)
                {
                    var r = runner.Build(cfg);
                    string h = Hash(r);
                    CheckInvariants(cfg, r);
                    first.Add(new Rec { Cfg = cfg, R = r, Hash = h });
                }
            }
            var second = new List<Rec>();
            using (var runner = new CadcGpuRunner())
            {
                foreach (var cfg in configs)
                {
                    var r = runner.Build(cfg);
                    string h = Hash(r);
                    CheckInvariants(cfg, r);
                    second.Add(new Rec { Cfg = cfg, R = r, Hash = h });
                }
            }
            var summary = new StringBuilder();
            int accepted = 0, rejected = 0;
            for (int i = 0; i < configs.Count; i++)
            {
                var cfg = configs[i];
                var r1 = first[i].R; var r2 = second[i].R;
                Assert.AreEqual(first[i].Hash, second[i].Hash, cfg.Name + " deterministic across fresh runner");
                Assert.AreEqual(r1.RegionValid, r2.RegionValid, cfg.Name + " valid parity");
                Assert.AreEqual(r1.RejectCode, r2.RejectCode, cfg.Name + " reject code parity");
                Assert.AreEqual(r1.AcceptedVertexCount, r2.AcceptedVertexCount, cfg.Name + " V parity");
                Assert.AreEqual(r1.AcceptedTriangleCount, r2.AcceptedTriangleCount, cfg.Name + " T parity");
                if (r1.RegionValid) accepted++; else rejected++;
                var rec = new Stage10FieldRecord
                {
                    name = r1.Name, expected_outcome = cfg.ExpectedOutcome, field_mode = cfg.FieldMode,
                    field_param = cfg.FieldParam, init_level = cfg.InitLevel, max_level = cfg.MaxLevel,
                    true_mixed_lod = cfg.TrueMixedLod, accepted = r1.RegionValid, reject_code = r1.RejectCode,
                    budget_rejected = r1.BudgetRejected, wave_count = r1.WaveCount,
                    vertices = r1.AcceptedVertexCount, triangles = r1.AcceptedTriangleCount,
                    cell_count_final = r1.CellCountFinal, max_sheets_per_cell = r1.MaxSheetsPerCell,
                    edges_with_any_root = r1.EdgesWithAnyRoot, edges_with_two_roots = r1.EdgesWithTwoRoots,
                    rejected_cells = r1.RejectedCells, gpu_winding_conflicts = r1.GpuWindingConflicts,
                    gpu_nonmanifold_edges = r1.GpuNonManifoldEdges, gpu_edge_ownership_errors = r1.GpuEdgeOwnershipErrors,
                    gpu_winding_boundary_edges = r1.GpuWindingBoundaryEdges, gpu_winding_checked = r1.GpuWindingChecked,
                    canon_edge_roots = r1.CanonEdgeRoots, canon_rooted_faces = r1.CanonRootedFaces,
                    canon_fail = r1.CanonFail, total_mixed_refine_requests = r1.TotalMixedRefineRequests,
                    geometry_hash = first[i].Hash, deterministic_fresh_runner = true,
                    buffer_memory_bytes = r1.BufferMemoryBytes, peak_memory_bytes = r1.PeakMemoryBytes,
                    cpu_observed_ms = r1.TotalTicksMs, final_counters = r1.FinalCounters,
                    accepted_positions = r1.RegionValid ? r1.AcceptedPositions : new float[0],
                    accepted_indices = r1.RegionValid ? r1.AcceptedIndices : new int[0],
                    accepted_prov = r1.RegionValid ? r1.AcceptedProv : new uint[0],
                    accepted_root_keys = r1.RegionValid ? r1.AcceptedRootKeys : new uint[0]
                };
                File.WriteAllText(Path.Combine(Dir, cfg.Name + ".json"), JsonUtility.ToJson(rec, true));
                summary.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} accepted={1} reject={2} V={3} T={4} winding={5} nm={6} canonFail={7} waves={8}\n",
                    cfg.Name, r1.RegionValid, r1.RejectCode, r1.AcceptedVertexCount, r1.AcceptedTriangleCount,
                    r1.GpuWindingConflicts, r1.GpuNonManifoldEdges, r1.CanonFail, r1.WaveCount);
            }
            summary.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "TOTAL={0} ACCEPTED={1} REJECTED={2}\n", configs.Count, accepted, rejected);
            File.WriteAllText(Path.Combine(Dir, "_summary.txt"), summary.ToString());
            Debug.Log("STAGE10_FIELD_MATRIX " + configs.Count + " accepted=" + accepted + " rejected=" + rejected);
            Assert.AreEqual(configs.Count, accepted + rejected);
        }

        private static void CheckInvariants(CadcTestConfig cfg, CadcRunResult r)
        {
            if (r.RegionValid)
            {
                Assert.AreEqual(0u, r.GpuWindingConflicts, cfg.Name + " accepted zero winding conflicts");
                Assert.AreEqual(0u, r.GpuNonManifoldEdges, cfg.Name + " accepted zero non-manifold");
                Assert.AreEqual(0u, r.GpuEdgeOwnershipErrors, cfg.Name + " accepted zero ownership errors");
                Assert.IsTrue(r.AcceptedVertexCount > 0 && r.AcceptedTriangleCount > 0, cfg.Name + " accepted has geometry");
            }
            else
            {
                Assert.AreEqual(0, r.AcceptedVertexCount, cfg.Name + " rejected zero exported V");
                Assert.AreEqual(0, r.AcceptedTriangleCount, cfg.Name + " rejected zero exported T");
            }
        }
    }
}
