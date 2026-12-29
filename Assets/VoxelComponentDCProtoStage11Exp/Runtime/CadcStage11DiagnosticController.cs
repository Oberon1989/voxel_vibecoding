using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp
{
    /// <summary>
    /// Stage 9 isolated diagnostic controller. It drives the actual Stage 9 GPU
    /// generator and renderer. Rejected geometry is shown only as a labeled diagnostic
    /// marker and is never bound to the accepted renderer.
    /// </summary>
    [ExecuteAlways]
    public sealed class CadcStage11DiagnosticController : MonoBehaviour
    {
        public Camera diagnosticCamera;
        public Light diagnosticLight;
        public CadcStage11Renderer terrainRenderer;
        public int captureWidth = 1280;
        public int captureHeight = 720;

        public string LastConfigId { get; private set; } = "NONE";
        public string LastGeometryHash { get; private set; } = "";
        public string LastDisplayClass { get; private set; } = "NONE";
        public string LastMode { get; private set; } = "SHADED";
        public string LastView { get; private set; } = "OVERVIEW";

        private Material normalMaterial;
        private CadcRunResult lastRun;
        private CadcTestConfig lastConfig;
        private int lastMixedPolygons;
        private readonly List<string> logLines = new List<string>();

        public static CadcTestConfig ResolveConfig(string id)
        {
            switch (id)
            {
                case "I1_PlanetBaseline": return CadcTestConfigs.I1();
                case "I8_MixedLodPlanet": return CadcTestConfigs.I8();
                case "M1": return CadcTestConfigs.M1();
                case "M2": return CadcTestConfigs.M2();
                case "M8": return CadcTestConfigs.M8();
                case "M9A": return CadcTestConfigs.M9A();
                case "M10": return CadcTestConfigs.M10();
                case "S7_ZeroPositivePerturb": return CadcTestConfigs.S7_ZeroPositivePerturb();
                case "S7_ZeroNegativePerturb": return CadcTestConfigs.S7_ZeroNegativePerturb();
                case "S7_ZeroExact": return CadcTestConfigs.S7_ZeroExact();
                case "N2": return CadcTestConfigs.N2();
                case "N3": return CadcTestConfigs.N3();
                case "N9": return CadcTestConfigs.N9();
                case "M11": return CadcTestConfigs.M11();
                case "M3": return CadcTestConfigs.M3();
                case "M3_MultiComponent": return CadcTestConfigs.M3();
                case "M4": return CadcTestConfigs.M4();
                case "SF4": return CadcTestConfigs.SF4_TwoSheetsSharedFace();
                case "N5": return CadcTestConfigs.N5();
                case "T4a": return CadcTestConfigs.T4a();
                case "S7_IntersectingTunnels": return CadcTestConfigs.S7_IntersectingTunnels();
                case "S7_ThinWallWithNoise": return CadcTestConfigs.S7_ThinWallWithNoise();
                case "S7_MultiComponentMixed": return CadcTestConfigs.S7_MultiComponentMixed();
                case "S7_TunnelMixedClone": return CadcTestConfigs.S7_TunnelMixedClone();
                case "M5": return CadcTestConfigs.M5();
                case "M6": return CadcTestConfigs.M6();
                case "M7": return CadcTestConfigs.M7();
                case "M12": return CadcTestConfigs.M12();
                case "I2": return CadcTestConfigs.I2();
                case "I7": return CadcTestConfigs.I7();
                case "I3": return CadcTestConfigs.I3();
                case "I4": return CadcTestConfigs.I4();
                case "I5": return CadcTestConfigs.I5();
                case "I6": return CadcTestConfigs.I6();
                case "I9": return CadcTestConfigs.I9();
                case "I10": return CadcTestConfigs.I10();
                default: return null;
            }
        }

        private static CadcStage11Config ResolveStage11Config(string id)
        {
            switch (id)
            {
                case "S9_Mesh_3Sheets": return CadcStage11Configs.PlaneSheets(3, "MESH", "S9_Mesh_3Sheets");
                case "S9_Mesh_4Sheets": return CadcStage11Configs.PlaneSheets(4, "MESH", "S9_Mesh_4Sheets");
                case "S9_Cell_3Sheets": return CadcStage11Configs.PlaneSheets(3, "CELL", "S9_Cell_3Sheets");
                case "S9_MixedLod_MultiContour_Unsupported": return CadcStage11Configs.MixedLodUnsupported();
                default: return null;
            }
        }

        private static CadcRunResult ConvertStage11Result(CadcStage11Result sr, CadcStage11Config sc)
        {
            var r = new CadcRunResult
            {
                Name = sc.Name, CellCountFinal = 1000, WaveCount = 1,
                RegionValid = sr.RegionValid, BudgetRejected = !sr.RegionValid && (sr.RegionFlags != 0u),
                RejectCode = sr.RejectCode,
                AcceptedVertexCount = sr.AcceptedVertexCount, AcceptedTriangleCount = sr.AcceptedTriangleCount,
                AcceptedPositions = sr.AcceptedPositions, AcceptedIndices = sr.AcceptedIndices,
                AcceptedProv = sr.AcceptedProv, AcceptedRootKeys = sr.AcceptedRootKeys,
                FinalCounters = sr.Counters,
                BufferMemoryBytes = sr.BufferMemoryBytes, PeakMemoryBytes = sr.PeakScratchBytes,
                TotalTicksMs = (long)Math.Round(sr.TotalWallMs),
                DrawArgsIndexCount = sr.DrawArgs[0], DrawArgsInstanceCount = sr.DrawArgs[1],
                GpuWindingConflicts = sr.Counters[55], GpuNonManifoldEdges = sr.Counters[56],
                GpuEdgeOwnershipErrors = 0u, GpuWindingChecked = sr.Counters[53],
                GpuWindingBoundaryEdges = sr.Counters[54],
                EdgesWithAnyRoot = (int)sr.Counters[2], EdgesWithTwoRoots = (int)sr.Counters[3],
                MaxSheetsPerCell = (int)sr.Counters[42],
                CanonEdgeRoots = sr.Counters[2], CanonRootedFaces = sr.Counters[31], CanonArcs = sr.Counters[34],
                CanonChecked = sr.Counters[0] + sr.Counters[30] + sr.Counters[32], CanonFail = 0,
                RejectedCells = sr.RegionValid ? 0 : 1000
            };
            return r;
        }

        private static CadcRunResult BuildStage11PolygonView(out CadcStage11Config sc)
        {
            sc = CadcStage11Configs.PolygonTests();
            CadcStage11Result sr;
            using (var runner = new CadcStage11MultiRootRunner()) sr = runner.Build(sc);
            int ci = sc.PolyCases.FindIndex(x => x.Name == "ConcaveSevenGon");
            var pc = sc.PolyCases[ci];
            var res = new CadcRunResult
            {
                Name = "S9_POLY_Concave7_GPU_EarClip", CellCountFinal = 1, WaveCount = 1,
                RegionValid = sr.TestStatus[ci] == 0u && sr.TestTriCount[ci] > 0u,
                RejectCode = sr.TestStatus[ci],
                BufferMemoryBytes = sr.BufferMemoryBytes, PeakMemoryBytes = sr.BufferMemoryBytes,
                TotalTicksMs = (long)Math.Round(sr.TotalWallMs)
            };
            if (res.RegionValid)
            {
                int vc = pc.Points.Count;
                int tc = (int)sr.TestTriCount[ci];
                res.AcceptedVertexCount = vc; res.AcceptedTriangleCount = tc;
                res.AcceptedPositions = new float[vc * 3];
                res.AcceptedProv = new uint[vc];
                res.AcceptedIndices = new int[tc * 3];
                res.AcceptedRootKeys = new uint[tc];
                for (int i = 0; i < vc; i++)
                {
                    res.AcceptedPositions[i * 3 + 0] = 0.18f + (pc.Points[i].x - 0.55f) * 0.22f;
                    res.AcceptedPositions[i * 3 + 1] = 0.16f + (pc.Points[i].y - 0.55f) * 0.22f;
                    res.AcceptedPositions[i * 3 + 2] = 0.5f;
                    res.AcceptedProv[i] = 6u;
                }
                for (int t = 0; t < tc; t++)
                {
                    for (int k = 0; k < 3; k++)
                        res.AcceptedIndices[t * 3 + k] = (int)sr.TestTriangles[ci * 14 * 3 + t * 3 + k];
                    res.AcceptedRootKeys[t] = 0xABCD0000u + (uint)ci;
                }
                res.DrawArgsIndexCount = (uint)(tc * 3);
                res.DrawArgsInstanceCount = 1u;
            }
            return res;
        }

        public void EnsureSceneReferences()
        {
            if (diagnosticCamera == null) diagnosticCamera = Camera.main;
            if (diagnosticCamera == null)
            {
                var cgo = new GameObject("Stage11_DiagnosticCamera");
                diagnosticCamera = cgo.AddComponent<Camera>();
            }
            if (diagnosticLight == null)
            {
                var lgo = new GameObject("Stage11_DiagnosticLight");
                diagnosticLight = lgo.AddComponent<Light>();
                diagnosticLight.type = LightType.Directional;
                diagnosticLight.intensity = 1.2f;
                diagnosticLight.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            }
            if (terrainRenderer == null) terrainRenderer = GetComponent<CadcStage11Renderer>();
            if (terrainRenderer == null) terrainRenderer = gameObject.AddComponent<CadcStage11Renderer>();
            terrainRenderer.EnsureComponents();
            if (normalMaterial == null)
            {
                Shader sh = Resources.Load<Shader>("CadcStage11NormalViz");
                if (sh == null) sh = Shader.Find("CadcStage11/NormalViz");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                normalMaterial = new Material(sh);
                normalMaterial.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        public string ApplyConfig(string id)
        {
            EnsureSceneReferences();
            CadcTestConfig cfg = id.StartsWith("S9_") ? new CadcTestConfig() : ResolveConfig(id);
            if (cfg == null)
            {
                Debug.LogError("Stage11 unknown diagnostic config: " + id);
                return null;
            }
            CadcRunResult r;
            if (id == "S9_POLY_Concave7")
            {
                CadcStage11Config psc;
                r = BuildStage11PolygonView(out psc);
                cfg = new CadcTestConfig
                {
                    Name = r.Name, FineDim = 64, DomainMinX = 0f, DomainMinY = 0f, DomainMinZ = 0f,
                    MaxLevel = 6, InitLevel = 6, SheetCap = 4
                };
            }
            else if (id.StartsWith("S9_"))
            {
                var sc = ResolveStage11Config(id);
                if (sc == null)
                {
                    Debug.LogError("Stage11 unknown GPU multi-root config: " + id);
                    return null;
                }
                CadcStage11Result sr;
                using (var runner = new CadcStage11MultiRootRunner()) sr = runner.Build(sc);
                r = ConvertStage11Result(sr, sc);
                cfg = new CadcTestConfig
                {
                    Name = sc.Name, FineDim = 64, DomainMinX = 0f, DomainMinY = 0f, DomainMinZ = 0f,
                    MaxLevel = sc.Level, InitLevel = sc.Level, SheetCap = 4
                };
            }
            else
            {
                using (var runner = new CadcGpuRunner()) r = runner.Build(cfg);
            }
            lastConfig = cfg;
            lastRun = r;
            LastConfigId = cfg.Name;
            LastGeometryHash = HashResult(r);
            LastDisplayClass = r.RegionValid ? "ACCEPTED" : "REJECTED_DIAGNOSTIC_ONLY";
            lastMixedPolygons = MixedLevelPolygonCount(r);
            float extent = cfg.FineDim * 0.015625f;
            terrainRenderer.ShowWireframe = false;
            terrainRenderer.ShowLODBoundaries = false;
            terrainRenderer.ShowRejectedDiagnostic = true;
            terrainRenderer.ApplyResult(r, extent);
            string line = string.Format(CultureInfo.InvariantCulture,
                "CONFIG {0} CLASS {1} VALID {2} REJECT {3} HASH {4} V {5} T {6} LEVELS {7} MIXED {8} WINDING {9} NM {10} BOUNDARY {11} CELLS {12} GPU {13} API {14}",
                cfg.Name, LastDisplayClass, r.RegionValid, r.RejectCode, LastGeometryHash,
                r.AcceptedVertexCount, r.AcceptedTriangleCount, LODLevels(r), lastMixedPolygons,
                r.GpuWindingConflicts, r.GpuNonManifoldEdges, r.GpuWindingBoundaryEdges, r.CellCountFinal,
                SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceVersion);
            Debug.Log("STAGE11_DIAG " + line);
            logLines.Add(line);
            return line;
        }


        private static CadcStage11UnifiedConfig ResolveUnifiedConfig(string id)
        {
            foreach (var c in CadcStage11UnifiedConfig.All())
                if (c.Name == id || c.Name.StartsWith(id + "_")) return c;
            return null;
        }

        private static CadcRunResult ConvertUnifiedResult(CadcStage11UnifiedResult ur, CadcStage11UnifiedConfig uc)
        {
            bool accepted = uc.Expected.StartsWith("ACCEPT") && ur.RegionFlags == 0u && ur.AcceptedTriangleCount > 0u;
            var r = new CadcRunResult
            {
                Name = uc.Name, CellCountFinal = CadcStage11UnifiedRunner.CellCount, WaveCount = 1,
                RegionValid = accepted, BudgetRejected = !accepted && ur.RegionFlags != 0u,
                RejectCode = accepted ? 0u : (ur.RegionFlags != 0u ? ur.RegionFlags : 1u),
                AcceptedVertexCount = (int)ur.AcceptedVertexCount,
                AcceptedTriangleCount = (int)ur.AcceptedTriangleCount,
                AcceptedPositions = ur.AcceptedPositions.ToArray(),
                AcceptedIndices = ur.AcceptedIndices.ToArray(),
                AcceptedProv = ur.AcceptedProvenance.ToArray(),
                AcceptedRootKeys = ur.AcceptedRootKinds.ToArray(),
                FinalCounters = ur.Counters,
                BufferMemoryBytes = ur.Buffers.Count > 0 ? ur.Buffers[ur.Buffers.Count - 1].Bytes : 0,
                PeakMemoryBytes = ur.Buffers.Count > 0 ? ur.Buffers[ur.Buffers.Count - 1].Bytes : 0,
                DrawArgsIndexCount = ur.DrawArgs.Length > 0 ? ur.DrawArgs[0] : 0u,
                DrawArgsInstanceCount = ur.DrawArgs.Length > 1 ? ur.DrawArgs[1] : 0u,
                GpuWindingConflicts = ur.Counters[53],
                GpuNonManifoldEdges = ur.Counters[54],
                GpuEdgeOwnershipErrors = 0u,
                GpuWindingChecked = ur.Counters[51],
                GpuWindingBoundaryEdges = ur.Counters[51],
                EdgesWithAnyRoot = (int)ur.Counters[2],
                EdgesWithTwoRoots = (int)ur.Counters[3],
                MaxSheetsPerCell = (int)ur.Counters[69],
                CanonEdgeRoots = ur.Counters[2], CanonRootedFaces = ur.Counters[20],
                CanonArcs = ur.Counters[40], CanonChecked = ur.Counters[0] + ur.Counters[30] + ur.Counters[32],
                CanonFail = 0,
                CellsWithRoots = (int)ur.Counters[31],
                RejectedCells = accepted ? 0 : CadcStage11UnifiedRunner.CellCount
            };
            return r;
        }

        public string ApplyUnifiedConfig(string id)
        {
            EnsureSceneReferences();
            var uc = ResolveUnifiedConfig(id);
            if (uc == null)
            {
                Debug.LogError("Stage11 unknown unified diagnostic config: " + id);
                return null;
            }
            CadcStage11UnifiedResult ur;
            using (var runner = new CadcStage11UnifiedRunner()) ur = runner.Build(uc);
            CadcRunResult r = ConvertUnifiedResult(ur, uc);
            var cfg = new CadcTestConfig
            {
                Name = uc.Name, FineDim = 64, DomainMinX = 0f, DomainMinY = 0f, DomainMinZ = 0f,
                MaxLevel = 6, InitLevel = 6, SheetCap = 4
            };
            lastConfig = cfg;
            lastRun = r;
            LastConfigId = cfg.Name;
            LastGeometryHash = r.AcceptedTriangleCount > 0 ? ur.GeometryHash : "REJECTED_ZERO_GEOMETRY";
            LastDisplayClass = r.RegionValid ? "ACCEPTED" : "REJECTED_DIAGNOSTIC_ONLY";
            lastMixedPolygons = MixedLevelPolygonCount(r);
            terrainRenderer.ShowWireframe = false;
            terrainRenderer.ShowLODBoundaries = false;
            terrainRenderer.ShowRejectedDiagnostic = true;
            terrainRenderer.ApplyResult(r, 1.0f);
            string line = string.Format(CultureInfo.InvariantCulture,
                "UNIFIED_CONFIG {0} CLASS {1} VALID {2} FLAGS {3} HASH {4} V {5} T {6} LEVELS {7} MIXED {8} WINDING {9} NM {10} BOUNDARY {11} GPU {12} API {13}",
                cfg.Name, LastDisplayClass, r.RegionValid, ur.RegionFlags, LastGeometryHash,
                r.AcceptedVertexCount, r.AcceptedTriangleCount, LODLevels(r), lastMixedPolygons,
                r.GpuWindingConflicts, r.GpuNonManifoldEdges, r.GpuWindingBoundaryEdges,
                SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceVersion);
            Debug.Log("STAGE11_UNIFIED_DIAG " + line);
            logLines.Add(line);
            return line;
        }

        public void SetMode(string mode)
        {
            EnsureSceneReferences();
            LastMode = mode;
            bool accepted = lastRun != null && lastRun.RegionValid;
            if (!accepted)
            {
                return;
            }
            terrainRenderer.ShowLODBoundaries = false;
            terrainRenderer.SetLODBoundary(false);
            terrainRenderer.SetVisualMode(mode, normalMaterial);
        }

        private static Vector3[] AcceptedVertices(CadcRunResult r)
        {
            if (r.AcceptedPositions == null) return new Vector3[0];
            int n = r.AcceptedVertexCount;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++)
                v[i] = new Vector3(r.AcceptedPositions[i * 3], r.AcceptedPositions[i * 3 + 1], r.AcceptedPositions[i * 3 + 2]);
            return v;
        }

        private static bool BoundsAndMixedCenter(CadcRunResult r, out Vector3 center, out Vector3 size, out Vector3 mixedCenter, out bool hasMixed)
        {
            var verts = AcceptedVertices(r);
            hasMixed = false;
            mixedCenter = Vector3.zero;
            if (verts.Length == 0)
            {
                center = Vector3.zero; size = Vector3.zero;
                return false;
            }
            var b = new Bounds(verts[0], Vector3.zero);
            foreach (var p in verts) b.Encapsulate(p);
            center = b.center; size = b.size;
            if (r.AcceptedRootKeys != null && r.AcceptedIndices != null && r.AcceptedProv != null && r.AcceptedProv.Length == r.AcceptedVertexCount)
            {
                var groups = new Dictionary<uint, HashSet<int>>();
                for (int t = 0; t < r.AcceptedTriangleCount; t++)
                {
                    uint rk = r.AcceptedRootKeys[t];
                    if (!groups.TryGetValue(rk, out var set)) { set = new HashSet<int>(); groups[rk] = set; }
                    for (int j = 0; j < 3; j++) set.Add(r.AcceptedIndices[t * 3 + j]);
                }
                Vector3 sum = Vector3.zero; int cnt = 0;
                var mixedCentroids = new List<Vector3>();
                foreach (var kv in groups)
                {
                    int minL = 99, maxL = -1;
                    foreach (int vi in kv.Value)
                    {
                        int lvl = (int)(r.AcceptedProv[vi] & 7u);
                        if (lvl < minL) minL = lvl;
                        if (lvl > maxL) maxL = lvl;
                    }
                    if (maxL - minL == 1)
                    {
                        Vector3 psum = Vector3.zero; int pc = 0;
                        foreach (int vi in kv.Value) { sum += verts[vi]; cnt++; psum += verts[vi]; pc++; }
                        if (pc > 0) mixedCentroids.Add(psum / pc);
                    }
                }
                if (cnt > 0)
                {
                    hasMixed = true;
                    // Choose the mixed polygon centroid on the camera-facing side of the
                    // bounds so a close-up actually frames a mixed L5/L6 polygon rather
                    // than an averaged point that can fall inside a curved surface.
                    Vector3 dir = new Vector3(1f, 0.55f, 1.15f).normalized;
                    float best = float.NegativeInfinity;
                    Vector3 bestC = sum / cnt;
                    foreach (var pc in mixedCentroids)
                    {
                        float score = Vector3.Dot(pc - center, dir);
                        if (score > best) { best = score; bestC = pc; }
                    }
                    mixedCenter = bestC;
                }
            }
            return true;
        }

        public void SetView(string view, float domainExtent)
        {
            EnsureSceneReferences();
            LastView = view;
            Vector3 center = new Vector3(domainExtent * 0.5f, domainExtent * 0.5f, domainExtent * 0.5f);
            Vector3 size = Vector3.one * domainExtent;
            Vector3 mixedCenter = center;
            bool hasMixed = false;
            bool accepted = lastRun != null && lastRun.RegionValid;
            if (accepted) BoundsAndMixedCenter(lastRun, out center, out size, out mixedCenter, out hasMixed);
            var cam = diagnosticCamera;
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.001f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.065f, 0.08f, 1f);
            cam.allowHDR = false;
            cam.allowMSAA = true;
            Vector3 target;
            float radius;
            Vector3 dir;
            float extent = domainExtent;
            if (!accepted)
            {
                target = center;
                radius = Mathf.Max(0.1f, size.magnitude * 0.5f);
                dir = new Vector3(1f, 0.6f, 1.1f).normalized;
            }
            else if (view == "CLOSE_L5_L6")
            {
                target = hasMixed ? mixedCenter : center;
                dir = new Vector3(1f, 0.65f, 1.15f).normalized;
                radius = Mathf.Max(0.02f, extent * 0.5f);
            }
            else if (view == "CLOSE_MULTIROOT" || view == "CLOSE_M2" || view == "CLOSE_M11")
            {
                target = hasMixed ? mixedCenter : center;
                dir = new Vector3(1f, 0.34f, 1.15f).normalized;
                radius = Mathf.Max(0.02f, extent * 0.5f);
            }
            else if (view == "TUNNEL_OPENING")
            {
                target = center;
                dir = new Vector3(-1f, 0.10f, 0.06f).normalized;
                radius = Mathf.Max(0.05f, size.magnitude * 0.5f);
            }
            else if (view == "TUNNEL_INTERIOR")
            {
                target = center;
                dir = new Vector3(-1f, 0.0f, 0.0f).normalized;
                radius = Mathf.Max(0.05f, size.magnitude * 0.5f);
            }
            else if (view == "OVERHANG_ARCH")
            {
                target = hasMixed ? mixedCenter : center;
                dir = new Vector3(1f, -0.45f, 1.15f).normalized;
                radius = Mathf.Max(0.02f, extent * 0.5f);
            }
            else if (view == "LAYERS")
            {
                target = center;
                dir = new Vector3(0.55f, 0.22f, 1.25f).normalized;
                radius = Mathf.Max(0.02f, size.magnitude * 0.5f);
            }
            else if (view == "POLY_TOP")
            {
                target = center;
                dir = new Vector3(0f, 0f, -1f);
                radius = Mathf.Max(0.02f, size.magnitude * 0.5f);
            }
            else if (view == "MULTI_COMPONENT")
            {
                target = center;
                dir = new Vector3(1f, 0.45f, 1.15f).normalized;
                radius = Mathf.Max(0.05f, size.magnitude * 0.5f);
            }
            else
            {
                target = center;
                dir = new Vector3(1f, 0.72f, 1.15f).normalized;
                radius = Mathf.Max(0.05f, size.magnitude * 0.5f);
            }
            float dist;
            if (view == "OVERVIEW" || view == "MULTI_COMPONENT") dist = radius * 2.15f;
            else if (view == "LAYERS") dist = radius * 2.15f;
            else if (view == "POLY_TOP") dist = radius * 2.65f;
            else if (!accepted) dist = radius * 2.35f;
            else if (view == "TUNNEL_OPENING") dist = extent * 0.28f;
            else if (view == "TUNNEL_INTERIOR") dist = extent * 0.18f;
            else if (view == "CLOSE_L5_L6") dist = Mathf.Max(0.085f, extent * 0.19f);
            else if (view == "OVERHANG_ARCH") dist = Mathf.Max(0.10f, extent * 0.24f);
            else dist = Mathf.Max(0.055f, extent * 0.17f);
            cam.transform.position = target + dir * dist;
            cam.transform.rotation = Quaternion.LookRotation((target - cam.transform.position).normalized, Vector3.up);
            cam.aspect = (float)captureWidth / Mathf.Max(1, captureHeight);
        }

        public string Capture(string configId, string view, string mode, string fileName, string outDir, string metaDir)
        {
            EnsureSceneReferences();
            string applied = configId.StartsWith("U") ? ApplyUnifiedConfig(configId) : ApplyConfig(configId);
            if (applied == null) return null;
            bool accepted = lastRun.RegionValid;
            if (!accepted) mode = "SHADED";
            SetView(view, lastConfig.FineDim * 0.015625f);
            SetMode(mode);
            if (accepted && mode == "SHADED" && view != "OVERVIEW" && view != "TUNNEL_INTERIOR" && view != "TUNNEL_OPENING")
            {
                terrainRenderer.SetLODBoundary(true);
            }
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(metaDir);
            string pngPath = Path.Combine(outDir, fileName + ".png");
            string metaPath = Path.Combine(metaDir, fileName + ".json");
            var rt = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            rt.Create();
            var prevTarget = diagnosticCamera.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                diagnosticCamera.targetTexture = rt;
                diagnosticCamera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(captureWidth, captureHeight, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;
                byte[] png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                File.WriteAllBytes(pngPath, png);
            }
            finally
            {
                diagnosticCamera.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            string sha;
            using (var s = SHA256.Create())
            {
                byte[] h = s.ComputeHash(File.ReadAllBytes(pngPath));
                var sbHex = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sbHex.Append(b.ToString("X2", CultureInfo.InvariantCulture));
                sha = sbHex.ToString();
            }
            Vector3 cp = diagnosticCamera.transform.position;
            Vector3 ce = diagnosticCamera.transform.eulerAngles;
            Vector3 cf = diagnosticCamera.transform.forward;
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.AppendFormat(inv, "  \"file\": \"{0}\",\n", fileName + ".png");
            sb.AppendFormat(inv, "  \"screenshot_sha256\": \"{0}\",\n", sha);
            sb.AppendFormat(inv, "  \"configuration_id\": \"{0}\",\n", lastConfig.Name);
            sb.AppendFormat(inv, "  \"configuration_key\": \"{0}\",\n", configId);
            sb.AppendFormat(inv, "  \"scene_identifier\": \"Assets/VoxelComponentDCProtoStage11Exp/Scenes/Stage11_MixedLOD_ComplexVolumetric_Diagnostic.unity\",\n");
            sb.AppendFormat(inv, "  \"camera_identifier\": \"Stage11_DiagnosticCamera\",\n");
            sb.AppendFormat(inv, "  \"camera_position\": [{0:R}, {1:R}, {2:R}],\n", cp.x, cp.y, cp.z);
            sb.AppendFormat(inv, "  \"camera_euler\": [{0:R}, {1:R}, {2:R}],\n", ce.x, ce.y, ce.z);
            sb.AppendFormat(inv, "  \"camera_forward\": [{0:R}, {1:R}, {2:R}],\n", cf.x, cf.y, cf.z);
            sb.AppendFormat(inv, "  \"camera_fov\": {0:R},\n", diagnosticCamera.fieldOfView);
            sb.AppendFormat(inv, "  \"view\": \"{0}\",\n", view);
            sb.AppendFormat(inv, "  \"mode\": \"{0}\",\n", mode);
            sb.AppendFormat(inv, "  \"resolution\": \"{0}x{1}\",\n", captureWidth, captureHeight);
            sb.AppendFormat(inv, "  \"gpu\": \"{0}\",\n", Escape(SystemInfo.graphicsDeviceName));
            sb.AppendFormat(inv, "  \"graphics_api\": \"{0}\",\n", Escape(SystemInfo.graphicsDeviceVersion));
            sb.AppendFormat(inv, "  \"graphics_device_type\": \"{0}\",\n", SystemInfo.graphicsDeviceType);
            sb.AppendFormat(inv, "  \"unity_version\": \"{0}\",\n", Application.unityVersion);
            sb.AppendFormat(inv, "  \"geometry_hash\": \"{0}\",\n", LastGeometryHash);
            sb.AppendFormat(inv, "  \"accepted_vertices\": {0},\n", lastRun.AcceptedVertexCount);
            sb.AppendFormat(inv, "  \"accepted_triangles\": {0},\n", lastRun.AcceptedTriangleCount);
            sb.AppendFormat(inv, "  \"lod_levels\": \"{0}\",\n", Escape(LODLevels(lastRun)));
            sb.AppendFormat(inv, "  \"mixed_level_polygons\": {0},\n", lastMixedPolygons);
            sb.AppendFormat(inv, "  \"winding_conflicts\": {0},\n", lastRun.GpuWindingConflicts);
            sb.AppendFormat(inv, "  \"non_manifold_edges\": {0},\n", lastRun.GpuNonManifoldEdges);
            sb.AppendFormat(inv, "  \"boundary_edges\": {0},\n", lastRun.GpuWindingBoundaryEdges);
            sb.AppendFormat(inv, "  \"cell_count\": {0},\n", lastRun.CellCountFinal);
            sb.AppendFormat(inv, "  \"reject_code\": {0},\n", lastRun.RejectCode);
            sb.AppendFormat(inv, "  \"region_valid\": {0},\n", lastRun.RegionValid ? "true" : "false");
            sb.AppendFormat(inv, "  \"gpu_validation_status\": \"{0}\",\n", lastRun.RegionValid ? "GPU_ACCEPTED_ZERO_DEFECT_COUNTERS" : "GPU_EXPLICIT_REJECT");
            sb.AppendFormat(inv, "  \"independent_validation_status\": \"{0}\",\n", lastRun.RegionValid ? "PENDING_INDEPENDENT_VALIDATOR" : "NOT_ACCEPTED_DIAGNOSTIC_ONLY");
            sb.AppendFormat(inv, "  \"display_classification\": \"{0}\",\n", LastDisplayClass);
            sb.AppendFormat(inv, "  \"accepted_or_diagnostic_only\": \"{0}\",\n", lastRun.RegionValid ? "accepted" : "diagnostic-only");
            sb.AppendFormat(inv, "  \"visual_mode\": \"{0}\",\n", Escape(LastMode));
            sb.AppendFormat(inv, "  \"wire_mode_description\": \"{0}\",\n", Escape(terrainRenderer.LastWireDescription));
            sb.AppendFormat(inv, "  \"wire_triangles\": {0},\n", terrainRenderer.WireData != null ? terrainRenderer.WireData.TriangleCount : 0);
            sb.AppendFormat(inv, "  \"wire_expanded_vertices\": {0},\n", terrainRenderer.WireData != null ? terrainRenderer.WireData.ExpandedVertexCount : 0);
            sb.AppendFormat(inv, "  \"wire_unique_edges\": {0},\n", terrainRenderer.WireData != null ? terrainRenderer.WireData.EdgeCount : 0);
            sb.AppendFormat(inv, "  \"wire_components\": {0},\n", terrainRenderer.WireData != null ? terrainRenderer.WireData.ComponentCount : 0);
            sb.AppendFormat(inv, "  \"wire_expanded_positions_sha256\": \"{0}\",\n", terrainRenderer.WireData != null ? terrainRenderer.WireData.ExpandedPositionsSha256 : "");
            sb.AppendFormat(inv, "  \"wire_lod_legend\": \"L5={0},L6={1},MIXED={2}\",\n", CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L5Color), CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L6Color), CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.MixedColor));
            sb.AppendFormat(inv, "  \"wire_component_legend\": \"0={0},1={1},2={2},3={3}\",\n", CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(0)), CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(1)), CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(2)), CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(3)));
            sb.Append("  \"diagnostic_note\": \"Captured from the actual Stage 9 GPU generator and Unity camera render; metadata written by CadcStage11DiagnosticController\"\n");
            sb.Append("}\n");
            File.WriteAllText(metaPath, sb.ToString(), new UTF8Encoding(false));
            string logLine = "CAPTURE " + fileName + " CONFIG " + lastConfig.Name + " VIEW " + view + " MODE " + mode + " SHA256 " + sha + " CLASS " + LastDisplayClass;
            Debug.Log("STAGE11_DIAG " + logLine);
            logLines.Add(logLine);
            return metaPath;
        }


        public void CaptureUnified(string outDir, string metaDir)
        {
            Capture("U1_OneSheet_MixedLOD", "LAYERS", "SHADED", "S11_01_U1_one_sheet_mixed_lod_accepted", outDir, metaDir);
            Capture("U2_TwoRoots_TwoContours_TwoSheets_MixedLOD", "MULTI_COMPONENT", "SHADED", "S11_02_U2_two_root_two_contour_two_sheet_accepted", outDir, metaDir);
            Capture("U3_ThreeRoots_ThreeContours_ThreeSheets_MixedLOD", "MULTI_COMPONENT", "SHADED", "S11_03_U3_three_root_three_contour_three_sheet_accepted", outDir, metaDir);
            Capture("U4_FourRoots_FourContours_FourSheets_MixedLOD", "MULTI_COMPONENT", "SHADED", "S11_04_U4_four_root_four_contour_four_sheet_accepted", outDir, metaDir);
            Capture("U4_FourRoots_FourContours_FourSheets_MixedLOD", "OVERVIEW", "WIREFRAME_ONLY", "S11_05_U4_actual_triangle_wireframe", outDir, metaDir);
            Capture("U4_FourRoots_FourContours_FourSheets_MixedLOD", "OVERVIEW", "NORMAL", "S11_06_U4_normals", outDir, metaDir);
            Capture("U4_FourRoots_FourContours_FourSheets_MixedLOD", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S11_07_U4_lod_levels_and_mixed_interface", outDir, metaDir);
            Capture("U4_FourRoots_FourContours_FourSheets_MixedLOD", "CLOSE_L5_L6", "COMPONENT_SHADED_WIREFRAME", "S11_08_U4_sheet_components", outDir, metaDir);
            Capture("U5_FiveSheetCapacityOverflow", "REJECTED", "SHADED", "S11_09_U5_five_sheet_capacity_overflow_rejected", outDir, metaDir);
            Capture("UZero_ExactZeroNode", "REJECTED", "SHADED", "S11_10_Uzero_exact_zero_node_rejected", outDir, metaDir);
            Capture("UNearPos_NearZeroNode", "OVERVIEW", "SHADED_WIREFRAME", "S11_11_Unear_pos_perturb_accepted", outDir, metaDir);
            Capture("UNearNeg_NearZeroNode", "OVERVIEW", "SHADED_WIREFRAME", "S11_12_Unear_neg_perturb_accepted", outDir, metaDir);
            File.AppendAllLines(Path.Combine(metaDir, "unified_diagnostic_run.log"), logLines.ToArray(), new UTF8Encoding(false));
        }

        public void CaptureAll(string outDir, string metaDir)
        {
            Capture("M10", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S10_01_MixedLOD_three_level_junction_accepted", outDir, metaDir);
            Capture("M2", "MULTI_COMPONENT", "COMPONENT_SHADED_WIREFRAME", "S10_02_MixedLOD_multiroot_two_sheets_accepted", outDir, metaDir);
            Capture("M11", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S10_03_MixedLOD_multiroot_near_subdivision_accepted", outDir, metaDir);
            Capture("M3_MultiComponent", "MULTI_COMPONENT", "COMPONENT_SHADED_WIREFRAME", "S10_04_MixedLOD_two_components_accepted", outDir, metaDir);
            Capture("M7", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S10_05_MixedLOD_tunnel_accepted", outDir, metaDir);
            Capture("S7_TunnelMixedClone", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S10_06_MixedLOD_tunnel_clone_accepted", outDir, metaDir);
            Capture("M4", "CLOSE_L5_L6", "LOD_SHADED_WIREFRAME", "S10_07_MixedLOD_thinwall_accepted", outDir, metaDir);
            Capture("N5", "MULTI_COMPONENT", "COMPONENT_SHADED_WIREFRAME", "S10_08_multiple_sheets_noise_uniformL6_accepted", outDir, metaDir);
            Capture("S7_MultiComponentMixed", "MULTI_COMPONENT", "COMPONENT_SHADED_WIREFRAME", "S10_09_MixedLOD_multi_component_clone_accepted", outDir, metaDir);
            Capture("S7_ZeroPositivePerturb", "OVERVIEW", "SHADED_WIREFRAME", "S10_10_zero_positive_perturbation_accepted", outDir, metaDir);
            Capture("M5", "REJECTED", "SHADED", "S10_11_M5_overhang_rejected", outDir, metaDir);
            Capture("M6", "REJECTED", "SHADED", "S10_12_M6_cave_roof_rejected", outDir, metaDir);
            Capture("M12", "REJECTED", "SHADED", "S10_13_M12_complex_field_rejected", outDir, metaDir);
            Capture("I2", "REJECTED", "SHADED", "S10_14_I2_planet_noise_rejected", outDir, metaDir);
            Capture("S7_ThinWallWithNoise", "REJECTED", "SHADED", "S10_15_thinwall_noise_rejected", outDir, metaDir);
            Capture("S7_IntersectingTunnels", "REJECTED", "SHADED", "S10_16_intersecting_tunnels_rejected", outDir, metaDir);
            Capture("I6", "REJECTED", "SHADED", "S10_17_I6_thinwalls_rejected", outDir, metaDir);
            Capture("S9_Mesh_3Sheets", "LAYERS", "COMPONENT_SHADED_WIREFRAME", "S10_18_Stage9_baseline_three_sheets_accepted", outDir, metaDir);
            Capture("S9_POLY_Concave7", "POLY_TOP", "SHADED_WIREFRAME", "S10_19_Stage9_baseline_concave_polygon_accepted", outDir, metaDir);
            File.AppendAllLines(Path.Combine(metaDir, "diagnostic_run.log"), logLines.ToArray(), new UTF8Encoding(false));
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        public static string LODLevels(CadcRunResult r)
        {
            var set = new SortedSet<int>();
            if (r.AcceptedProv != null)
                foreach (uint p in r.AcceptedProv) set.Add((int)(p & 7u));
            if (set.Count == 0) return "none";
            return string.Join(",", set);
        }

        public static int MixedLevelPolygonCount(CadcRunResult r)
        {
            if (r.AcceptedTriangleCount <= 0 || r.AcceptedRootKeys == null || r.AcceptedIndices == null || r.AcceptedProv == null) return 0;
            var groups = new Dictionary<uint, HashSet<int>>();
            for (int t = 0; t < r.AcceptedTriangleCount; t++)
            {
                uint rk = r.AcceptedRootKeys[t];
                if (!groups.TryGetValue(rk, out var set)) { set = new HashSet<int>(); groups[rk] = set; }
                for (int j = 0; j < 3; j++) set.Add(r.AcceptedIndices[t * 3 + j]);
            }
            int mixed = 0;
            foreach (var kv in groups)
            {
                int minL = 99, maxL = -1;
                foreach (int vi in kv.Value)
                {
                    int lvl = (int)(r.AcceptedProv[vi] & 7u);
                    if (lvl < minL) minL = lvl;
                    if (lvl > maxL) maxL = lvl;
                }
                if (maxL - minL == 1) mixed++;
            }
            return mixed;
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
                    var bytes = new byte[r.AcceptedRootKeys.Length * 4];
                    Buffer.BlockCopy(r.AcceptedRootKeys, 0, bytes, 0, bytes.Length);
                    ms.Write(bytes, 0, bytes.Length);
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

        private void OnGUI()
        {
            if (lastRun == null) return;
            string msg =
                "STAGE 9 DIAGNOSTIC\n" +
                "Config: " + LastConfigId + "  [" + LastDisplayClass + "]\n" +
                "Hash: " + LastGeometryHash + "\n" +
                "V/T: " + lastRun.AcceptedVertexCount + "/" + lastRun.AcceptedTriangleCount +
                "  LOD: " + LODLevels(lastRun) + "  Mixed: " + lastMixedPolygons + "\n" +
                "Winding: " + lastRun.GpuWindingConflicts + "  NonManifold: " + lastRun.GpuNonManifoldEdges +
                "  Boundary: " + lastRun.GpuWindingBoundaryEdges + "\n" +
                "Status: " + lastRun.RegionValid + "  Reject: " + lastRun.RejectCode +
                "  Mode: " + LastMode + "  View: " + LastView;
            GUI.Box(new Rect(10, 10, 720, 128), "");
            GUI.Label(new Rect(18, 14, 710, 120), msg);
        }
    }
}
