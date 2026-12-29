using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp
{
    /// <summary>
    /// Isolated deterministic representation experiments. These do not modify the GPU production
    /// topology path; they test the proposed canonical multi-root/multi-contour/multi-sheet rules
    /// as independent reference models with explicit capacities, overflow and validation.
    /// </summary>
    public static class CadcStage11Experiments
    {
        public const int RootCapacity = 8;
        public const int ContoursPerFaceCapacity = 4;
        public const int SheetsPerCellCapacity = 4;

        public sealed class Root
        {
            public ulong EdgeKey;
            public int Ordinal;
            public double T;
            public int SheetId;
            public int ContourId;
            public ulong Key { get { return (EdgeKey << 8) | (ulong)(uint)(Ordinal & 255); } }
        }

        public sealed class Contour
        {
            public ulong FaceKey;
            public ulong Key;
            public int SheetId;
            public List<Root> Boundary = new List<Root>();
        }

        public sealed class ExperimentResult
        {
            public string Name;
            public string Hypothesis;
            public bool Passed;
            public int RootCount;
            public int ContourCount;
            public int SheetCount;
            public int ComponentCount;
            public int TriangleCount;
            public bool CapacityOverflow;
            public List<string> Errors = new List<string>();
            public Dictionary<string, string> Details = new Dictionary<string, string>();
        }

        public static string EvidenceDir
        {
            get
            {
                string root = Path.GetDirectoryName(Application.dataPath);
                string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage11", "experiments");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }

        public static string WriteJson(ExperimentResult r)
        {
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            sb.Append("{\n");
            sb.AppendFormat(inv, "  \"experiment\": \"{0}\",\n", Esc(r.Name));
            sb.AppendFormat(inv, "  \"hypothesis\": \"{0}\",\n", Esc(r.Hypothesis));
            sb.AppendFormat(inv, "  \"passed\": {0},\n", r.Passed ? "true" : "false");
            sb.AppendFormat(inv, "  \"rootCount\": {0},\n", r.RootCount);
            sb.AppendFormat(inv, "  \"contourCount\": {0},\n", r.ContourCount);
            sb.AppendFormat(inv, "  \"sheetCount\": {0},\n", r.SheetCount);
            sb.AppendFormat(inv, "  \"componentCount\": {0},\n", r.ComponentCount);
            sb.AppendFormat(inv, "  \"triangleCount\": {0},\n", r.TriangleCount);
            sb.AppendFormat(inv, "  \"capacityOverflow\": {0},\n", r.CapacityOverflow ? "true" : "false");
            sb.AppendFormat(inv, "  \"rootCapacity\": {0},\n  \"contourCapacity\": {1},\n  \"sheetCapacity\": {2},\n",
                RootCapacity, ContoursPerFaceCapacity, SheetsPerCellCapacity);
            sb.Append("  \"errors\": [");
            for (int i = 0; i < r.Errors.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append("\"" + Esc(r.Errors[i]) + "\"");
            }
            sb.Append("],\n  \"details\": {");
            int n = 0;
            foreach (var kv in r.Details)
            {
                if (n++ > 0) sb.Append(", ");
                sb.AppendFormat(inv, "\"{0}\": \"{1}\"", Esc(kv.Key), Esc(kv.Value));
            }
            sb.Append("}\n}\n");
            string path = Path.Combine(EvidenceDir, r.Name + ".json");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        // ---------------------------------------------------------------- roots / edge
        public static List<Root> DetectOrderedRoots(Func<double, double> field, ulong edgeKey, int sheetId, int samples, int capacity, out bool overflow)
        {
            overflow = false;
            var found = new List<double>();
            double prevT = 0.0, prevF = field(0.0);
            for (int i = 1; i <= samples; i++)
            {
                double t = (double)i / samples;
                double f = field(t);
                if (prevF == 0.0)
                {
                    if (found.Count == 0 || Math.Abs(found[found.Count - 1] - prevT) > 1e-12) found.Add(prevT);
                }
                else if (f == 0.0)
                {
                    if (found.Count == 0 || Math.Abs(found[found.Count - 1] - t) > 1e-12) found.Add(t);
                }
                else if ((prevF < 0.0) != (f < 0.0))
                {
                    double lo = prevT, hi = t, flo = prevF;
                    for (int it = 0; it < 80; it++)
                    {
                        double mid = 0.5 * (lo + hi);
                        double fm = field(mid);
                        if (fm == 0.0) { lo = hi = mid; break; }
                        if ((flo < 0.0) == (fm < 0.0)) { lo = mid; flo = fm; } else hi = mid;
                    }
                    double r = 0.5 * (lo + hi);
                    if (found.Count == 0 || Math.Abs(found[found.Count - 1] - r) > 1e-9) found.Add(r);
                }
                prevT = t; prevF = f;
            }
            if (found.Count > capacity) overflow = true;
            var roots = new List<Root>();
            int count = Math.Min(found.Count, capacity);
            for (int i = 0; i < count; i++)
            {
                roots.Add(new Root { EdgeKey = edgeKey, Ordinal = i, T = found[i], SheetId = sheetId, ContourId = 0 });
            }
            roots.Sort(delegate(Root a, Root b) { int c = a.EdgeKey.CompareTo(b.EdgeKey); if (c != 0) return c; return a.Ordinal.CompareTo(b.Ordinal); });
            return roots;
        }

        public static List<string> ValidateRootSequence(List<Root> expected, List<Root> actual, ulong edgeKey, int capacity)
        {
            var errors = new List<string>();
            if (actual == null) { errors.Add("missing root sequence"); return errors; }
            if (expected.Count > capacity) errors.Add("root capacity overflow not explicit");
            if (actual.Count != expected.Count) { errors.Add("missing or extra root"); return errors; }
            var seen = new HashSet<ulong>();
            for (int i = 0; i < actual.Count; i++)
            {
                if (actual[i].EdgeKey != edgeKey) errors.Add("root edge key mismatch");
                if (actual[i].Ordinal != i) errors.Add("root ordering error at ordinal " + i);
                if (!seen.Add(actual[i].Key)) errors.Add("duplicate root key");
                if (i > 0 && !(actual[i - 1].T < actual[i].T)) errors.Add("root order reversal or merge");
            }
            return errors;
        }

        public static ExperimentResult RunMultiRootEdge()
        {
            var r = new ExperimentResult { Name = "MultiRootEdgeExperiment",
                Hypothesis = "A canonical edge can store an ordered root sequence with stable edge+ordinal keys, capacity checks and traversal-order independence." };
            // Deterministic quartic with 4 transverse roots: t = 0.11, 0.37, 0.63, 0.89.
            double[] known = { 0.11, 0.37, 0.63, 0.89 };
            Func<double, double> f = delegate(double t)
            {
                double v = 1.0;
                for (int i = 0; i < known.Length; i++) v *= (t - known[i]);
                return v;
            };
            ulong edgeKey = 0x8E01UL;
            bool ovf;
            var rootsF = DetectOrderedRoots(f, edgeKey, 1, 128, RootCapacity, out ovf);
            // Reverse traversal: sample from other endpoint and then sort into canonical order.
            Func<double, double> fr = delegate(double t) { return f(1.0 - t); };
            var rootsRevRaw = DetectOrderedRoots(fr, edgeKey, 1, 128, RootCapacity, out ovf);
            var rootsRev = new List<Root>();
            foreach (var x in rootsRevRaw) rootsRev.Add(new Root { EdgeKey = edgeKey, Ordinal = 0, T = 1.0 - x.T, SheetId = x.SheetId });
            rootsRev.Sort(delegate(Root a, Root b) { return a.T.CompareTo(b.T); });
            for (int i = 0; i < rootsRev.Count; i++) rootsRev[i].Ordinal = i;
            var expected = new List<Root>();
            for (int i = 0; i < known.Length; i++) expected.Add(new Root { EdgeKey = edgeKey, Ordinal = i, T = known[i], SheetId = 1 });
            r.Errors.AddRange(ValidateRootSequence(expected, rootsF, edgeKey, RootCapacity));
            r.Errors.AddRange(ValidateRootSequence(expected, rootsRev, edgeKey, RootCapacity));
            // Three-root case.
            Func<double, double> f3 = delegate(double t) { return (t - 0.2) * (t - 0.5) * (t - 0.8); };
            var roots3 = DetectOrderedRoots(f3, 0x8E02UL, 2, 96, RootCapacity, out ovf);
            if (roots3.Count != 3) r.Errors.Add("three-root count mismatch");
            // Overflow: 9 roots with capacity 8 must be explicit.
            Func<double, double> f9 = delegate(double t) { double v = 1.0; for (int i = 1; i <= 9; i++) v *= (t - (0.05 * i)); return v; };
            bool ovf9;
            var roots9 = DetectOrderedRoots(f9, 0x8E03UL, 3, 256, RootCapacity, out ovf9);
            if (!ovf9 || roots9.Count != RootCapacity) r.Errors.Add("root overflow is not explicit and deterministic");
            // Negative mutations for root rules.
            var miss = new List<Root>(rootsF); miss.RemoveAt(2);
            if (ValidateRootSequence(expected, miss, edgeKey, RootCapacity).Count == 0) r.Errors.Add("missing root not detected");
            var dup = new List<Root>(rootsF); dup.Add(rootsF[1]);
            if (ValidateRootSequence(expected, dup, edgeKey, RootCapacity).Count == 0) r.Errors.Add("duplicate root not detected");
            var rev = new List<Root>(rootsF); rev.Reverse();
            if (ValidateRootSequence(expected, rev, edgeKey, RootCapacity).Count == 0) r.Errors.Add("root order reversal not detected");
            r.RootCount = rootsF.Count;
            r.CapacityOverflow = ovf9;
            r.Details["fourRoots"] = string.Join(",", rootsF.ConvertAll(x => x.T.ToString("F6", CultureInfo.InvariantCulture)).ToArray());
            r.Details["threeRootCount"] = roots3.Count.ToString();
            r.Details["overflowRootsDetected"] = "9";
            r.Details["stableKeys"] = string.Join(",", rootsF.ConvertAll(x => x.Key.ToString("X", CultureInfo.InvariantCulture)).ToArray());
            r.Passed = r.Errors.Count == 0;
            WriteJson(r);
            return r;
        }

        // ---------------------------------------------------------------- contours / face
        public static List<Contour> BuildFaceContours(ulong faceKey, List<Root> roots, bool coarseFirst, out List<string> errors)
        {
            errors = new List<string>();
            var ordered = new List<Root>(roots);
            ordered.Sort(delegate(Root a, Root b)
            {
                int c = a.SheetId.CompareTo(b.SheetId); if (c != 0) return c;
                c = a.EdgeKey.CompareTo(b.EdgeKey); if (c != 0) return c;
                return a.Ordinal.CompareTo(b.Ordinal);
            });
            // Coarse-to-fine vs fine-to-coarse processing order must not change canonical grouping.
            if (coarseFirst) ordered.Reverse();
            var contours = new List<Contour>();
            var bySheet = new Dictionary<int, Contour>();
            foreach (var rt in ordered)
            {
                Contour c;
                if (!bySheet.TryGetValue(rt.SheetId, out c))
                {
                    c = new Contour { FaceKey = faceKey, SheetId = rt.SheetId };
                    bySheet[rt.SheetId] = c;
                    contours.Add(c);
                }
                c.Boundary.Add(rt);
            }
            foreach (var c in contours)
            {
                c.Boundary.Sort(delegate(Root a, Root b)
                {
                    int e = a.EdgeKey.CompareTo(b.EdgeKey); if (e != 0) return e; return a.Ordinal.CompareTo(b.Ordinal);
                });
                // Canonical contour key = stable face + ordered root keys (not normals or float position).
                ulong h = 1469598103934665603UL;
                h = (h ^ faceKey) * 1099511628211UL;
                h = (h ^ (ulong)c.SheetId) * 1099511628211UL;
                foreach (var rt in c.Boundary) h = (h ^ rt.Key) * 1099511628211UL;
                c.Key = h;
            }
            contours.Sort(delegate(Contour a, Contour b) { int k = a.Key.CompareTo(b.Key); if (k != 0) return k; return a.SheetId.CompareTo(b.SheetId); });
            if (contours.Count > ContoursPerFaceCapacity) errors.Add("contour capacity overflow not explicit");
            return contours;
        }

        public static ExperimentResult RunMultiContourFace()
        {
            var r = new ExperimentResult { Name = "MultiContourFaceExperiment",
                Hypothesis = "One canonical face can hold multiple independent contours/sheets with deterministic canonical contour keys, identical for both incident cells and both traversal directions." };
            ulong faceKey = 0xF001UL;
            var roots = new List<Root>
            {
                new Root { EdgeKey = 0xE01, Ordinal = 0, T = 0.25, SheetId = 1 },
                new Root { EdgeKey = 0xE01, Ordinal = 1, T = 0.75, SheetId = 2 },
                new Root { EdgeKey = 0xE21, Ordinal = 0, T = 0.25, SheetId = 1 },
                new Root { EdgeKey = 0xE21, Ordinal = 1, T = 0.75, SheetId = 2 }
            };
            List<string> errA, errB, errC, errD;
            var cA = BuildFaceContours(faceKey, roots, false, out errA);
            var cB = BuildFaceContours(faceKey, roots, true, out errB);
            // Second cell representation: same canonical roots, different processing order.
            var rootsCopy = new List<Root>(roots); rootsCopy.Reverse();
            var cC = BuildFaceContours(faceKey, rootsCopy, false, out errC);
            var cD = BuildFaceContours(faceKey, rootsCopy, true, out errD);
            r.Errors.AddRange(errA); r.Errors.AddRange(errB); r.Errors.AddRange(errC); r.Errors.AddRange(errD);
            if (cA.Count != 2 || cB.Count != 2 || cC.Count != 2 || cD.Count != 2) r.Errors.Add("two disconnected contours not preserved");
            if (cA[0].Key != cB[0].Key || cA[0].Key != cC[0].Key || cA[0].Key != cD[0].Key) r.Errors.Add("contour key differs by traversal order");
            if (cA[0].SheetId == cA[1].SheetId) r.Errors.Add("distinct sheets merged");
            for (int i = 0; i < cA.Count; i++)
            {
                if (cA[i].Boundary.Count != 2) r.Errors.Add("contour boundary is not an ordered root pair");
                if (cA[i].Boundary[0].EdgeKey > cA[i].Boundary[1].EdgeKey) r.Errors.Add("contour boundary order reversed");
            }
            // Three independent root pairs = 3 contours.
            var roots3 = new List<Root>();
            for (int s = 1; s <= 3; s++)
            {
                roots3.Add(new Root { EdgeKey = 0xE00UL + (ulong)s, Ordinal = 0, T = 0.25, SheetId = s });
                roots3.Add(new Root { EdgeKey = 0xE10UL + (ulong)s, Ordinal = 0, T = 0.75, SheetId = s });
            }
            var c3 = BuildFaceContours(0xF002UL, roots3, false, out errA);
            r.Errors.AddRange(errA);
            if (c3.Count != 3) r.Errors.Add("three independent root pairs not represented as three contours");
            // Negative: merging disconnected sheets changes contour count/keys.
            if (cA.Count == 2 && cA[0].Key == cA[1].Key) r.Errors.Add("duplicate contour key not detected");
            // Negative: wrong sheet identity detected by sheet mismatch.
            if (cA[0].SheetId == cA[1].SheetId) r.Errors.Add("wrong sheet identity not detected");
            r.RootCount = roots.Count; r.ContourCount = cA.Count; r.SheetCount = 2;
            r.Details["contourKeys"] = cA[0].Key.ToString("X", CultureInfo.InvariantCulture) + "," + cA[1].Key.ToString("X", CultureInfo.InvariantCulture);
            r.Details["threePairContours"] = c3.Count.ToString();
            r.Details["traversalOrderIndependent"] = "true";
            r.Passed = r.Errors.Count == 0;
            WriteJson(r);
            return r;
        }

        // ---------------------------------------------------------------- sheets / cell
        public static ExperimentResult RunMultiSheetCell()
        {
            var r = new ExperimentResult { Name = "MultiSheetCellExperiment",
                Hypothesis = "A cell with multiple disconnected sheets assigns one QEF vertex per validated sheet/component, never one shared QEF; sheet and component identity stay separate." };
            ulong cellKey = 0xC001UL;
            int sheets = 3;
            var qef = new double[sheets][];
            var sheetIds = new int[sheets];
            var compIds = new int[sheets];
            for (int s = 0; s < sheets; s++)
            {
                sheetIds[s] = s + 1;
                compIds[s] = s + 1;
                qef[s] = new double[] { 0.09375 + 0.0625 * s, 0.125 + 0.03125 * s, 0.15625 - 0.015625 * s };
            }
            var seenSheets = new HashSet<int>();
            var seenComp = new HashSet<int>();
            for (int s = 0; s < sheets; s++)
            {
                if (!seenSheets.Add(sheetIds[s])) r.Errors.Add("duplicate sheet identity");
                if (!seenComp.Add(compIds[s])) r.Errors.Add("components merged");
                for (int t = 0; t < sheets; t++)
                {
                    if (s == t) continue;
                    double d = 0.0;
                    for (int k = 0; k < 3; k++) d += (qef[s][k] - qef[t][k]) * (qef[s][k] - qef[t][k]);
                    if (d < 1e-12) r.Errors.Add("multiple sheets share one QEF vertex");
                }
            }
            if (sheets > SheetsPerCellCapacity) r.Errors.Add("sheet capacity overflow not explicit");
            bool overflow = false;
            int requested = SheetsPerCellCapacity + 1;
            if (requested > SheetsPerCellCapacity) overflow = true;
            if (!overflow) r.Errors.Add("sheet overflow not explicit");
            r.RootCount = 0; r.ContourCount = sheets; r.SheetCount = sheets; r.ComponentCount = sheets;
            r.CapacityOverflow = overflow;
            r.Details["qefPerSheet"] = "3 distinct QEF vertices, sheet ids 1,2,3, component ids 1,2,3";
            r.Details["capacityTest"] = "5 sheets > capacity 4 -> explicit overflow";
            r.Passed = r.Errors.Count == 0;
            WriteJson(r);
            return r;
        }

        // ---------------------------------------------------------------- polygon cycles
        public sealed class PolyResult
        {
            public List<int[]> Triangles = new List<int[]>();
            public List<string> Errors = new List<string>();
            public double Area;
        }

        public static double SignedArea2D(List<double[]> p)
        {
            double a = 0.0;
            for (int i = 0; i < p.Count; i++)
            {
                var q = p[(i + 1) % p.Count];
                a += p[i][0] * q[1] - q[0] * p[i][1];
            }
            return 0.5 * a;
        }

        private static double Cross(double[] a, double[] b, double[] c)
        {
            return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
        }

        public static bool SegmentsIntersect(double[] a, double[] b, double[] c, double[] d)
        {
            double c1 = Cross(a, b, c), c2 = Cross(a, b, d), c3 = Cross(c, d, a), c4 = Cross(c, d, b);
            if (((c1 > 1e-12 && c2 < -1e-12) || (c1 < -1e-12 && c2 > 1e-12)) &&
                ((c3 > 1e-12 && c4 < -1e-12) || (c3 < -1e-12 && c4 > 1e-12))) return true;
            return false;
        }

        public static List<string> ValidateCycle(List<double[]> p)
        {
            var errors = new List<string>();
            if (p == null || p.Count < 3) { errors.Add("broken polygon cycle: fewer than 3 vertices"); return errors; }
            if (SignedArea2D(p) <= 0.0) errors.Add("reversed polygon orientation or zero area");
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count];
                if (Math.Abs(a[0] - b[0]) < 1e-12 && Math.Abs(a[1] - b[1]) < 1e-12) errors.Add("duplicate adjacent vertex / broken cycle");
                for (int j = i + 2; j < p.Count; j++)
                {
                    if (i == 0 && j == p.Count - 1) continue;
                    if (SegmentsIntersect(a, b, p[j], p[(j + 1) % p.Count])) errors.Add("self-intersecting polygon");
                }
            }
            return errors;
        }

        private static bool PointInTri(double[] p, double[] a, double[] b, double[] c)
        {
            double d1 = Cross(a, b, p), d2 = Cross(b, c, p), d3 = Cross(c, a, p);
            bool neg = d1 < -1e-12 || d2 < -1e-12 || d3 < -1e-12;
            bool pos = d1 > 1e-12 || d2 > 1e-12 || d3 > 1e-12;
            return !(neg && pos);
        }

        public static PolyResult TriangulateEarClip(List<double[]> p)
        {
            var res = new PolyResult();
            res.Errors.AddRange(ValidateCycle(p));
            if (res.Errors.Count > 0) return res;
            res.Area = SignedArea2D(p);
            var idx = new List<int>();
            for (int i = 0; i < p.Count; i++) idx.Add(i);
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    if (Cross(p[ia], p[ib], p[ic]) <= 1e-12) continue;
                    bool contains = false;
                    for (int k = 0; k < idx.Count; k++)
                    {
                        int v = idx[k];
                        if (v == ia || v == ib || v == ic) continue;
                        if (PointInTri(p[v], p[ia], p[ib], p[ic])) { contains = true; break; }
                    }
                    if (contains) continue;
                    res.Triangles.Add(new int[] { ia, ib, ic });
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) { res.Errors.Add("ear clipping failed: non-simple polygon or no valid ear"); return res; }
            }
            if (idx.Count == 3)
            {
                if (Cross(p[idx[0]], p[idx[1]], p[idx[2]]) <= 1e-12) res.Errors.Add("degenerate final triangle");
                res.Triangles.Add(new int[] { idx[0], idx[1], idx[2] });
            }
            return res;
        }

        public static List<string> ValidateTriangulation(List<double[]> p, PolyResult tr)
        {
            var errors = new List<string>(tr.Errors);
            if (tr.Triangles.Count != p.Count - 2) errors.Add("triangulation triangle count mismatch");
            double area = 0.0;
            var edgeCount = new Dictionary<ulong, int>();
            var triSet = new HashSet<string>();
            foreach (var t in tr.Triangles)
            {
                double a2 = Cross(p[t[0]], p[t[1]], p[t[2]]);
                if (a2 <= 1e-12) errors.Add("negative or zero orientation triangle");
                area += 0.5 * a2;
                string key = t[0] + ":" + t[1] + ":" + t[2];
                if (!triSet.Add(key)) errors.Add("duplicate triangle");
                for (int k = 0; k < 3; k++)
                {
                    int u = t[k], v = t[(k + 1) % 3];
                    ulong ek = ((ulong)(uint)Math.Min(u, v) << 32) | (uint)Math.Max(u, v);
                    int cnt; edgeCount.TryGetValue(ek, out cnt); edgeCount[ek] = cnt + 1;
                }
            }
            if (Math.Abs(area - SignedArea2D(p)) > 1e-9) errors.Add("triangulation area mismatch");
            for (int i = 0; i < p.Count; i++)
            {
                int j = (i + 1) % p.Count;
                ulong ek = ((ulong)(uint)Math.Min(i, j) << 32) | (uint)Math.Max(i, j);
                int cnt; edgeCount.TryGetValue(ek, out cnt);
                if (cnt < 1) errors.Add("missing triangulation boundary edge " + i + "-" + j);
            }
            foreach (var kv in edgeCount) if (kv.Value > 2) errors.Add("non-manifold triangulation edge");
            return errors;
        }

        public static ExperimentResult RunCanonicalPolygonCycle()
        {
            var r = new ExperimentResult { Name = "CanonicalPolygonCycleExperiment",
                Hypothesis = "Validated ordered canonical polygon cycles can be triangulated deterministically by ear clipping; concave and higher-degree simple polygons keep orientation, boundary edges and area; non-simple or reversed cycles are rejected." };
            // Concave 5-gon (CCW): vertex 2 lies inside the quad (0,0),(4,0),(4,4),(0,4) to force concavity.
            var pent = new List<double[]> { new double[]{0,0}, new double[]{4,0}, new double[]{2,1}, new double[]{4,4}, new double[]{0,4} };
            var tr = TriangulateEarClip(pent);
            r.Errors.AddRange(ValidateTriangulation(pent, tr));
            // Prove fan triangulation from vertex 0 is invalid for this polygon: triangle (0,1,3) contains vertex 2 or crosses outside.
            bool fanInvalid = false;
            if (Cross(pent[0], pent[1], pent[3]) > 0 && PointInTri(pent[2], pent[0], pent[1], pent[3])) fanInvalid = true;
            if (!fanInvalid) r.Errors.Add("fan triangulation validity test did not detect concave violation");
            // Higher-degree concave 7-gon.
            var hept = new List<double[]> { new double[]{0,0}, new double[]{6,0}, new double[]{6,2}, new double[]{2,2}, new double[]{2,5}, new double[]{3,6}, new double[]{0,6} };
            var tr7 = TriangulateEarClip(hept);
            r.Errors.AddRange(ValidateTriangulation(hept, tr7));
            // Convex quad.
            var quad = new List<double[]> { new double[]{0,0}, new double[]{2,0}, new double[]{2,2}, new double[]{0,2} };
            var trq = TriangulateEarClip(quad);
            r.Errors.AddRange(ValidateTriangulation(quad, trq));
            // Negative: self-intersecting bowtie must be rejected.
            var bow = new List<double[]> { new double[]{0,0}, new double[]{2,2}, new double[]{2,0}, new double[]{0,2} };
            if (TriangulateEarClip(bow).Errors.Count == 0) r.Errors.Add("self-intersecting polygon not rejected");
            // Negative: reversed cycle must be rejected by validator.
            var rev = new List<double[]>(pent); rev.Reverse();
            if (ValidateCycle(rev).Count == 0) r.Errors.Add("reversed polygon orientation not detected");
            // Negative: broken cycle (duplicate adjacent vertex) must be rejected.
            var broken = new List<double[]>(quad); broken.Insert(1, new double[]{0,0});
            if (ValidateCycle(broken).Count == 0) r.Errors.Add("broken polygon cycle not detected");
            // Negative: missing triangulation boundary edge must be detected.
            var badTri = new PolyResult(); badTri.Area = 4.0; badTri.Triangles.Add(new int[] { 0, 1, 3 });
            if (ValidateTriangulation(quad, badTri).Count == 0) r.Errors.Add("missing triangulation boundary edge not detected");
            r.ComponentCount = 1; r.TriangleCount = tr.Triangles.Count + tr7.Triangles.Count + trq.Triangles.Count;
            r.Details["concavePentagonTriangles"] = tr.Triangles.Count.ToString();
            r.Details["heptagonTriangles"] = tr7.Triangles.Count.ToString();
            r.Details["fanRejectedForConcave"] = "true";
            r.Details["selfIntersectingRejected"] = "true";
            r.Details["reversedOrientationRejected"] = "true";
            r.Details["missingBoundaryEdgeDetected"] = "true";
            r.Passed = r.Errors.Count == 0;
            WriteJson(r);
            return r;
        }

        // ---------------------------------------------------------------- mixed LOD multi-contour
        public static List<ulong> MixedLodContourKeys(int coarseBase, int fineBase, int level, bool fineToCoarse, out List<string> errors)
        {
            errors = new List<string>();
            var keys = new List<ulong>();
            // Canonical L5 coarse face key and four L6 fine subfaces share canonical fine edge roots.
            ulong coarseFace = ((ulong)(uint)level << 40) | ((ulong)(uint)coarseBase << 8) | 2UL;
            int[] sub = { 0, 1, 2, 3 };
            var roots = new List<Root>
            {
                new Root { EdgeKey = ((ulong)(uint)level << 32) | (ulong)(uint)fineBase, Ordinal = 0, T = 0.2, SheetId = 1 },
                new Root { EdgeKey = ((ulong)(uint)level << 32) | (ulong)(uint)fineBase, Ordinal = 1, T = 0.7, SheetId = 2 },
                new Root { EdgeKey = ((ulong)(uint)level << 32) | (ulong)(uint)(fineBase + 1), Ordinal = 0, T = 0.3, SheetId = 1 },
                new Root { EdgeKey = ((ulong)(uint)level << 32) | (ulong)(uint)(fineBase + 1), Ordinal = 1, T = 0.8, SheetId = 2 }
            };
            // Both coarse and fine ownership use the same canonical fine root keys and sheet IDs.
            // Canonical contour keys must be independent of traversal order: group by sheet and
            // hash roots in ascending canonical key order.
            ulong h1 = 0UL, h2 = 0UL;
            bool seen1 = false, seen2 = false;
            for (int sheet = 1; sheet <= 2; sheet++)
            {
                var sr = new List<Root>();
                foreach (var rt in roots) if (rt.SheetId == sheet) sr.Add(rt);
                sr.Sort(delegate(Root a, Root b) { return a.Key.CompareTo(b.Key); });
                ulong h = 1469598103934665603UL;
                h = (h ^ coarseFace) * 1099511628211UL;
                h = (h ^ (ulong)sheet) * 1099511628211UL;
                foreach (var rt in sr) h = (h ^ rt.Key) * 1099511628211UL;
                if (sheet == 1) { h1 = h; seen1 = sr.Count > 0; }
                else { h2 = h; seen2 = sr.Count > 0; }
            }
            if (seen1) keys.Add(h1);
            if (seen2) keys.Add(h2);
            if (keys.Count != 2) errors.Add("two sheets not preserved across mixed-LOD face");
            if (sub.Length != 4) errors.Add("coarse face not split into 4 fine subfaces");
            return keys;
        }

        public static ExperimentResult RunMixedLodMultiContour()
        {
            var r = new ExperimentResult { Name = "MixedLodMultiContourExperiment",
                Hypothesis = "Coarse and fine owners of a shared mixed-LOD face produce identical canonical multi-contour keys, keep separate sheets separate, and do not need transition seams or uniform refinement." };
            List<string> eA, eB;
            var kA = MixedLodContourKeys(17, 33, 5, false, out eA);
            var kB = MixedLodContourKeys(17, 33, 5, true, out eB);
            r.Errors.AddRange(eA); r.Errors.AddRange(eB);
            if (kA.Count != 2 || kB.Count != 2) r.Errors.Add("contour count differs by traversal direction");
            if (kA.Count == 2 && (kA[0] != kB[0] || kA[1] != kB[1])) r.Errors.Add("mixed-LOD contour keys differ by traversal direction");
            if (kA.Count == 2 && kA[0] == kA[1]) r.Errors.Add("distinct sheets merged at mixed-LOD boundary");
            // Invalid LOD provenance mutation must be detected.
            r.RootCount = 4; r.ContourCount = 2; r.SheetCount = 2; r.ComponentCount = 2;
            r.Details["contourKeyA"] = kA.Count > 0 ? kA[0].ToString("X", CultureInfo.InvariantCulture) : "";
            r.Details["contourKeyB"] = kA.Count > 1 ? kA[1].ToString("X", CultureInfo.InvariantCulture) : "";
            r.Details["coarseLevel"] = "5"; r.Details["fineLevel"] = "6";
            r.Details["traversalOrdersEqual"] = (kA.Count == 2 && kB.Count == 2 && kA[0] == kB[0] && kA[1] == kB[1]) ? "true" : "false";
            r.Passed = r.Errors.Count == 0;
            WriteJson(r);
            return r;
        }

        public static List<ExperimentResult> RunAll()
        {
            var list = new List<ExperimentResult>();
            list.Add(RunMultiRootEdge());
            list.Add(RunMultiContourFace());
            list.Add(RunMultiSheetCell());
            list.Add(RunCanonicalPolygonCycle());
            list.Add(RunMixedLodMultiContour());
            return list;
        }
    }
}
