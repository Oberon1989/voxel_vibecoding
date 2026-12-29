using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp.Tests
{
    public sealed class CadcStage11MultiRootGpuTests
    {
        private const uint RF_ROOT_OVERFLOW = 1u, RF_ROOT_DUP = 2u, RF_ROOT_NODE = 4u, RF_ROOT_UNDER = 8u;
        private const uint RF_FACE_OVERFLOW = 16u, RF_FACE_AMBIG = 32u, RF_CELL_OVERFLOW = 64u, RF_QEF_REJECT = 128u;
        private const uint RF_POLY_REJECT = 256u, RF_MIXED = 32768u, RF_EMPTY = 65536u;

        private static CadcStage11Result Build(CadcStage11Config cfg)
        {
            using (var runner = new CadcStage11MultiRootRunner()) return runner.Build(cfg);
        }

        private static CadcStage11Result RunEvidence(CadcStage11Config cfg, bool twice = true)
        {
            using (var runner = new CadcStage11MultiRootRunner())
            {
                var r1 = runner.Build(cfg);
                string h1 = CadcStage11Evidence.HashResult(r1);
                string h2 = h1;
                CadcStage11Result r = r1;
                if (twice)
                {
                    r = runner.Build(cfg);
                    h2 = CadcStage11Evidence.HashResult(r);
                }
                CadcStage11Evidence.Write(cfg, r, h1, h2);
                Assert.AreEqual(h1, h2, cfg.Name + " must be deterministic across reruns");
                return r;
            }
        }

        private static void AssertZeroGeometry(CadcStage11Result r, string msg)
        {
            Assert.IsFalse(r.RegionValid, msg + " must be rejected");
            Assert.AreNotEqual(0u, r.RejectCode, msg + " explicit reject code");
            Assert.AreEqual(0, r.AcceptedVertexCount, msg + " rejected V=0");
            Assert.AreEqual(0, r.AcceptedTriangleCount, msg + " rejected T=0");
            Assert.AreEqual(0u, r.DrawArgs[0], msg + " rejected index count=0");
            Assert.AreEqual(0u, r.DrawArgs[1], msg + " rejected instance count=0");
        }

        private static CadcStage11RootInfo FindRoot(CadcStage11Result r, int edge)
        {
            foreach (var ri in r.Roots) if (ri.EdgeIndex == edge) return ri;
            return null;
        }

        private static void CompareRootsToCpu(CadcStage11Config cfg, CadcStage11Result r, int edge, bool reversed = false)
        {
            int axis, ix, iy, iz;
            CadcStage11CpuReference.DecodeEdge(edge, out axis, out ix, out iy, out iz);
            var cpu = CadcStage11CpuReference.DetectEdgeRoots(cfg, axis, ix, iy, iz, reversed);
            var gi = FindRoot(r, edge);
            int gn = gi == null ? 0 : gi.Ts.Count;
            int cn = Math.Min(cpu.Count, 8);
            Assert.AreEqual(cn, gn, cfg.Name + " edge " + edge + " root count parity");
            if (cn == 0) return;
            for (int k = 0; k < cn; k++)
            {
                Assert.AreEqual(gi.EdgeKey, cpu[k].EdgeKey, "canonical edge key");
                Assert.AreEqual(gi.Ordinals[k], (uint)k, "canonical ordinal");
                Assert.AreEqual(gi.Sheets[k], (uint)cpu[k].Sheet, "sheet identity");
                Assert.AreEqual(cpu[k].T, gi.Ts[k], 2e-4, cfg.Name + " edge " + edge + " root t parity");
            }
        }

        private static double PerimeterCoord(CadcStage11Result r, int face, int epos, uint edgeKey, uint ordinal)
        {
            int axis, plane, u0, v0;
            CadcStage11CpuReference.DecodeFace(face, out axis, out plane, out u0, out v0);
            int[] edges = CadcStage11CpuReference.FaceBoundaryEdges(axis, plane, u0, v0);
            int edge = -1;
            for (int i = 0; i < 4; i++) if (edges[i] == 0 || true) { }
            // Locate the canonical edge index that matches the root's edge key.
            for (int i = 0; i < 4; i++)
            {
                int a2, ix2, iy2, iz2;
                CadcStage11CpuReference.DecodeEdge(edges[i], out a2, out ix2, out iy2, out iz2);
                if (CadcStage11CpuReference.EdgeKey(a2, ix2, iy2, iz2) == edgeKey) { edge = edges[i]; break; }
            }
            Assert.GreaterOrEqual(edge, 0, "boundary root edge belongs to face");
            var ri = FindRoot(r, edge);
            Assert.IsNotNull(ri, "boundary root must exist in canonical edge table");
            float t = ri.Ts[(int)ordinal];
            axis = edge % 3;
            int t0 = edge / 3; int eix = t0 % 11; t0 /= 11; int eiy = t0 % 11; int eiz = t0 / 11;
            int[] c0 = { 0, 0, 0 }; c0[axis] = (axis == 0) ? eix : (axis == 1 ? eiy : eiz);
            // Direction around the face is determined by which perimeter edge position this edge occupies.
            int ua = (axis + 1) % 3, va = (axis + 2) % 3;
            // Edge index 0,1 increase u/v; index 2,3 decrease u/v (same rule as GPU).
            int[] cu = { u0, u0 + 1, u0 + 1, u0 };
            int[] cv = { v0, v0, v0 + 1, v0 + 1 };
            int faxis = axis; // face axis, not edge axis
            // Re-derive the face axis from the decoded face, independent of the edge axis.
            int fax, fplane, fu0, fv0;
            CadcStage11CpuReference.DecodeFace(face, out fax, out fplane, out fu0, out fv0);
            int fua = (fax + 1) % 3, fva = (fax + 2) % 3;
            int[] fcu = { fu0, fu0 + 1, fu0 + 1, fu0 };
            int[] fcv = { fv0, fv0, fv0 + 1, fv0 + 1 };
            int eposFound = -1;
            for (int i = 0; i < 4; i++)
            {
                int a2, ix2, iy2, iz2;
                CadcStage11CpuReference.DecodeEdge(edges[i], out a2, out ix2, out iy2, out iz2);
                if (CadcStage11CpuReference.EdgeKey(a2, ix2, iy2, iz2) == edgeKey) { eposFound = i; break; }
            }
            // The root parameter t follows canonical +axis. Edge 0 increases u, edge 1 increases v,
            // edge 2 decreases u, edge 3 decreases v.
            bool increasing = (eposFound == 0 || eposFound == 1);
            return eposFound + (increasing ? t : (1.0f - t));
        }

        // ------------------------------------------------------------------ roots
        [Test]
        public void S9_Roots_0_Through_8_And_Overflow9_Reversed_Undersampled()
        {
            var rootExpectedCfg = CadcStage11Configs.RootWave(4);
            for (int k = 0; k <= 9; k++)
            {
                var cfg = CadcStage11Configs.RootWave(k);
                var r = RunEvidence(cfg);
                int expect = Math.Min(k, 8);
                Assert.AreEqual(expect, (int)r.EdgeRootCount[CadcStage11CpuReference.EdgeIndex(0, 0, 0, 0)], cfg.Name + " edge0 count");
                var ri = FindRoot(r, CadcStage11CpuReference.EdgeIndex(0, 0, 0, 0));
                if (expect == 0) { Assert.IsNull(ri, cfg.Name + " zero-root edge has no root record"); continue; }
                Assert.IsNotNull(ri, cfg.Name + " edge0 roots");
                Assert.AreEqual((uint)expect, ri.Ts.Count, cfg.Name + " count");
                if (k <= 8)
                {
                    Assert.AreEqual(0u, ri.Status & 1u, cfg.Name + " must not overflow");
                    var cpu = CadcStage11CpuReference.WaveRootsExpected(k, ri.EdgeKey);
                    for (int i = 0; i < expect; i++)
                    {
                        Assert.AreEqual(cpu[i].Ordinal, (int)ri.Ordinals[i], "ordinal ordering");
                        Assert.AreEqual(cpu[i].T, ri.Ts[i], 2e-4, cfg.Name + " root t");
                        if (i > 0) Assert.Less(ri.Ts[i - 1], ri.Ts[i], "strict ascending order");
                    }
                }
                else
                {
                    Assert.AreNotEqual(0u, ri.Status & 1u, "9 roots must set explicit edge overflow");
                    Assert.Greater(r.Counters[4], 0u, "root overflow counter");
                    Assert.AreNotEqual(0u, r.RegionFlags & RF_ROOT_OVERFLOW, "root overflow region flag");
                    Assert.AreEqual(8, expect, "capacity is exactly 8");
                }
                // Invalid lattice edge slots (start coordinate == N along own axis) have no roots.
                int invalidEdge = CadcStage11CpuReference.EdgeIndex(0, 10, 0, 0);
                Assert.AreEqual(0u, r.EdgeRootCount[invalidEdge], "invalid edge has zero roots");
            }
            // Reversed traversal must give the same canonical identity and ordering.
            var cf = CadcStage11Configs.RootWave(3, 0);
            var cr = CadcStage11Configs.RootWave(3, 1);
            var rf = RunEvidence(cf); var rr = RunEvidence(cr);
            for (int e = 0; e < rf.EdgeRootCount.Length; e++)
            {
                Assert.AreEqual(rf.EdgeRootCount[e], rr.EdgeRootCount[e], "reverse count edge " + e);
                if (rf.EdgeRootCount[e] == 0) continue;
                var a = FindRoot(rf, e); var b = FindRoot(rr, e);
                Assert.AreEqual(a.EdgeKey, b.EdgeKey, "reverse canonical edge key");
                for (int i = 0; i < a.Ts.Count; i++)
                {
                    Assert.AreEqual(a.Ordinals[i], b.Ordinals[i], "reverse ordinal");
                    Assert.AreEqual(a.Sheets[i], b.Sheets[i], "reverse sheet");
                    Assert.AreEqual(a.Ts[i], b.Ts[i], 2e-4, "reverse canonical t");
                }
            }
            // Unresolved oscillation / undersampling indicates explicit flag and capacity overflow.
            var ucfg = CadcStage11Configs.RootWave(1024);
            var ur = Build(ucfg);
            Assert.AreNotEqual(0u, ur.RegionFlags & RF_ROOT_UNDER, "higher-than-sampling-band oscillation must flag undersampled");
            Assert.AreNotEqual(0u, ur.RegionFlags & RF_ROOT_OVERFLOW, "undersampled oscillation must also overflow capacity");
            Assert.Greater(ur.Counters[23], 0u, "under counter");
            AssertZeroGeometry(ur, "undersampled wave");
            // Neighbor agreement: canonical edge roots are shared (face contours reference edge root keys only).
            var fr = RunEvidence(CadcStage11Configs.PlaneSheets(2, "FACE", "S9_Face_2Contours"));
            foreach (var co in fr.Contours)
                for (int i = 0; i < co.RootLo.Count; i++)
                {
                    int found = 0;
                    foreach (var ri2 in fr.Roots)
                    {
                        if (ri2.EdgeKey != co.RootLo[i]) continue;
                        foreach (var ord in ri2.Ordinals) if (ord == co.RootHi[i]) found++;
                    }
                    Assert.Greater(found, 0, "face boundary root key must exist in the canonical edge root table");
                }
        }

        // ------------------------------------------------------------------ faces
        [Test]
        public void S9_Faces_1_Through_4_Contours_And_Overflow5()
        {
            for (int n = 1; n <= 5; n++)
            {
                var cfg = CadcStage11Configs.PlaneSheets(n, "FACE", "S9_Face_" + n + "Contours");
                var r = RunEvidence(cfg);
                if (n <= 4)
                {
                    Assert.IsTrue(r.RegionValid, "S9 face " + n + " contours accepted: reject=" + r.RejectCode + " flags=" + r.RegionFlags);
                    Assert.AreEqual(0u, r.RegionFlags & RF_FACE_OVERFLOW, "no face overflow for " + n);
                    int target = -1;
                    for (int f = 0; f < r.FaceContourCount.Length; f++)
                        if (r.FaceContourCount[f] == n) { target = f; break; }
                    Assert.GreaterOrEqual(target, 0, "a face with " + n + " contours exists");
                    var cache = new Dictionary<int, List<CadcStage11CpuReference.RootRef>>();
                    List<string> errs;
                    var cpu = CadcStage11CpuReference.BuildContours(cfg, target, cache, false, out errs);
                    Assert.AreEqual(0, errs.Count, "CPU reference contour errors");
                    var gpu = r.Contours.Where(x => x.FaceIndex == target).ToList();
                    Assert.AreEqual(cpu.Count, gpu.Count, "contour count parity");
                    int axis, plane, u0, v0;
                    CadcStage11CpuReference.DecodeFace(target, out axis, out plane, out u0, out v0);
                    foreach (var gc in gpu)
                    {
                        var cc = cpu.FirstOrDefault(x => x.SheetId == (int)gc.Sheet + 1);
                        Assert.IsNotNull(cc, "CPU contour for sheet");
                        Assert.AreEqual(cc.RootCountOrBoundary(), gc.RootCount, "contour boundary count");
                        Assert.AreEqual((uint)(cc.Key & 0xFFFFFFFFUL), gc.KeyLo, "contour key low word parity");
                        Assert.AreEqual((uint)(cc.Key >> 32), gc.KeyHi, "contour key high word parity");
                        // Boundary roots follow perimeter order (not arbitrary sorted order).
                        double last = double.NegativeInfinity;
                        for (int k = 0; k < gc.RootCount; k++)
                        {
                            double s = PerimeterCoord(r, target, 0, gc.RootLo[k], gc.RootHi[k]);
                            Assert.GreaterOrEqual(s, last, "contour boundary must be ordered around face perimeter");
                            last = s;
                        }
                        // Independent root pairing: all boundary root keys must match CPU contour root set.
                        var cpuSet = new HashSet<string>();
                        foreach (var rt in cc.Boundary) cpuSet.Add(rt.EdgeKey + ":" + rt.Ordinal);
                        for (int k = 0; k < gc.RootCount; k++)
                            Assert.IsTrue(cpuSet.Contains(gc.RootLo[k] + ":" + gc.RootHi[k]), "boundary root key/sheet pairing parity");
                    }
                }
                else
                {
                    AssertZeroGeometry(r, "5 contours");
                    Assert.AreNotEqual(0u, r.RegionFlags & RF_FACE_OVERFLOW, "5 contours explicit face overflow");
                    Assert.Greater(r.Counters[32], 0u, "face overflow counter");
                }
            }
            // Forward and reverse traversal produce identical contour identities.
            var f2 = CadcStage11Configs.PlaneSheets(2, "FACE", "S9_Face_2Contours");
            var fr = CadcStage11Configs.PlaneSheets(2, "FACE", "S9_Face_2Contours_Reversed");
            fr.ReverseTraversal = 1;
            var a = RunEvidence(f2); var b = RunEvidence(fr);
            Assert.AreEqual(a.Contours.Count, b.Contours.Count, "reverse traversal contour count");
            for (int i = 0; i < a.Contours.Count; i++)
            {
                Assert.AreEqual(a.Contours[i].FaceKey, b.Contours[i].FaceKey, "reverse face key");
                Assert.AreEqual(a.Contours[i].Sheet, b.Contours[i].Sheet, "reverse sheet");
                Assert.AreEqual(a.Contours[i].KeyLo, b.Contours[i].KeyLo, "reverse contour key lo");
                Assert.AreEqual(a.Contours[i].KeyHi, b.Contours[i].KeyHi, "reverse contour key hi");
            }
        }

        // ------------------------------------------------------------------ cells
        [Test]
        public void S9_Cells_1_Through_4_Sheets_DistinctQEF_And_Overflow5()
        {
            for (int n = 1; n <= 5; n++)
            {
                var cfg = CadcStage11Configs.PlaneSheets(n, "CELL", "S9_Cell_" + n + "Sheets");
                var r = RunEvidence(cfg);
                int cell = 3 + 5 * 10 + 5 * 100;
                if (n <= 4)
                {
                    Assert.IsTrue(r.RegionValid, "S9 cell " + n + " sheets accepted: reject=" + r.RejectCode + " flags=" + r.RegionFlags);
                    Assert.AreEqual((uint)n, r.CellSheetCount[cell], "cell sheet count");
                    var cache = new Dictionary<int, List<CadcStage11CpuReference.RootRef>>();
                    var verts = r.SheetVerts.Where(v => v.Slot / 4 == cell && v.Status == 0u).ToList();
                    Assert.AreEqual(n, verts.Count, "one valid QEF vertex per sheet");
                    for (int s = 0; s < n; s++)
                    {
                        var gv = verts.FirstOrDefault(v => v.Sheet == s);
                        Assert.IsNotNull(gv, "sheet " + s + " has its own vertex");
                        Assert.AreEqual((uint)(s + 1), gv.Component, "distinct component per sheet");
                        var q = CadcStage11CpuReference.SolveCellSheet(cfg, cell, s, cache);
                        Assert.IsTrue(q.Present, "CPU sheet present");
                        Assert.AreEqual(q.RootCount, (int)gv.RootCount, "QEF root count parity");
                        Assert.AreEqual(q.X, gv.X, 2e-4, "QEF x parity sheet " + s);
                        Assert.AreEqual(q.Y, gv.Y, 2e-4, "QEF y parity sheet " + s);
                        Assert.AreEqual(q.Z, gv.Z, 2e-4, "QEF z parity sheet " + s);
                        Assert.LessOrEqual(gv.Residual, cfg.EMax, "QEF residual within limit");
                        Assert.LessOrEqual(gv.GeomErr, cfg.EMax, "QEF geometric error within limit");
                        Assert.Greater(gv.MinEig, 0f, "QEF positive conditioning");
                    }
                    for (int i = 0; i < verts.Count; i++)
                        for (int j = i + 1; j < verts.Count; j++)
                        {
                            float dx = verts[i].X - verts[j].X, dy = verts[i].Y - verts[j].Y, dz = verts[i].Z - verts[j].Z;
                            Assert.Greater(dx * dx + dy * dy + dz * dz, 1e-8f, "separate sheets must not share a QEF vertex");
                        }
                    if (n >= 3) Assert.AreEqual(n, verts.Select(v => v.Component).Distinct().Count(), "three or more independent components");
                }
                else
                {
                    AssertZeroGeometry(r, "5 sheets");
                    Assert.AreNotEqual(0u, r.RegionFlags & RF_CELL_OVERFLOW, "5 sheets explicit cell overflow");
                    Assert.Greater(r.Counters[43], 0u, "cell overflow counter");
                }
            }
        }

        // ------------------------------------------------------------------ polygons
        [Test]
        public void S9_Polygon_GpuEarClip_MatchesCpuReference_AndRejectsInvalid()
        {
            var cfg = CadcStage11Configs.PolygonTests();
            var r = RunEvidence(cfg);
            for (int i = 0; i < cfg.PolyCases.Count; i++)
            {
                var pc = cfg.PolyCases[i];
                bool cpuValid = pc.Flags == 0u;
                CadcStage11Experiments.PolyResult cpu = null;
                if (cpuValid)
                {
                    var pts = pc.Points.ConvertAll(p => new double[] { p.x, p.y });
                    cpu = CadcStage11Experiments.TriangulateEarClip(pts);
                    cpuValid = cpu.Errors.Count == 0;
                    if (cpuValid)
                    {
                        var vt = CadcStage11Experiments.ValidateTriangulation(pts, cpu);
                        Assert.AreEqual(0, vt.Count, pc.Name + " CPU triangulation validity");
                    }
                }
                Assert.AreEqual(cpuValid, pc.ExpectedValid, pc.Name + " declared acceptance matches CPU reference");
                uint st = r.TestStatus[i];
                int tc = (int)r.TestTriCount[i];
                if (pc.ExpectedValid)
                {
                    Assert.AreEqual(0u, st, pc.Name + " GPU must accept valid polygon");
                    Assert.IsNotNull(cpu, "CPU result");
                    Assert.AreEqual(cpu.Triangles.Count, tc, pc.Name + " triangle count parity");
                    for (int t = 0; t < tc; t++)
                        for (int c = 0; c < 3; c++)
                            Assert.AreEqual(cpu.Triangles[t][c], (int)r.TestTriangles[i * 14 * 3 + t * 3 + c], pc.Name + " triangle index parity at " + t + ":" + c);
                    // Independent GPU triangulation validation: area, orientation, boundary edges, no duplicates.
                    var pts = pc.Points.ConvertAll(p => new double[] { p.x, p.y });
                    var gpuPoly = new CadcStage11Experiments.PolyResult();
                    for (int t = 0; t < tc; t++)
                        gpuPoly.Triangles.Add(new[] { (int)r.TestTriangles[i * 42 + t * 3], (int)r.TestTriangles[i * 42 + t * 3 + 1], (int)r.TestTriangles[i * 42 + t * 3 + 2] });
                    var errs = CadcStage11Experiments.ValidateTriangulation(pts, gpuPoly);
                    Assert.AreEqual(0, errs.Count, pc.Name + " GPU triangulation invalid: " + string.Join(";", errs));
                }
                else
                {
                    Assert.AreNotEqual(0u, st, pc.Name + " GPU must reject invalid polygon");
                    Assert.AreEqual(0, tc, pc.Name + " rejected polygon exports zero triangles");
                    if (pc.Name == "NonSimpleBowtie") Assert.AreNotEqual(0u, st & 1u, "self-intersection detected");
                    if (pc.Name == "ReversedQuad") Assert.AreNotEqual(0u, st & 2u, "reversed cycle detected");
                    if (pc.Name == "BrokenCycle") Assert.AreNotEqual(0u, st & 4u, "broken cycle detected");
                    if (pc.Name == "MissingBoundaryEdge") Assert.AreNotEqual(0u, st & 8u, "missing boundary edge detected");
                }
            }
        }

        // ------------------------------------------------------------------ meshes
        [Test]
        public void S9_Mesh_1_3_4_Sheets_Accepted_Validated_Deterministic()
        {
            foreach (var cfg in new[]
            {
                CadcStage11Configs.PlaneSheets(1, "MESH", "S9_Mesh_1Sheet"),
                CadcStage11Configs.PlaneSheets(3, "MESH", "S9_Mesh_3Sheets"),
                CadcStage11Configs.PlaneSheets(4, "MESH", "S9_Mesh_4Sheets")
            })
            {
                var r = RunEvidence(cfg);
                Assert.IsTrue(r.RegionValid, cfg.Name + " accepted: reject=" + r.RejectCode + " flags=" + r.RegionFlags);
                Assert.Greater(r.AcceptedVertexCount, 0);
                Assert.Greater(r.AcceptedTriangleCount, 0);
                Assert.AreEqual((uint)(r.AcceptedTriangleCount * 3), r.DrawArgs[0], "draw index count");
                Assert.AreEqual(1u, r.DrawArgs[1], "draw instance count");
                Assert.AreEqual(0u, r.RegionFlags, "no validation flags");
                Assert.AreEqual(0u, r.Counters[55], "GPU winding conflicts zero");
                Assert.AreEqual(0u, r.Counters[56], "GPU non-manifold edges zero");
                Assert.AreEqual(0u, r.Counters[57], "GPU unexplained boundaries zero");
                Assert.AreEqual(0u, r.Counters[58], "GPU degenerate triangles zero");
                Assert.AreEqual(0u, r.Counters[59], "GPU non-finite vertices zero");
                Assert.AreEqual(0u, r.Counters[60], "GPU orientation failures zero");
                Assert.AreEqual(0u, r.Counters[45], "QEF rejected sheets zero");
                Assert.AreEqual(0u, r.Counters[52], "bad polygons zero");
                // Index range, degeneracy, duplicate triangle and orientation check from actual accepted output.
                var seenTri = new HashSet<string>();
                for (int t = 0; t < r.AcceptedTriangleCount; t++)
                {
                    int a = r.AcceptedIndices[t * 3], b = r.AcceptedIndices[t * 3 + 1], c = r.AcceptedIndices[t * 3 + 2];
                    Assert.IsTrue(a >= 0 && b >= 0 && c >= 0 && a < r.AcceptedVertexCount && b < r.AcceptedVertexCount && c < r.AcceptedVertexCount, "invalid index");
                    Assert.IsTrue(a != b && b != c && a != c, "degenerate index");
                    string tk = string.Join(":", new[] { a, b, c }.OrderBy(x => x));
                    Assert.IsTrue(seenTri.Add(tk), "duplicate triangle");
                    Vector3 pa = new Vector3(r.AcceptedPositions[a * 3], r.AcceptedPositions[a * 3 + 1], r.AcceptedPositions[a * 3 + 2]);
                    Vector3 pb = new Vector3(r.AcceptedPositions[b * 3], r.AcceptedPositions[b * 3 + 1], r.AcceptedPositions[b * 3 + 2]);
                    Vector3 pc = new Vector3(r.AcceptedPositions[c * 3], r.AcceptedPositions[c * 3 + 1], r.AcceptedPositions[c * 3 + 2]);
                    Vector3 nrm = Vector3.Cross(pb - pa, pc - pa);
                    Assert.Greater(nrm.magnitude, 1e-8f, "zero area triangle");
                    Assert.Greater(nrm.x, 0f, "consistent +x sheet orientation");
                }
                // Deterministic accepted hash was checked in RunEvidence; accepted vertex count is compact.
                Assert.AreEqual(r.Counters[44], (uint)r.AcceptedVertexCount, "all valid sheet verts compacted");
                Assert.AreEqual(r.Counters[50] * 2u, (uint)r.AcceptedTriangleCount, "exactly two triangles per quad, no fan/repair");
                foreach (var v in r.SheetVerts.Where(x => x.Status == 0u))
                {
                    Assert.LessOrEqual(v.Residual, cfg.EMax, "sheet residual");
                    Assert.LessOrEqual(v.GeomErr, cfg.EMax, "sheet geometric error");
                    Assert.IsFalse(float.IsNaN(v.X) || float.IsNaN(v.Y) || float.IsNaN(v.Z), "finite QEF output");
                    Assert.AreEqual((uint)cfg.Level, v.Level, "LOD provenance");
                    Assert.AreEqual(v.Sheet + 1u, v.Component, "sheet/component separation");
                }
            }
        }

        [Test]
        public void S9_CapacityOverflow_And_Empty_ExportZeroGeometry()
        {
            foreach (var cfg in new[]
            {
                CadcStage11Configs.PlaneSheets(5, "FACE", "S9_Face_5Contours_ZeroExport"),
                CadcStage11Configs.PlaneSheets(5, "CELL", "S9_Cell_5Sheets_ZeroExport"),
                CadcStage11Configs.Empty()
            })
            {
                var r = RunEvidence(cfg);
                AssertZeroGeometry(r, cfg.Name);
            }
            // A 4-sheet mesh stays valid; 5 sheets must reject and never partially export.
            var ok = Build(CadcStage11Configs.PlaneSheets(4, "MESH", "S9_Mesh_4Sheets_Check"));
            Assert.IsTrue(ok.RegionValid);
            var bad = Build(CadcStage11Configs.PlaneSheets(5, "MESH", "S9_Mesh_5Sheets_Overflow"));
            AssertZeroGeometry(bad, "5-sheet mesh");
        }

        [Test]
        public void S9_MixedLod_MultiContour_IsExplicitlyUnsupported()
        {
            var cfg = CadcStage11Configs.MixedLodUnsupported();
            var r = RunEvidence(cfg);
            AssertZeroGeometry(r, cfg.Name);
            Assert.AreNotEqual(0u, r.RegionFlags & RF_MIXED, "mixed-LOD unsupported flag");
            Assert.AreEqual(11u, r.RejectCode, "explicit mixed-LOD unsupported reject code");
            Assert.AreEqual(0u, r.Counters[64] + r.Counters[65], "no polygon test result reused as mixed-LOD proof");
        }

        // ------------------------------------------------------------------ UAV audit + binding tests
        [Test]
        public void S9_UavBudget_RuntimeBindings_AtMost8UAVs()
        {
            var r = RunEvidence(CadcStage11Configs.PlaneSheets(3, "MESH", "S9_UAV_Audit_3Sheets"));
            Assert.IsTrue(r.RegionValid, "UAV audit run must accept");
            Assert.Greater(r.Bindings.Count, 10, "binding records present");
            int maxUav = 0;
            var phases = new HashSet<string>();
            foreach (var b in r.Bindings)
            {
                phases.Add(b.Phase);
                Assert.LessOrEqual(b.UavCount, 8, "kernel " + b.Phase + " exceeds hard 8-UAV budget");
                Assert.AreEqual(b.UavCount, b.Uavs.Length, "UAV count matches binding list");
                Assert.AreEqual(b.SrvCount, b.Srvs.Length, "SRV count matches binding list");
                Assert.Greater(b.Groups, 0, "dispatch dimensions recorded");
                Assert.AreEqual(b.Uavs.Distinct().Count(), b.Uavs.Length, "no duplicate UAV binding");
                Assert.AreEqual(b.Srvs.Distinct().Count(), b.Srvs.Length, "no duplicate SRV binding");
                foreach (string u in b.Uavs) Assert.IsFalse(b.Srvs.Contains(u), "resource cannot be UAV and SRV in one dispatch");
                if (b.UavCount > maxUav) maxUav = b.UavCount;
            }
            foreach (string req in new[]
            {
                "S9_RootDetect", "S9_RootOrder", "S9_FaceContours", "S9_CellQEF", "S9_Polygons",
                "S9_TriangulatePolys", "S9_BuildMeshHash", "S9_CheckMeshHash", "S9_ValidateMesh", "S9_Finalize"
            }) Assert.IsTrue(phases.Contains(req), "required stage dispatched: " + req);
            Assert.LessOrEqual(maxUav, 8);
            TestContext.Progress.WriteLine("S9_UAV_MAX=" + maxUav + " phases=" + phases.Count + " dispatches=" + r.DispatchCount);
            // Also verify the polygon-test kernel binding list.
            var pr = Build(CadcStage11Configs.PolygonTests());
            var ptBinding = pr.Bindings.FirstOrDefault(b => b.Phase == "S9_TriangulateTests");
            Assert.IsNotNull(ptBinding, "polygon test kernel dispatched");
            Assert.LessOrEqual(ptBinding.UavCount, 8);
            Assert.AreEqual(4, ptBinding.UavCount);
        }

        // ------------------------------------------------------------------ bulk evidence
        [Test]
        public void S9_Evidence_AllConfigs_Materialized()
        {
            foreach (var cfg in CadcStage11Configs.All())
            {
                if (cfg.Name == "S9_PolygonTests" || cfg.Name == "S9_EmptyField") continue;
                if (cfg.Kind == "ROOT" || cfg.Name == "S9_MixedLod_MultiContour_Unsupported") continue;
                var r = RunEvidence(cfg, true);
                if (cfg.ChannelCount >= 1 && cfg.ChannelCount <= 4 && cfg.FieldKind == 2)
                    Assert.IsTrue(r.RegionValid, cfg.Name + " should be accepted");
            }
            RunEvidence(CadcStage11Configs.RootWave(1024), false);
            var empty = Build(CadcStage11Configs.Empty());
            CadcStage11Evidence.Write(CadcStage11Configs.Empty(), empty, CadcStage11Evidence.HashResult(empty), CadcStage11Evidence.HashResult(empty));
        }
    }

    public static class CadcStage11TestExtensions
    {
        public static int RootCountOrBoundary(this CadcStage11Experiments.Contour c) { return c.Boundary.Count; }
    }
}
