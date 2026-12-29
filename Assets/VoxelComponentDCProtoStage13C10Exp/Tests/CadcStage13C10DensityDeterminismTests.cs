using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10DeterminismEntry
    {
        public string Name;
        public int ReverseTraversal;
        public uint RegionFlags;
        public int Roots;
        public int Contours;
        public int AcceptedVertices;
        public int AcceptedTriangles;
        public string GeometryHash;
        public string RootHash;
        public string ContourHash;
        public string SheetVertHash;
        public string PolygonHash;
        public string AcceptedHash;
        public string DensitySampleHash;
        public string RejectionCodeKey;
    }

    [Serializable]
    public sealed class CadcStage13C10DeterminismEvidence
    {
        public string Stage = "Stage13C10_C5_Determinism";
        public bool AllForwardEqualsReverse;
        public string DensitySampleHash;
        public List<CadcStage13C10DeterminismEntry> Entries = new List<CadcStage13C10DeterminismEntry>();
        public List<string> ForwardReverseMismatches = new List<string>();
    }

    public sealed class CadcStage13C10DensityDeterminismTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        private static string Sha(byte[] b)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(b);
                var sb = new StringBuilder();
                foreach (var x in h) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }

        private static void AddF(MemoryStream ms, float v) { ms.Write(BitConverter.GetBytes(v), 0, 4); }
        private static void AddU(MemoryStream ms, uint v) { ms.Write(BitConverter.GetBytes(v), 0, 4); }
        private static void AddI(MemoryStream ms, int v) { ms.Write(BitConverter.GetBytes(v), 0, 4); }

        private static string ClassifyFlagsKey(uint flags)
        {
            if (flags == 0u) return "ACCEPT";
            if ((flags & 8130u) == 8130u) return "REJECT_ROOT_NODE_ZERO";
            if ((flags & 4096u) != 0u) return "REJECT_DENSITY_GRADIENT";
            if ((flags & 8192u) != 0u) return "REJECT_UNDERSAMPLED";
            if ((flags & 32u) != 0u) return "REJECT_QEF";
            return "REJECT_FLAGS_" + flags.ToString();
        }

        private static CadcStage13C10DeterminismEntry RunOne(CadcStage13C10UnifiedRunner runner, CadcStage13C10UnifiedConfig c, int reverse, string sampleHash)
        {
            var cfg = CadcStage13C10UnifiedConfig.Density(c.Name, c.Family, (float[])c.P.Clone(), c.Seed, c.MaxFrequency, c.MinThickness, reverse, c.RequireMesh, c.Expected);
            var r = runner.Build(cfg);
            var e = new CadcStage13C10DeterminismEntry
            {
                Name = c.Name, ReverseTraversal = reverse, RegionFlags = r.RegionFlags,
                Roots = r.Roots.Count, Contours = r.Contours.Count,
                AcceptedVertices = (int)r.AcceptedVertexCount, AcceptedTriangles = (int)r.AcceptedTriangleCount,
                GeometryHash = r.GeometryHash, DensitySampleHash = sampleHash,
                RejectionCodeKey = ClassifyFlagsKey(r.RegionFlags)
            };
            using (var ms = new MemoryStream())
            {
                foreach (var rt in r.Roots)
                {
                    AddU(ms, rt.EdgeKey); AddU(ms, rt.Ordinal); AddU(ms, rt.Sheet); AddU(ms, rt.Flags);
                    AddF(ms, rt.T); AddF(ms, rt.Px); AddF(ms, rt.Py); AddF(ms, rt.Pz);
                    AddF(ms, rt.Nx); AddF(ms, rt.Ny); AddF(ms, rt.Nz); AddF(ms, rt.GradLen);
                }
                e.RootHash = Sha(ms.ToArray());
            }
            using (var ms = new MemoryStream())
            {
                foreach (var co in r.Contours)
                {
                    AddU(ms, co.FaceKey); AddU(ms, co.Sheet); AddU(ms, co.RootCount); AddU(ms, co.Valid);
                    AddU(ms, co.KeyLo); AddU(ms, co.KeyHi);
                    foreach (var k in co.RootKeys) AddU(ms, k);
                }
                e.ContourHash = Sha(ms.ToArray());
            }
            using (var ms = new MemoryStream())
            {
                foreach (var sv in r.SheetVerts)
                {
                    AddU(ms, sv.CellKey); AddU(ms, sv.Sheet); AddU(ms, sv.Component); AddU(ms, sv.Status);
                    AddU(ms, sv.Level); AddF(ms, sv.X); AddF(ms, sv.Y); AddF(ms, sv.Z);
                    AddF(ms, sv.Residual); AddF(ms, sv.GeomErr); AddF(ms, sv.MaxEig); AddF(ms, sv.MinEig);
                    AddU(ms, sv.RootCount);
                }
                e.SheetVertHash = Sha(ms.ToArray());
            }
            using (var ms = new MemoryStream())
            {
                foreach (var p in r.Polys)
                {
                    AddU(ms, p.Key); AddU(ms, p.Sheet); AddU(ms, p.Component); AddU(ms, p.Level);
                    AddU(ms, p.Count); AddU(ms, p.SourceEdge); AddU(ms, p.Oriented);
                    foreach (var v in p.V) AddI(ms, v);
                    foreach (var x in p.P) AddF(ms, x);
                }
                e.PolygonHash = Sha(ms.ToArray());
            }
            using (var ms = new MemoryStream())
            {
                foreach (var x in r.AcceptedPositions) AddF(ms, x);
                foreach (var x in r.AcceptedProvenance) AddU(ms, x);
                foreach (var x in r.AcceptedIndices) AddI(ms, x);
                foreach (var x in r.AcceptedRootKinds) AddU(ms, x);
                e.AcceptedHash = Sha(ms.ToArray());
            }
            return e;
        }

        [Test]
        public void CadcStage13C10Density_Determinism()
        {
            var cases = new List<CadcStage13C10UnifiedConfig>();
            cases.Add(CadcStage13C10UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.17f, 0.17f, 0, 1, "ACCEPT"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 108, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C09_Cave", 9, P(0.5625f, 0.50f, 0.50f, 0.22f, 0.60f, 0.50f, 0.50f, 0.06f, 0.45f), 109, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C10_IntersectingTunnels", 10, P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f), 110, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C17_ExactZeroNode", 17, P(0f, 0f, 1f, 0.5f), 117, 0.5f, 0.10f, 0, 1, "REJECT_ROOT_NODE"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C19_MultipleRootsShell", 19, P(0.71f, 0.50f, 0.50f, 0.13f, 0.022f), 119, 0.5f, 0.044f, 0, 1, "ACCEPT"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C20_UndersampledHighFreq", 20, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 1.0f, 0f, 4f), 120, 8.0f, 0.10f, 0, 1, "REJECT_UNDERSAMPLED"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C26_TunnelMixedL5L6", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 126, 0.5f, 0.08f, 0, 1, "ACCEPT_MIXED"));
            cases.Add(CadcStage13C10UnifiedConfig.Density("C27_MultipleSheetsMixedL5L6", 19, P(0.54f, 0.50f, 0.50f, 0.13f, 0.022f), 127, 0.5f, 0.044f, 0, 1, "ACCEPT_MIXED"));

            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string evDir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(evDir);
            var ev = new CadcStage13C10DeterminismEvidence();
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                // Density sample hash (C05 family) at fixed canonical sample grid.
                var c05 = CadcStage13C10UnifiedConfig.Density("C05", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.025f, 0.30f, 0f, 3f), 105, 1.20f, 0.10f, 0, 1, "ACCEPT");
                var pts = new float[8 * 8 * 8 * 3]; int pi = 0;
                for (int z = 0; z < 8; z++) for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
                { pts[pi++] = (x + 0.31f) / 8f; pts[pi++] = (y + 0.47f) / 8f; pts[pi++] = (z + 0.63f) / 8f; }
                var sd = runner.SampleDensity(c05, pts);
                using (var ms = new MemoryStream())
                {
                    for (int i = 0; i < sd.SampleCount; i++)
                    { AddF(ms, sd.Values[i]); AddF(ms, sd.GradX[i]); AddF(ms, sd.GradY[i]); AddF(ms, sd.GradZ[i]); AddU(ms, (uint)sd.Sheets[i]); }
                    ev.DensitySampleHash = Sha(ms.ToArray());
                }
                bool allOk = true;
                foreach (var c in cases)
                {
                    var fwd = RunOne(runner, c, 0, ev.DensitySampleHash);
                    var rev = RunOne(runner, c, 1, ev.DensitySampleHash);
                    ev.Entries.Add(fwd); ev.Entries.Add(rev);
                    bool same = fwd.RegionFlags == rev.RegionFlags && fwd.Roots == rev.Roots && fwd.Contours == rev.Contours &&
                        fwd.AcceptedVertices == rev.AcceptedVertices && fwd.AcceptedTriangles == rev.AcceptedTriangles &&
                        fwd.GeometryHash == rev.GeometryHash && fwd.RootHash == rev.RootHash && fwd.ContourHash == rev.ContourHash &&
                        fwd.SheetVertHash == rev.SheetVertHash && fwd.PolygonHash == rev.PolygonHash && fwd.AcceptedHash == rev.AcceptedHash &&
                        fwd.RejectionCodeKey == rev.RejectionCodeKey;
                    if (!same) { allOk = false; ev.ForwardReverseMismatches.Add(c.Name); }
                }
                ev.AllForwardEqualsReverse = allOk;
            }
            string outPath = Environment.GetEnvironmentVariable("STAGE12_DETERMINISM_OUT");
            if (string.IsNullOrEmpty(outPath)) outPath = Path.Combine(evDir, "c5_determinism_run.json");
            File.WriteAllText(outPath, JsonUtility.ToJson(ev, true));
            Assert.IsTrue(ev.AllForwardEqualsReverse, "forward and reverse traversal must match");
        }
    }
}
