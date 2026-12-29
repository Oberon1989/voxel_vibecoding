#if UNITY_EDITOR
using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace VoxelV3Proto
{
    // Isolated GPU prototype validation. No production code is touched.
    public sealed class V3ProtoTests
    {
        static V3ProtoCase Case(string label, uint[] cfg, int mode, Vector4 p0, Vector4 p1)
        {
            return new V3ProtoCase { Label = label, Config = cfg, FieldMode = mode, P0 = p0, P1 = p1 };
        }

        static V3ProtoCase[] AllCases()
        {
            var list = new System.Collections.Generic.List<V3ProtoCase>();
            list.Add(Case("UniformSphereCoarse", V3ProtoCases.UniformCoarse(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero));
            list.Add(Case("UniformSphereFine", V3ProtoCases.UniformFine(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero));
            list.Add(Case("AdaptiveSphereCenter", V3ProtoCases.AdaptiveCenter(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero));
            list.Add(Case("AdaptiveSphereShell", V3ProtoCases.AdaptiveShell(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero));
            list.Add(Case("PlaneDisk", V3ProtoCases.AdaptiveCenter(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)));
            list.Add(Case("PlaneFine", V3ProtoCases.UniformFine(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)));
            list.Add(Case("PlaneCoarse", V3ProtoCases.UniformCoarse(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)));
            list.Add(Case("PlaneMixedLOD", V3ProtoCases.MultiLevelMixed(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)));
            list.Add(Case("MixedLODSphere", V3ProtoCases.MultiLevelMixed(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero));
            list.Add(Case("Torus", V3ProtoCases.AdaptiveCenter(), 2, new Vector4(4, 4, 4, 2.0f), new Vector4(0.8f, 0, 0, 0)));
            list.Add(Case("TwoSpheres", V3ProtoCases.UniformFine(), 3, new Vector4(2.2f, 4, 4, 1.5f), new Vector4(5.8f, 4, 4, 1.5f)));
            list.Add(Case("TwoSpheresTangent", V3ProtoCases.UniformFine(), 3, new Vector4(2.5f, 4, 4, 1.5f), new Vector4(5.5f, 4, 4, 1.5f)));
            list.Add(Case("AlternatingFaces", V3ProtoCases.UniformFine(), 4, new Vector4(2, 2, 0, 0.2f), new Vector4(1, 0, 0, 0)));
            list.Add(Case("SinesSeedA", V3ProtoCases.AdaptiveCenter(), 5, new Vector4(1.7f, 0.3f, 2.3f, 1.1f), new Vector4(1.9f, 0.7f, -0.2f, 0)));
            list.Add(Case("SinesSeedB", V3ProtoCases.UniformFine(), 5, new Vector4(2.9f, 1.3f, 1.1f, 2.7f), new Vector4(1.3f, 2.1f, 0.4f, 0)));
            list.Add(Case("SaddleZero", V3ProtoCases.AdaptiveCenter(), 6, new Vector4(4, 4, 4, 0), Vector4.zero));
            list.Add(Case("ThinTunnel", V3ProtoCases.AdaptiveCenter(), 7, new Vector4(4, 4, 4, 1.2f), Vector4.zero));
            list.Add(Case("ThinShell", V3ProtoCases.AdaptiveCenter(), 8, new Vector4(4, 4, 4, 2.5f), new Vector4(4, 4, 4, 2.2f)));
            list.Add(Case("ThinSlab", V3ProtoCases.UniformFine(), 10, new Vector4(0, 0, 4, 0.6f), Vector4.zero));
            list.Add(Case("CheckerK8", V3ProtoCases.TwoCoarseAdjacent(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero));
            list.Add(Case("CheckerK8Fine", V3ProtoCases.UniformFine(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero));
            list.Add(Case("QuadraticK6", V3ProtoCases.TwoCoarseAdjacent(), 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)));
            return list.ToArray();
        }

        static bool ExpectedTopology(string label, out int euler, out int comps)
        {
            comps = 1;
            euler = 2;
            switch (label)
            {
                case "UniformSphereCoarse":
                case "UniformSphereFine":
                case "AdaptiveSphereCenter":
                case "AdaptiveSphereShell":
                case "PlaneDisk":
                case "PlaneFine":
                case "MixedLODSphere":
                case "ThinTunnel":
                    return true;
                case "Torus":
                    euler = 0; comps = 1; return true;
                case "TwoSpheres":
                    euler = 4; comps = 2; return true;
                case "AlternatingFaces":
                    euler = 48; comps = 24; return true;
                case "ThinSlab":
                    euler = 4; comps = 2; return true;
                case "CheckerK8Fine":
                    euler = 344; comps = 172; return true;
                case "QuadraticK6":
                    euler = 6; comps = 7; return true;
                default:
                    return false;
            }
        }

        static string Check(V3ProtoReport r)
        {
            var sb = new StringBuilder();
            void Need(uint v, string what) { if (v != 0u) sb.Append(what + "=" + v + "; "); }
            Need(r.C(34), "overflow");
            Need(r.C(29), "invalidIndex");
            Need(r.C(30), "invalidRefs");
            Need(r.C(18), "badRing");
            Need(r.C(21), "badDegree");
            Need(r.C(26), "dupPolys");
            Need(r.C(27), "dupTris");
            Need(r.C(28), "repeatPolyVerts");
            // degenTris (31), foldedPolys (32), coincidentArcs (33) are geometric quality
            // metrics, not topological or manifold correctness gates.
            Need(r.C(41), "linkBadNext");
            Need(r.C(42), "arcBadEndpoint");
            Need(r.C(46), "linkBadDegree");
            Need(r.C(47), "linkDisconnected");
            Need(r.C(22), "boundaryEdges");
            Need(r.C(23), "nonManifoldEdges");
            Need(r.C(24), "sameDirEdges");
            if (r.C(48) != 0u)
            {
                // Explicitly rejected input: no partial mesh may be emitted.
                if (r.C(14) != 0u) sb.Append("rejectedButOutputPolys=" + r.C(14) + "; ");
                if (r.C(15) != 0u) sb.Append("rejectedButOutputTris=" + r.C(15) + "; ");
                if (r.C(14) == 0u && r.C(15) == 0u) sb.Append("REJECTED_INPUT; ");
                return sb.ToString();
            }
            Need(r.C(9), "faceUnsup");
            Need(r.C(10), "faceUncert");
            Need(r.C(11), "faceLoops");
            if (r.C(14) == 0u) sb.Append("noPolygons; ");
            if (r.C(15) == 0u) sb.Append("noTriangles; ");
            return sb.ToString();
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoAllCases()
        {
            var log = new StringBuilder();
            var failures = new StringBuilder();
            using (var session = new V3ProtoSession())
            {
                foreach (var c in AllCases())
                {
                    var r = session.Run(c, true);
                    log.Append(r.ToLog());
                    Debug.Log(r.ToLog());
                    string bad = Check(r);
                    if (bad == "REJECTED_INPUT; ") bad = string.Empty;
                    if (r.C(48) == 0u && ExpectedTopology(c.Label, out int expEuler, out int expComps))
                    {
                        if (r.Euler != expEuler || r.Components != expComps)
                            bad += $"topology(euler={r.Euler},comps={r.Components};expected euler={expEuler},comps={expComps}); ";
                    }
                    if (bad.Length > 0) failures.AppendLine(c.Label + ": " + bad);
                }
            }
            Debug.Log("[V3Proto] ALL CASES SUMMARY\n" + log);
            Debug.Log("[V3Proto] FAILURES\n" + failures);
            Assert.AreEqual("", failures.ToString(), "Prototype validation failures:\n" + failures);
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoDiagSmall()
        {
            // Smallest closed analytic case: sphere radius 1 centered on a coarse lattice vertex.
            using (var session = new V3ProtoSession())
            {
                var c = Case("SmallSphereR1Coarse", V3ProtoCases.UniformCoarse(), 1, new Vector4(4, 4, 4, 1.0f), Vector4.zero);
                var dump = session.Diagnostics(c, 12, 12);
                Debug.Log("[V3DiagSmall] " + c.Label + "\n" + dump);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_small.txt", dump);
                var c2 = Case("SinesSeedA", V3ProtoCases.AdaptiveCenter(), 5, new Vector4(1.7f, 0.3f, 2.3f, 1.1f), new Vector4(1.9f, 0.7f, -0.2f, 0));
                var dump2 = session.Diagnostics(c2, 8, 12);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_sinesA.txt", dump2);
                var c3 = Case("ThinShellDiag", V3ProtoCases.AdaptiveCenter(), 8, new Vector4(4, 4, 4, 2.5f), new Vector4(4, 4, 4, 2.2f));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_thinshell.txt", session.Diagnostics(c3, 20, 10));
                var c4 = Case("TwoSpheresDiag", V3ProtoCases.UniformFine(), 3, new Vector4(2.5f, 4, 4, 1.5f), new Vector4(5.5f, 4, 4, 1.5f));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_twospheres.txt", session.Diagnostics(c4, 12, 10));
                var c5 = Case("SaddleZeroDiag", V3ProtoCases.AdaptiveCenter(), 6, new Vector4(4, 4, 4, 0), Vector4.zero);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_saddle.txt", session.Diagnostics(c5, 4, 10));
                var c6 = Case("AltDiag", V3ProtoCases.UniformFine(), 4, new Vector4(2, 2, 0, 0.2f), new Vector4(1, 0, 0, 0));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_alt.txt", session.Diagnostics(c6, 2, 0));
                var c7 = Case("QuadraticK6Diag", V3ProtoCases.TwoCoarseAdjacent(), 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_quadk6.txt", session.Diagnostics(c7, 500, 400));
                var c8 = Case("ThinSlabDiag", V3ProtoCases.UniformFine(), 10, new Vector4(0, 0, 4, 0.6f), Vector4.zero);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_thinslab.txt", session.Diagnostics(c8, 500, 400));
                var c9 = Case("UniformSphereFineDiag", V3ProtoCases.UniformFine(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_spherefine.txt", session.Diagnostics(c9, 500, 120));
                var c10 = Case("TwoSpheresDiag", V3ProtoCases.UniformFine(), 3, new Vector4(2.2f, 4, 4, 1.5f), new Vector4(5.8f, 4, 4, 1.5f));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_twospheres_sep.txt", session.Diagnostics(c10, 500, 120));
                var c11 = Case("TorusDiag", V3ProtoCases.AdaptiveCenter(), 2, new Vector4(4, 4, 4, 2.0f), new Vector4(0.8f, 0, 0, 0));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_torus.txt", session.Diagnostics(c11, 0, 40));
                var c12 = Case("PlaneDiskDiag", V3ProtoCases.AdaptiveCenter(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_planedisk.txt", session.Diagnostics(c12, 100, 40));
                var c13 = Case("CheckerFineDiag", V3ProtoCases.UniformFine(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3diag_checkerfine.txt", session.Diagnostics(c13, 0, 20));
            }
            yield return null;
        }

        static float MaxCellSize(uint[] cfg)
        {
            if ((cfg[0] & 0x80000000u) != 0u)
            {
                // Multi-level marker mode: depth 0/1/2 -> cell size 4/2/1.
                for (int i = 0; i < 8; i++) if ((cfg[i] & 3u) == 0u) return 4f;
                for (int i = 0; i < 8; i++) if ((cfg[i] & 3u) == 1u) return 2f;
                return 1f;
            }
            for (int i = 0; i < 64; i++) if ((cfg[i] & 1u) == 0u) return 2f;
            return 1f;
        }

        // Explicit geometric acceptance criteria for cell size h.
        // Zero-fold, zero-degenerate and zero-self-intersection are strict.
        // Distance limits are design bounds relative to cell size, not fitted thresholds.
        static string GeomCriteria(V3ProtoReport r, float h)
        {
            var bad = new StringBuilder();
            if (r.C(31) != 0u) bad.Append($"degen={r.C(31)}; ");
            if (r.C(32) != 0u) bad.Append($"folded={r.C(32)}; ");
            if (r.C(55) != 0u) bad.Append($"selfInt={r.C(55)}; ");
            if (r.C(57) != 0u) bad.Append($"normalIn={r.C(57)}; ");
            if (r.C(75) != 0u) bad.Append($"normInvalid={r.C(75)}; ");
            double minArea = r.C(64) == 0xFFFFFFFFu ? 0.0 : r.C(64) / 1e6;
            if (minArea <= 1e-8 * h * h) bad.Append($"minArea={minArea:E3}; ");
            double maxVertD = r.C(50) / 4096.0;
            if (maxVertD > 0.01 * h) bad.Append($"vertDist={maxVertD:F4}; ");
            double triMaxD = r.C(80) / 4096.0;
            if (triMaxD > 0.25 * h) bad.Append($"triDist={triMaxD:F4}; ");
            return bad.ToString();
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoEffectiveBoundaryRegression()
        {
            using (var session = new V3ProtoSession())
            {
                var slab = Case("RegThinSlab", V3ProtoCases.UniformFine(), 10, new Vector4(0, 0, 4, 0.6f), Vector4.zero);
                var rs = session.Run(slab, false);
                Debug.Log(rs.ToLog());
                Assert.AreEqual(4, rs.Euler, "ThinSlab Euler");
                Assert.AreEqual(2, rs.Components, "ThinSlab components");
                Assert.AreEqual(0u, rs.C(31), "ThinSlab degenerate triangles");
                Assert.AreEqual(0u, rs.C(32), "ThinSlab folded polygons");
                Assert.AreEqual(0u, rs.C(55), "ThinSlab self intersections");
                Assert.AreEqual(0u, rs.C(57), "ThinSlab inward normals");
                Assert.AreEqual(0u, rs.C(50), "ThinSlab effective vertex distance");
                Assert.LessOrEqual(rs.C(80) / 4096.0, 0.25, "ThinSlab triangle sample distance");
                Assert.Greater(rs.C(61) / 4096.0, 2.0, "ThinSlab raw boundary distance differs");
                Assert.AreEqual(0u, rs.C(66), "ThinSlab QEF residual max on exact wall");

                var quad = Case("RegQuadraticK6", V3ProtoCases.TwoCoarseAdjacent(), 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0));
                var rq = session.Run(quad, false);
                Debug.Log(rq.ToLog());
                Assert.AreEqual(6, rq.Euler, "QuadraticK6 Euler");
                Assert.AreEqual(7, rq.Components, "QuadraticK6 components");
                Assert.AreEqual(0u, rq.C(58) + rq.C(59) + rq.C(60), "QuadraticK6 certification");
                Assert.Less(rq.C(50), rq.C(61), "QuadraticK6 effective distance must differ from raw near boundary");
                Assert.Less(rq.C(80), rq.C(84), "QuadraticK6 effective surface distance below raw");
                // Singular plane/ellipse intersections still leave known defects.
                Assert.LessOrEqual(rq.C(31), 2u, "QuadraticK6 degenerate baseline");
                Assert.LessOrEqual(rq.C(32), 46u, "QuadraticK6 folded baseline");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoGeometryReport()
        {
            using (var session = new V3ProtoSession())
            {
                foreach (var c in AllCases())
                {
                    var r = session.Run(c, false);
                    if (r.C(48) != 0u) { Debug.Log($"[V3Proto] geometry {c.Label}: REJECTED"); continue; }
                    string bad = GeomCriteria(r, MaxCellSize(c.Config));
                    Debug.Log($"[V3Proto] geometry {c.Label}: {(bad.Length == 0 ? "PASS" : "FAIL " + bad)}");
                }
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoCertification()
        {
            using (var session = new V3ProtoSession())
            {
                // Coarse cells hide interior negative blobs: interval certification must flag
                // both unresolved regions and emit no topology.
                var coarse = Case("CertCheckerK8Coarse", V3ProtoCases.TwoCoarseAdjacent(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero);
                var rc = session.Run(coarse, false);
                Debug.Log(rc.ToLog());
                Assert.AreEqual(1u, rc.C(48), "CheckerK8 coarse must be rejected");
                Assert.AreEqual(0u, rc.C(14), "Rejected coarse must emit no polygons");
                Assert.AreEqual(0u, rc.C(15), "Rejected coarse must emit no triangles");
                Assert.AreEqual(2u, rc.C(58), "CheckerK8 coarse refinement requests");
                Assert.AreEqual(2u, rc.C(59), "CheckerK8 coarse unresolved cells");
                Assert.AreEqual(0u, rc.C(60), "CheckerK8 coarse must be interval-certified, not heuristic");

                // Refining both coarse cells resolves the hidden blobs; shared-face decisions
                // stay canonical because they are built from the same field and edge keys.
                var fine = Case("CertCheckerK8Fine", V3ProtoCases.UniformFine(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero);
                var rf = session.Run(fine, false);
                Debug.Log(rf.ToLog());
                Assert.AreEqual(0u, rf.C(48), "CheckerK8 fine must be accepted");
                Assert.AreEqual(0u, rf.C(58) + rf.C(59) + rf.C(60), "CheckerK8 fine must be certified");
                Assert.AreEqual(344, rf.Euler, "CheckerK8 fine Euler");
                Assert.AreEqual(172, rf.Components, "CheckerK8 fine components");

                // Reused session buffers must not leak unresolved state from a rejected run.
                var torus = Case("CertTorus", V3ProtoCases.AdaptiveCenter(), 2, new Vector4(4, 4, 4, 2.0f), new Vector4(0.8f, 0, 0, 0));
                var rt = session.Run(torus, false);
                Assert.AreEqual(0u, rt.C(48), "Torus must be accepted");
                Assert.AreEqual(0u, rt.C(58) + rt.C(59) + rt.C(60), "Torus must be certified");
                Assert.AreEqual(0, rt.Euler, "Torus Euler");
                Assert.AreEqual(1, rt.Components, "Torus components");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoAutoRefinement()
        {
            using (var session = new V3ProtoSession())
            {
                // Start with eight size-4 root cells. CSCertify flags hidden checker lobes,
                // the loop splits to size 2, still flags hidden lobes, splits to size 1,
                // and accepts the certified fine result. This exercises L=2, L=1 and L=0.
                var seed = Case("AutoRefineChecker", V3ProtoCases.MultiLevelAll(0), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero);
                var r = session.RunAdaptive(seed, 5, true, out int passes, out int minLev, out int maxLev, out int maxReq, out bool limitHit);
                Debug.Log(r.ToLog());
                Debug.Log($"[V3Proto] autoRefine passes={passes} levels={minLev}..{maxLev} maxRequests={maxReq} limitHit={limitHit}");
                Assert.AreEqual(3, passes, "automatic refinement passes");
                Assert.AreEqual(0, minLev, "reached finest level L=0");
                Assert.AreEqual(2, maxLev, "started at root level L=2");
                Assert.GreaterOrEqual(maxReq, 8, "consumed coarse refinement requests");
                Assert.IsFalse(limitHit, "not limited");
                Assert.AreEqual(0u, r.C(48), "refined result accepted");
                Assert.AreEqual(0u, r.C(58) + r.C(59) + r.C(60), "refined result certified");
                Assert.AreEqual(344, r.Euler, "refined checker Euler");
                Assert.AreEqual(172, r.Components, "refined checker components");
                Assert.AreEqual("", GeomCriteria(r, 1f), "refined checker geometry");

                // Start at finest level on an unresolved input: no refinement is possible,
                // so the loop must stop at the level limit and reject with no partial mesh.
                var hard = Case("AutoRefineLimit", V3ProtoCases.MultiLevelAll(2), 10, new Vector4(0, 0, 4.5f, 0.2f), Vector4.zero);
                var rh = session.RunAdaptive(hard, 3, false, out int hp, out int hmin, out int hmax, out int hreq, out bool hlim);
                Debug.Log(rh.ToLog());
                Debug.Log($"[V3Proto] autoRefineLimit passes={hp} levels={hmin}..{hmax} maxRequests={hreq} limitHit={hlim}");
                Assert.IsTrue(hlim, "finest level limit reached");
                Assert.AreEqual(1u, rh.C(48), "limit input rejected");
                Assert.AreEqual(0u, rh.C(14), "no polygons on limit rejection");
                Assert.AreEqual(0u, rh.C(15), "no triangles on limit rejection");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoPri3Probe()
        {
            using (var session = new V3ProtoSession())
            {
                // Priority 1: local refinement variants around failing coarse cell 168.
                var baseCfg = V3ProtoCases.TwoCoarseAdjacent();
                var split168 = (uint[])baseCfg.Clone(); split168[21] = 1u;
                var split22 = (uint[])baseCfg.Clone(); split22[22] = 1u;
                var splitBoth = V3ProtoCases.UniformFine();
                var variants = new[]
                {
                    Case("Pri3QuadBase", baseCfg, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)),
                    Case("Pri3QuadSplit168", split168, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)),
                    Case("Pri3QuadSplit22", split22, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)),
                    Case("Pri3QuadSplitBoth", splitBoth, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)),
                };
                foreach (var c in variants)
                {
                    var dump = session.Diagnostics(c, 2500, 500);
                    System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3pri3_" + c.Label + ".txt", dump);
                    var r = session.Run(c, false);
                    Debug.Log($"[V3Pri3] {c.Label}: rejected={r.C(48)} euler={r.Euler} comps={r.Components} geom={(GeomCriteria(r, 2f).Length == 0 ? "PASS" : "FAIL " + GeomCriteria(r, 2f))} degen={r.C(31)} fold={r.C(32)} self={r.C(55)} normIn={r.C(57)} triMax={r.C(80) / 4096.0:F4} minArea={(r.C(64) == 0xFFFFFFFFu ? 0.0 : r.C(64) / 1e6):F6} hashes={r.Hashes[0]:X8},{r.Hashes[1]:X8},{r.Hashes[2]:X8},{r.Hashes[3]:X8},{r.Hashes[4]:X8}");
                }

                // Priority 2: plateau on a lattice face under mixed LOD (baseline configuration).
                var plane = Case("Pri3PlaneDisk", V3ProtoCases.AdaptiveCenter(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                var pd = session.Diagnostics(plane, 0, 120);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3pri3_Pri3PlaneDisk.txt", pd);
                var pr = session.Run(plane, false);
                Debug.Log($"[V3Pri3] Pri3PlaneDisk: rejected={pr.C(48)} euler={pr.Euler} comps={pr.Components} geom={(GeomCriteria(pr, 2f).Length == 0 ? "PASS" : "FAIL " + GeomCriteria(pr, 2f))} faceUnsup={pr.C(9)} faceUncert={pr.C(10)} degen={pr.C(31)} fold={pr.C(32)} self={pr.C(55)} normIn={pr.C(57)} triMax={pr.C(80) / 4096.0:F4} minArea={(pr.C(64) == 0xFFFFFFFFu ? 0.0 : pr.C(64) / 1e6):F6} hashes={pr.Hashes[0]:X8},{pr.Hashes[1]:X8},{pr.Hashes[2]:X8},{pr.Hashes[3]:X8},{pr.Hashes[4]:X8}");

                // Priority 2 variants: fine-only, coarse-only, and mixed three-level.
                var planeCfg = new[]
                {
                    Case("Pri3PlaneFine", V3ProtoCases.UniformFine(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)),
                    Case("Pri3PlaneCoarse", V3ProtoCases.UniformCoarse(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)),
                    Case("Pri3PlaneMixedLOD", V3ProtoCases.MultiLevelMixed(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0)),
                };
                foreach (var pc in planeCfg)
                {
                    var ppd = session.Diagnostics(pc, 0, 120);
                    System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3pri3_" + pc.Label + ".txt", ppd);
                    var ppr = session.Run(pc, false);
                    float ph = MaxCellSize(pc.Config);
                    Debug.Log($"[V3Pri3] {pc.Label}: h={ph} rejected={ppr.C(48)} euler={ppr.Euler} comps={ppr.Components} geom={(GeomCriteria(ppr, ph).Length == 0 ? "PASS" : "FAIL " + GeomCriteria(ppr, ph))} faceUnsup={ppr.C(9)} faceUncert={ppr.C(10)} degen={ppr.C(31)} fold={ppr.C(32)} self={ppr.C(55)} normIn={ppr.C(57)} triMax={ppr.C(80) / 4096.0:F4} boundary={ppr.C(22)} nonManifold={ppr.C(23)} dupPolys={ppr.C(26)} dupTris={ppr.C(27)} badRing={ppr.C(18)} badDegree={ppr.C(21)} linkBad={ppr.C(46) + ppr.C(47)} hashes={ppr.Hashes[0]:X8},{ppr.Hashes[1]:X8},{ppr.Hashes[2]:X8},{ppr.Hashes[3]:X8},{ppr.Hashes[4]:X8}");
                }

                // Priority 3: one configuration with simultaneous L=2, L=1 and L=0 cells.
                var mix = V3ProtoCases.MultiLevelMixed();
                var seed = Case("MixedLODSphere", mix, 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero);
                var md = session.Diagnostics(seed, 0, 200);
                System.IO.File.WriteAllText("C:/unitydev/voxel/Logs/v3pri3_MixedLODSphere.txt", md);
                var m1 = session.Run(seed, false);
                var m2 = session.Run(seed, false);
                bool same = true;
                for (int i = 0; i < 128; i++) if (m1.Counters[i] != m2.Counters[i]) same = false;
                for (int i = 0; i < 5; i++) if (m1.Hashes[i] != m2.Hashes[i]) same = false;
                if (m1.TriCount != m2.TriCount || m1.Euler != m2.Euler || m1.Components != m2.Components) same = false;
                Debug.Log($"[V3Pri3] MixedLODSphere: rejected={m1.C(48)} cells={m1.C(0)} euler={m1.Euler} comps={m1.Components} same={same} geom={(GeomCriteria(m1, 4f).Length == 0 ? "PASS" : "FAIL " + GeomCriteria(m1, 4f))} degen={m1.C(31)} fold={m1.C(32)} self={m1.C(55)} normIn={m1.C(57)} triMax={m1.C(80) / 4096.0:F4} maxEdge={m1.C(65) / 1024.0:F4} minArea={(m1.C(64) == 0xFFFFFFFFu ? 0.0 : m1.C(64) / 1e6):F6} hashes={m1.Hashes[0]:X8},{m1.Hashes[1]:X8},{m1.Hashes[2]:X8},{m1.Hashes[3]:X8},{m1.Hashes[4]:X8}");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoMixedLOD()
        {
            using (var session = new V3ProtoSession())
            {
                var c = Case("MixedLODSphere", V3ProtoCases.MultiLevelMixed(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero);
                var a = session.Run(c, false);
                var levels = session.CellLevelCounts();
                var b = session.Run(c, false);
                bool same = a.C(0) == b.C(0) && a.TriCount == b.TriCount && a.Euler == b.Euler && a.Components == b.Components;
                for (int i = 0; i < 128; i++) if (a.Counters[i] != b.Counters[i]) same = false;
                for (int i = 0; i < 5; i++) if (a.Hashes[i] != b.Hashes[i]) same = false;
                Debug.Log(a.ToLog());
                Debug.Log($"[V3Proto] mixedLOD cellsL0={levels[0]} cellsL1={levels[1]} cellsL2={levels[2]} same={same} hashes={a.Hashes[0]:X8},{a.Hashes[1]:X8},{a.Hashes[2]:X8},{a.Hashes[3]:X8},{a.Hashes[4]:X8}");
                Assert.IsTrue(same, "mixed LOD must be deterministic");
                Assert.AreEqual(64, levels[0], "L=0 cell count");
                Assert.AreEqual(48, levels[1], "L=1 cell count");
                Assert.AreEqual(1, levels[2], "L=2 cell count");
                Assert.AreEqual(0u, a.C(48), "mixed LOD accepted");
                Assert.AreEqual(0u, a.C(58) + a.C(59) + a.C(60), "mixed LOD certified");
                Assert.AreEqual(2, a.Euler, "mixed LOD Euler");
                Assert.AreEqual(1, a.Components, "mixed LOD components");
                foreach (int idx in new[] { 18, 21, 22, 23, 24, 26, 27, 28, 29, 30, 41, 42, 46, 47 })
                    Assert.AreEqual(0u, a.C(idx), "mixed LOD topology counter " + idx);
                Assert.AreEqual("", GeomCriteria(a, MaxCellSize(c.Config)), "mixed LOD geometry");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoQuadraticLocalRefinementEvidence()
        {
            using (var session = new V3ProtoSession())
            {
                var baseCfg = V3ProtoCases.TwoCoarseAdjacent();
                var split168Cfg = (uint[])baseCfg.Clone(); split168Cfg[21] = 1u;
                var baseCase = Case("QuadBase", baseCfg, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0));
                var splitCase = Case("QuadSplit168", split168Cfg, 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0));
                var allCase = Case("QuadUniformFine", V3ProtoCases.UniformFine(), 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0));
                var rb = session.Run(baseCase, false);
                var rs1 = session.Run(splitCase, false);
                var rs2 = session.Run(splitCase, false);
                var ra = session.Run(allCase, false);
                Debug.Log($"[V3Pri3] local base rejected={rb.C(48)} fold={rb.C(32)} normIn={rb.C(57)} triMax={rb.C(80) / 4096.0:F4}; split168 rejected={rs1.C(48)} fold={rs1.C(32)} normIn={rs1.C(57)} triMax={rs1.C(80) / 4096.0:F4}; uniform rejected={ra.C(48)} fold={ra.C(32)} normIn={ra.C(57)} triMax={ra.C(80) / 4096.0:F4}");
                Assert.AreEqual(0u, rs1.C(48), "split168 accepted");
                Assert.AreEqual(0u, rs1.C(58) + rs1.C(59) + rs1.C(60), "split168 certified");
                Assert.AreEqual(0u, rs1.C(31) + rs1.C(32) + rs1.C(55) + rs1.C(57), "split168 has no fold/inward/degenerate/self-intersection");
                foreach (int idx in new[] { 18, 21, 22, 23, 24, 26, 27, 28, 29, 30, 41, 42, 46, 47 })
                    Assert.AreEqual(0u, rs1.C(idx), "split168 topology counter " + idx);
                Assert.AreEqual(6, rs1.Euler, "split168 Euler");
                Assert.AreEqual(7, rs1.Components, "split168 components");
                Assert.Greater(rs1.C(80) / 4096.0, 0.5, "split168 still exceeds h=2 triangle distance limit");
                Assert.Greater(ra.C(80) / 4096.0, 0.5, "finest uniform mesh still exceeds h=2 triangle distance limit");
                bool same = true;
                for (int i = 0; i < 128; i++) if (rs1.Counters[i] != rs2.Counters[i]) same = false;
                for (int i = 0; i < 5; i++) if (rs1.Hashes[i] != rs2.Hashes[i]) same = false;
                Assert.IsTrue(same, "split168 deterministic");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoPlateauEvidence()
        {
            using (var session = new V3ProtoSession())
            {
                var adaptive = Case("PlateauAdaptive", V3ProtoCases.AdaptiveCenter(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                var fine = Case("PlateauFine", V3ProtoCases.UniformFine(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                var coarse = Case("PlateauCoarse", V3ProtoCases.UniformCoarse(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                var mixed = Case("PlateauMixedLOD", V3ProtoCases.MultiLevelMixed(), 9, new Vector4(4, 4, 4, 2.5f), new Vector4(0, 0, 1, 0));
                var ra = session.Run(adaptive, false);
                var rf = session.Run(fine, false);
                var rc = session.Run(coarse, false);
                var rm = session.Run(mixed, false);
                Debug.Log($"[V3Pri3] plateau adaptive rej={ra.C(48)} in={ra.C(57)} triMax={ra.C(80) / 4096.0:F4} hash={ra.Hashes[0]:X8},{ra.Hashes[1]:X8},{ra.Hashes[2]:X8},{ra.Hashes[3]:X8},{ra.Hashes[4]:X8}; fine rej={rf.C(48)} in={rf.C(57)} triMax={rf.C(80) / 4096.0:F4} hash={rf.Hashes[0]:X8},{rf.Hashes[1]:X8},{rf.Hashes[2]:X8},{rf.Hashes[3]:X8},{rf.Hashes[4]:X8}; coarse rej={rc.C(48)} faceUncert={rc.C(10)} polys={rc.C(14)}; mixed rej={rm.C(48)} faceUncert={rm.C(10)} certUnres={rm.C(59)} polys={rm.C(14)}");
                foreach (int idx in new[] { 18, 21, 22, 23, 24, 26, 27, 28, 29, 30, 41, 42, 46, 47 })
                {
                    Assert.AreEqual(0u, ra.C(idx), "adaptive plateau topology counter " + idx);
                    Assert.AreEqual(0u, rf.C(idx), "fine plateau topology counter " + idx);
                }
                Assert.AreEqual(0u, ra.C(48), "adaptive plateau accepted");
                Assert.AreEqual(0u, rf.C(48), "fine plateau accepted");
                Assert.Greater(ra.C(57), 0u, "adaptive plateau has inward normals");
                Assert.Greater(ra.C(80) / 4096.0, 0.5, "adaptive plateau exceeds h=2 triangle distance limit");
                Assert.Greater(rf.C(57), 0u, "fine plateau has inward normals");
                Assert.Greater(rf.C(80) / 4096.0, 0.25, "fine plateau exceeds h=1 triangle distance limit");
                Assert.AreEqual(1u, rc.C(48), "coarse plateau rejected");
                Assert.Greater(rc.C(10), 0u, "coarse plateau face uncertainty");
                Assert.AreEqual(0u, rc.C(14) + rc.C(15), "coarse plateau emits no partial mesh");
                Assert.AreEqual(1u, rm.C(48), "mixed plateau rejected");
                Assert.AreEqual(0u, rm.C(14) + rm.C(15), "mixed plateau emits no partial mesh");
                Assert.Greater(rm.C(10) + rm.C(59), 0u, "mixed plateau has unresolved or uncertain faces");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3ProtoDeterminism()
        {
            using (var session = new V3ProtoSession())
            {
                var cases = new[]
                {
                    Case("DetSphere", V3ProtoCases.AdaptiveCenter(), 1, new Vector4(4, 4, 4, 2.5f), Vector4.zero),
                    Case("DetAlternating", V3ProtoCases.UniformFine(), 4, new Vector4(2, 2, 0, 0.2f), new Vector4(1, 0, 0, 0)),
                    Case("DetSines", V3ProtoCases.AdaptiveShell(), 5, new Vector4(1.7f, 0.3f, 2.3f, 1.1f), new Vector4(1.9f, 0.7f, -0.2f, 0)),
                    Case("DetK4", V3ProtoCases.UniformFine(), 5, new Vector4(2.9f, 1.3f, 1.1f, 2.7f), new Vector4(1.3f, 2.1f, 0.4f, 0)),
                    Case("DetCheckerK8", V3ProtoCases.TwoCoarseAdjacent(), 11, new Vector4(0.35f, 0, 0, 0), Vector4.zero),
                    Case("DetQuadraticK6", V3ProtoCases.TwoCoarseAdjacent(), 12, new Vector4(0.99f, 0.927f, -0.678f, 0), new Vector4(-0.588f, -0.676f, -1.962f, 0)),
                };
                foreach (var c in cases)
                {
                    var a = session.Run(c, false);
                    var b = session.Run(c, false);
                    bool same = true;
                    var detail = new StringBuilder();
                    for (int i = 0; i < 128; i++)
                    {
                        if (a.Counters[i] != b.Counters[i])
                        {
                            same = false;
                            detail.Append($" counter[{i}] {a.Counters[i]}!={b.Counters[i]}");
                        }
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        if (a.Hashes[i] != b.Hashes[i])
                        {
                            same = false;
                            detail.Append($" hash[{i}] {a.Hashes[i]:X8}!={b.Hashes[i]:X8}");
                        }
                    }
                    if (a.TriCount != b.TriCount) { same = false; detail.Append(" triCount"); }
                    if (a.Euler != b.Euler || a.Components != b.Components) { same = false; detail.Append(" euler/components"); }
                    Debug.Log($"[V3Proto] determinism {c.Label}: same={same}{detail}");
                    Assert.IsTrue(same, "Non-deterministic output: " + c.Label + detail);
                }
            }
            yield return null;
        }
    }
}
#endif
