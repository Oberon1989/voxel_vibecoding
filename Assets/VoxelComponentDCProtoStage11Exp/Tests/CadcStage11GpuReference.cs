using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp.Tests
{
    /// <summary>Independent Stage 9 CPU reference. Reuses the untouched Stage 8
    /// reference models for root scanning, contour identity and ear clipping,
    /// with explicit deterministic key conversion for the Stage 9 two-word GPU
    /// representation. It never generates production GPU topology.</summary>
    public static class CadcStage11CpuReference
    {
        public const int N = 10;

        public static uint EdgeKey(int axis, int ix, int iy, int iz, int level = 6)
        {
            return (uint)axis | ((uint)ix << 2) | ((uint)iy << 8) | ((uint)iz << 14) | ((uint)(level & 7) << 20);
        }

        public static int EdgeIndex(int axis, int ix, int iy, int iz) { return (((iz * 11 + iy) * 11 + ix) * 3 + axis); }

        public static void DecodeEdge(int e, out int axis, out int ix, out int iy, out int iz)
        {
            axis = e % 3; int t = e / 3;
            ix = t % 11; t /= 11; iy = t % 11; iz = t / 11;
        }

        public static uint FaceKey(int axis, int plane, int u0, int v0, int level = 6)
        {
            return (uint)axis | ((uint)plane << 2) | ((uint)u0 << 8) | ((uint)v0 << 14) | ((uint)(level & 7) << 20);
        }

        public static void DecodeFace(int f, out int axis, out int plane, out int u0, out int v0)
        {
            v0 = f % 10; int t = f / 10; u0 = t % 10; t /= 10; plane = t % 11; axis = t / 11;
        }

        public static uint CellKey(int ix, int iy, int iz, int level = 6)
        {
            return (uint)(ix & 15) | ((uint)(iy & 15) << 4) | ((uint)(iz & 15) << 8) | ((uint)(level & 7) << 16);
        }

        public static Vector3d EdgeStartD(int axis, int ix, int iy, int iz, double h = 0.1)
        {
            return new Vector3d(ix * h, iy * h, iz * h);
        }

        public sealed class RootRef
        {
            public ulong EdgeKey;
            public int Ordinal;
            public double T;
            public int Sheet; // 0-based GPU convention
            public double Px, Py, Pz;
            public ulong Key { get { return (EdgeKey << 8) | (ulong)(uint)(Ordinal & 255); } }
        }

        public static List<RootRef> DetectEdgeRoots(CadcStage11Config c, int axis, int ix, int iy, int iz, bool reversed = false)
        {
            bool valid = (axis == 0) ? ix < N : ((axis == 1) ? iy < N : iz < N);
            if (!valid || c.FieldKind == 0) return new List<RootRef>();
            uint ek = EdgeKey(axis, ix, iy, iz, c.Level);
            double h = 1.0 / N;
            double ax = ix * h, ay = iy * h, az = iz * h;
            double dx = axis == 0 ? 1 : 0, dy = axis == 1 ? 1 : 0, dz = axis == 2 ? 1 : 0;
            var all = new List<RootRef>();
            int channels = c.FieldKind == 1 ? 1 : c.ChannelCount;
            for (int s = 0; s < channels; s++)
            {
                Func<double, double> f;
                if (c.FieldKind == 1)
                {
                    f = delegate(double t) { return Math.Cos(Math.PI * c.RootK * t); };
                }
                else
                {
                    int ch = s;
                    f = delegate(double t)
                    {
                        double px = ax + dx * t * h, py = ay + dy * t * h, pz = az + dz * t * h;
                        Vector4 n = c.PlaneN[ch];
                        return n.x * px + n.y * py + n.z * pz - c.PlaneD[ch];
                    };
                }
                int samples = (c.FieldKind == 1) ? 2048 : 64;
                bool ovf;
                var raw = CadcStage11Experiments.DetectOrderedRoots(f, ek, s, samples, 4096, out ovf);
                foreach (var r in raw)
                {
                    double t = r.T;
                    if (reversed) t = 1.0 - t;
                    all.Add(new RootRef { EdgeKey = ek, Ordinal = 0, T = t, Sheet = s });
                }
            }
            all.Sort(delegate(RootRef a, RootRef b)
            {
                int k = a.T.CompareTo(b.T); if (k != 0) return k;
                k = a.Sheet.CompareTo(b.Sheet); if (k != 0) return k;
                return a.EdgeKey.CompareTo(b.EdgeKey);
            });
            for (int i = 0; i < all.Count; i++)
            {
                all[i].Ordinal = i;
                double t = all[i].T;
                all[i].Px = (ax + dx * t * h) * 1.0;
                all[i].Py = (ay + dy * t * h) * 1.0;
                all[i].Pz = (az + dz * t * h) * 1.0;
            }
            return all;
        }

        public static List<RootRef> WaveRootsExpected(int k, uint edgeKey)
        {
            var l = new List<RootRef>();
            int n = Math.Min(k, 8);
            for (int i = 0; i < n; i++)
            {
                double t = (2.0 * i + 1.0) / (2.0 * k);
                l.Add(new RootRef { EdgeKey = edgeKey, Ordinal = i, T = t, Sheet = 0 });
            }
            return l;
        }

        public static int[] FaceBoundaryEdges(int axis, int plane, int u0, int v0)
        {
            int ua = (axis + 1) % 3, va = (axis + 2) % 3;
            int[] cu = { u0, u0 + 1, u0 + 1, u0 };
            int[] cv = { v0, v0, v0 + 1, v0 + 1 };
            var edges = new int[4];
            for (int i = 0; i < 4; i++)
            {
                int[] a = new int[3]; int[] b = new int[3];
                a[axis] = plane; b[axis] = plane;
                a[ua] = cu[i]; b[ua] = cu[(i + 1) % 4];
                a[va] = cv[i]; b[va] = cv[(i + 1) % 4];
                int ea = 0;
                if (a[0] != b[0]) ea = 0; else if (a[1] != b[1]) ea = 1; else ea = 2;
                int[] lo = (int[])a.Clone(); int[] hi = (int[])b.Clone();
                if (a[ea] > b[ea]) { lo = (int[])b.Clone(); hi = (int[])a.Clone(); }
                edges[i] = EdgeIndex(ea, lo[0], lo[1], lo[2]);
            }
            return edges;
        }

        public static List<CadcStage11Experiments.Contour> BuildContours(CadcStage11Config c, int faceIndex, Dictionary<int, List<RootRef>> cache, bool coarseFirst, out List<string> errors)
        {
            int axis, plane, u0, v0;
            DecodeFace(faceIndex, out axis, out plane, out u0, out v0);
            uint fk = FaceKey(axis, plane, u0, v0, c.Level);
            var roots = new List<CadcStage11Experiments.Root>();
            foreach (int e in FaceBoundaryEdges(axis, plane, u0, v0))
            {
                List<RootRef> er;
                if (!cache.TryGetValue(e, out er)) { er = DetectEdgeRoots(c, e); cache[e] = er; }
                foreach (var r in er)
                {
                    roots.Add(new CadcStage11Experiments.Root
                    {
                        EdgeKey = r.EdgeKey, Ordinal = r.Ordinal, T = r.T, SheetId = r.Sheet + 1
                    });
                }
            }
            return CadcStage11Experiments.BuildFaceContours(fk, roots, coarseFirst, out errors);
        }

        public static List<RootRef> DetectEdgeRoots(CadcStage11Config c, int edgeIndex)
        {
            int axis, ix, iy, iz;
            DecodeEdge(edgeIndex, out axis, out ix, out iy, out iz);
            return DetectEdgeRoots(c, axis, ix, iy, iz, c.ReverseTraversal != 0);
        }

        // Independent double-precision regularized QEF solve (Gaussian elimination).
        public sealed class QefRef
        {
            public bool Present;
            public double X, Y, Z, Residual, MinEig, MaxEig;
            public int RootCount;
        }

        public static QefRef SolveCellSheet(CadcStage11Config c, int cellIndex, int sheet, Dictionary<int, List<RootRef>> cache)
        {
            int ix = cellIndex % N; int t = cellIndex / N; int iy = t % N; int iz = t / N;
            double h = 1.0 / N;
            double cx = (ix + 0.5) * h, cy = (iy + 0.5) * h, cz = (iz + 0.5) * h;
            Vector4 n4 = c.PlaneN[sheet];
            double nl = Math.Sqrt(n4.x * n4.x + n4.y * n4.y + n4.z * n4.z);
            if (nl < 1e-12) return new QefRef();
            double nx = n4.x / nl, ny = n4.y / nl, nz = n4.z / nl;
            var pts = new List<RootRef>();
            for (int e = 0; e < 12; e++)
            {
                int axis = e / 4; int k = e % 4; int b1 = k & 1; int b2 = (k >> 1) & 1;
                int nix = ix, niy = iy, niz = iz;
                if (axis == 0) { niy += b1; niz += b2; }
                else if (axis == 1) { nix += b1; niz += b2; }
                else { nix += b1; niy += b2; }
                int ei = EdgeIndex(axis, nix, niy, niz);
                List<RootRef> er;
                if (!cache.TryGetValue(ei, out er)) { er = DetectEdgeRoots(c, ei); cache[ei] = er; }
                foreach (var r in er) if (r.Sheet == sheet) pts.Add(r);
            }
            if (pts.Count == 0) return new QefRef();
            double a00 = c.Regularizer, a01 = 0, a02 = 0, a11 = c.Regularizer, a12 = 0, a22 = c.Regularizer;
            double v0 = 0, v1 = 0, v2 = 0;
            foreach (var p in pts)
            {
                double d = nx * (p.Px - cx) + ny * (p.Py - cy) + nz * (p.Pz - cz);
                a00 += nx * nx; a01 += nx * ny; a02 += nx * nz;
                a11 += ny * ny; a12 += ny * nz; a22 += nz * nz;
                v0 += nx * d; v1 += ny * d; v2 += nz * d;
            }
            // Solve A * y = v by deterministic Gaussian elimination with pivoting.
            double[,] m = { { a00, a01, a02, v0 }, { a01, a11, a12, v1 }, { a02, a12, a22, v2 } };
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                if (piv != col) for (int c2 = 0; c2 < 4; c2++) { double tmp = m[col, c2]; m[col, c2] = m[piv, c2]; m[piv, c2] = tmp; }
                double pv = m[col, col];
                for (int c3 = col; c3 < 4; c3++) m[col, c3] /= pv;
                for (int r2 = 0; r2 < 3; r2++)
                {
                    if (r2 == col) continue;
                    double f = m[r2, col];
                    for (int c4 = col; c4 < 4; c4++) m[r2, c4] -= f * m[col, c4];
                }
            }
            double x = cx + m[0, 3], y = cy + m[1, 3], z = cz + m[2, 3];
            double sumE = 0;
            foreach (var p in pts)
            {
                double dd = nx * (x - p.Px) + ny * (y - p.Py) + nz * (z - p.Pz);
                sumE += dd * dd;
            }
            return new QefRef { Present = true, X = x, Y = y, Z = z, Residual = Math.Sqrt(sumE / pts.Count), RootCount = pts.Count };
        }
    }

    public struct Vector3d
    {
        public double x, y, z;
        public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    }

    public static class CadcStage11Evidence
    {
        public static string EvidenceDir
        {
            get
            {
                string root = Path.GetDirectoryName(Application.dataPath);
                string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage11", "gpu_evidence");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string HashResult(CadcStage11Result r)
        {
            using (var sha = SHA256.Create())
            {
                var ms = new MemoryStream();
                Action<uint> U = delegate(uint v) { ms.Write(BitConverter.GetBytes(v), 0, 4); };
                U(r.RegionValid ? 1u : 0u); U(r.RejectCode); U(r.RegionFlags);
                for (int i = 0; i < 256; i++) U(r.Counters[i]);
                U((uint)r.AcceptedVertexCount); U((uint)r.AcceptedTriangleCount);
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
                return Hex(sha.ComputeHash(ms.ToArray()));
            }
        }

        public static string Hex(byte[] h)
        {
            var sb = new StringBuilder(h.Length * 2);
            foreach (byte b in h) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
        private static string F(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        public static string Write(CadcStage11Config cfg, CadcStage11Result r, string hash1, string hash2)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.AppendFormat(inv, "  \"name\": \"{0}\",\n", Esc(cfg.Name));
            sb.AppendFormat(inv, "  \"config\": {{\"kind\": \"{0}\", \"fieldKind\": {1}, \"rootK\": {2}, \"channels\": {3}, \"level\": {4}, \"regularizer\": {5}, \"eMax\": {6}, \"reverse\": {7}, \"mixedLodMode\": {8}, \"requireMesh\": {9}, \"planeD\": [{10}], \"planeN\": [",
                Esc(cfg.Kind), cfg.FieldKind, cfg.RootK, cfg.ChannelCount, cfg.Level, F(cfg.Regularizer), F(cfg.EMax), cfg.ReverseTraversal, cfg.MixedLodMode, cfg.RequireMesh,
                string.Join(", ", Array.ConvertAll(cfg.PlaneD, x => F(x))));
            for (int i = 0; i < 5; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "[{0}, {1}, {2}]", F(cfg.PlaneN[i].x), F(cfg.PlaneN[i].y), F(cfg.PlaneN[i].z));
            }
            sb.Append("], \"polyCases\": [");
            for (int i = 0; i < cfg.PolyCases.Count; i++)
            {
                var pc = cfg.PolyCases[i];
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "{{\"name\": \"{0}\", \"flags\": {1}, \"expectedValid\": {2}, \"points\": [", Esc(pc.Name), pc.Flags, pc.ExpectedValid ? "true" : "false");
                for (int k = 0; k < pc.Points.Count; k++)
                {
                    if (k > 0) sb.Append(", ");
                    sb.AppendFormat(inv, "[{0}, {1}]", F(pc.Points[k].x), F(pc.Points[k].y));
                }
                sb.Append("]}");
            }
            sb.Append("]},\n");
            sb.AppendFormat(inv, "  \"regionValid\": {0}, \"rejectCode\": {1}, \"regionFlags\": {2},\n", r.RegionValid ? "true" : "false", r.RejectCode, r.RegionFlags);
            sb.AppendFormat(inv, "  \"hash1\": \"{0}\", \"hash2\": \"{1}\",\n", hash1, hash2);
            sb.Append("  \"counters\": [");
            for (int i = 0; i < r.Counters.Length; i++) { if (i > 0) sb.Append(","); sb.Append(r.Counters[i]); }
            sb.Append("],\n");
            sb.AppendFormat(inv, "  \"acceptedMeta\": [{0}], \"drawArgs\": [{1}],\n", string.Join(", ", Array.ConvertAll(r.AcceptedMeta, x => x.ToString(inv))), string.Join(", ", Array.ConvertAll(r.DrawArgs, x => x.ToString(inv))));
            sb.AppendFormat(inv, "  \"totalWallMs\": {0}, \"dispatchCount\": {1}, \"bufferBytes\": {2},\n", F(r.TotalWallMs), r.DispatchCount, r.BufferMemoryBytes);
            sb.Append("  \"bindings\": [");
            for (int i = 0; i < r.Bindings.Count; i++)
            {
                var b = r.Bindings[i];
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "{{\"phase\": \"{0}\", \"kernel\": \"{1}\", \"groups\": {2}, \"uavCount\": {3}, \"srvCount\": {4}, \"uavs\": [{5}], \"srvs\": [{6}], \"wallMs\": {7}}}",
                    Esc(b.Phase), Esc(b.Kernel), b.Groups, b.UavCount, b.SrvCount,
                    string.Join(", ", Array.ConvertAll(b.Uavs, x => "\"" + Esc(x) + "\"")),
                    string.Join(", ", Array.ConvertAll(b.Srvs, x => "\"" + Esc(x) + "\"")), F(b.WallMs));
            }
            sb.Append("],\n  \"roots\": [");
            for (int i = 0; i < r.Roots.Count; i++)
            {
                var ri = r.Roots[i];
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "{{\"edge\": {0}, \"edgeKey\": {1}, \"status\": {2}, \"ts\": [{3}], \"sheets\": [{4}], \"ordinals\": [{5}], \"positions\": [{6}]}}",
                    ri.EdgeIndex, ri.EdgeKey, ri.Status,
                    string.Join(", ", ri.Ts.ConvertAll(x => F(x))),
                    string.Join(", ", ri.Sheets.ConvertAll(x => x.ToString(inv))),
                    string.Join(", ", ri.Ordinals.ConvertAll(x => x.ToString(inv))),
                    string.Join(", ", ri.Positions.ConvertAll(x => F(x))));
            }
            sb.Append("],\n  \"faces\": [");
            for (int f = 0; f < r.FaceContourCount.Length; f++)
            {
                int n = (int)r.FaceContourCount[f];
                if (n == 0 && r.FaceStatus[f] == 0u) continue;
                if (f > 0 && sb.Length > 0 && sb[sb.Length - 1] != '[') sb.Append(", ");
                sb.AppendFormat(inv, "{{\"face\": {0}, \"count\": {1}, \"status\": {2}, \"contours\": [", f, n, r.FaceStatus[f]);
                bool firstC = true;
                foreach (var co in r.Contours)
                {
                    if (co.FaceIndex != f) continue;
                    if (!firstC) sb.Append(", ");
                    firstC = false;
                    sb.AppendFormat(inv, "{{\"sheet\": {0}, \"rootCount\": {1}, \"keyLo\": {2}, \"keyHi\": {3}, \"rootLo\": [{4}], \"rootHi\": [{5}]}}",
                        co.Sheet, co.RootCount, co.KeyLo, co.KeyHi,
                        string.Join(", ", co.RootLo.ConvertAll(x => x.ToString(inv))),
                        string.Join(", ", co.RootHi.ConvertAll(x => x.ToString(inv))));
                }
                sb.Append("]}");
            }
            sb.Append("],\n  \"cellSheetCounts\": [");
            for (int i = 0; i < r.CellSheetCount.Length; i++) { if (i > 0) sb.Append(","); sb.Append(r.CellSheetCount[i]); }
            sb.Append("],\n  \"sheetVerts\": [");
            for (int i = 0; i < r.SheetVerts.Count; i++)
            {
                var v = r.SheetVerts[i];
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "{{\"slot\": {0}, \"cellKey\": {1}, \"sheet\": {2}, \"component\": {3}, \"status\": {4}, \"x\": {5}, \"y\": {6}, \"z\": {7}, \"residual\": {8}, \"minEig\": {9}, \"maxEig\": {10}, \"geomErr\": {11}, \"rootCount\": {12}, \"contourCount\": {13}, \"level\": {14}}}",
                    v.Slot, v.CellKey, v.Sheet, v.Component, v.Status, F(v.X), F(v.Y), F(v.Z), F(v.Residual), F(v.MinEig), F(v.MaxEig), F(v.GeomErr), v.RootCount, v.ContourCount, v.Level);
            }
            sb.Append("],\n  \"polys\": [");
            for (int i = 0; i < r.Polys.Count; i++)
            {
                var p = r.Polys[i];
                if (i > 0) sb.Append(", ");
                sb.AppendFormat(inv, "{{\"slot\": {0}, \"key\": {1}, \"sheet\": {2}, \"component\": {3}, \"level\": {4}, \"sourceEdge\": {5}, \"v\": [{6}], \"p\": [{7}]}}",
                    p.Slot, p.Key, p.Sheet, p.Component, p.Level, p.SourceEdge,
                    string.Join(", ", Array.ConvertAll(p.V, x => x.ToString(inv))),
                    string.Join(", ", Array.ConvertAll(p.P, x => F(x))));
            }
            sb.Append("],\n  \"polyTests\": [");
            for (int i = 0; i < r.TestStatus.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                int tc = (int)r.TestTriCount[i];
                var tri = new List<string>();
                for (int k = 0; k < tc * 3; k++) tri.Add(r.TestTriangles[i * 14 * 3 + k].ToString(inv));
                sb.AppendFormat(inv, "{{\"case\": {0}, \"status\": {1}, \"triCount\": {2}, \"tris\": [{3}]}}", i, r.TestStatus[i], tc, string.Join(", ", tri));
            }
            sb.Append("],\n  \"accepted\": {");
            sb.AppendFormat(inv, "\"v\": {0}, \"t\": {1}, \"pos\": [", r.AcceptedVertexCount, r.AcceptedTriangleCount);
            for (int i = 0; r.AcceptedPositions != null && i < r.AcceptedPositions.Length; i++) { if (i > 0) sb.Append(","); sb.Append(F(r.AcceptedPositions[i])); }
            sb.Append("], \"idx\": [");
            for (int i = 0; r.AcceptedIndices != null && i < r.AcceptedIndices.Length; i++) { if (i > 0) sb.Append(","); sb.Append(r.AcceptedIndices[i]); }
            sb.Append("], \"prov\": [");
            for (int i = 0; r.AcceptedProv != null && i < r.AcceptedProv.Length; i++) { if (i > 0) sb.Append(","); sb.Append(r.AcceptedProv[i]); }
            sb.Append("], \"rootKeys\": [");
            for (int i = 0; r.AcceptedRootKeys != null && i < r.AcceptedRootKeys.Length; i++) { if (i > 0) sb.Append(","); sb.Append(r.AcceptedRootKeys[i]); }
            sb.Append("]}\n}\n");
            string path = Path.Combine(EvidenceDir, cfg.Name + ".json");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }
    }
}
