using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace VoxelTerrainDelivery.MultiRegion.Tests
{
    /// <summary>
    /// Geometry orientation, shading normal, undersampling and visual evidence tests
    /// for the remaining visual defects (dark patches and holes near sharp peaks).
    /// Writes only under Logs/TerrainDelivery/MultiRegion/GeometryFix so all previous
    /// CheckerboardFix and NoiseDetail evidence stays untouched.
    /// </summary>
    public sealed class GeometryVisualTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };

        static string OutRoot
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "GeometryFix")); }
        }

        sealed class ViewSpec
        {
            public string name;
            public MultiRegionRenderMode mode;
            public bool boundaries;
            public Vector3 position;
            public Vector3 lookAt;
            public float fov;
        }

        static readonly ViewSpec[] Views =
        {
            new ViewSpec { name = "wide_terrain", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(0f, 38f, -16f), lookAt = new Vector3(0f, 23.5f, 0f), fov = 55f },
            new ViewSpec { name = "closeup_surface", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-9.8f, 28.6f, -9.8f), lookAt = new Vector3(-6.2f, 24.6f, -6.2f), fov = 50f },
            new ViewSpec { name = "closeup_normals", mode = MultiRegionRenderMode.Normals, boundaries = false,
                position = new Vector3(-9.8f, 28.6f, -9.8f), lookAt = new Vector3(-6.2f, 24.6f, -6.2f), fov = 50f },
            new ViewSpec { name = "closeup_wireframe", mode = MultiRegionRenderMode.Wireframe, boundaries = false,
                position = new Vector3(-9.8f, 28.6f, -9.8f), lookAt = new Vector3(-6.2f, 24.6f, -6.2f), fov = 50f },
            new ViewSpec { name = "peaks_closeup", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-7.6f, 27.8f, -4.4f), lookAt = new Vector3(-4.2f, 24.6f, -0.8f), fov = 45f },
            new ViewSpec { name = "overhang_rocky", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-8.5f, 27.6f, 1.5f), lookAt = new Vector3(-4f, 25.2f, 1.5f), fov = 60f },
            new ViewSpec { name = "cave_interior", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-8.5f, 26.8f, -1.5f), lookAt = new Vector3(-4f, 24.2f, -1.5f), fov = 60f },
            new ViewSpec { name = "mixed_lod_boundary", mode = MultiRegionRenderMode.Wireframe, boundaries = true,
                position = new Vector3(-4f, 30f, -11f), lookAt = new Vector3(-4f, 24.4f, -3f), fov = 55f },
            new ViewSpec { name = "mixed_lod_boundary_shaded", mode = MultiRegionRenderMode.Shaded, boundaries = true,
                position = new Vector3(-4f, 30f, -11f), lookAt = new Vector3(-4f, 24.4f, -3f), fov = 55f }
        };

        static IEnumerator LoadBuiltScene()
        {
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Assert.IsNotNull(renderer, "Renderer missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Renderer did not build.");
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            if (controller != null)
            {
                controller.useManualInput = true;
                controller.cursorLockOnStart = false;
            }
            yield return null;
            yield return null;
        }

        static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        static void SetCamera(Camera cam, Vector3 position, Vector3 lookAt, float fov)
        {
            cam.transform.position = position;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - position).normalized, Vector3.up);
            cam.fieldOfView = fov;
        }

        static string Fmt(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);
        }

        static Color32[] CapturePng(RenderTexture source, string path, out float nonBgFraction)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Color32[] pixels = texture.GetPixels32();
            Color32 bg = pixels[(source.height - 1) * source.width];
            int nonBg = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (Math.Abs(p.r - bg.r) > 10 || Math.Abs(p.g - bg.g) > 10 || Math.Abs(p.b - bg.b) > 10) nonBg++;
            }
            nonBgFraction = pixels.Length > 0 ? (float)nonBg / pixels.Length : 0f;
            UnityEngine.Object.Destroy(texture);
            return pixels;
        }

        static bool IsBg(Color32 p, Color32 bg, int tol)
        {
            return Math.Abs(p.r - bg.r) <= tol && Math.Abs(p.g - bg.g) <= tol && Math.Abs(p.b - bg.b) <= tol;
        }

        class PixelStats
        {
            public float nonBgFraction;
            public int enclosedBgPixels;
            public int enclosedBgComponents;
            public int darkNonBgPixels;
            public double meanLuminanceNonBg;
        }

        static PixelStats AnalyzePixels(Color32[] pixels, int w, int h)
        {
            var st = new PixelStats();
            // GetPixels32 is bottom-up; the clear-color background sample is the top-left pixel of the image.
            Color32 bg = pixels[(h - 1) * w];
            int nonBg = 0;
            double lumSum = 0.0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (IsBg(p, bg, 8)) continue;
                nonBg++;
                double lum = 0.299 * p.r + 0.587 * p.g + 0.114 * p.b;
                lumSum += lum;
                if (lum < 35.0) st.darkNonBgPixels++;
            }
            st.nonBgFraction = (float)nonBg / pixels.Length;
            st.meanLuminanceNonBg = nonBg > 0 ? lumSum / nonBg : 0.0;
            // Flood fill background from image borders; remaining bg pixels are enclosed holes.
            bool[] visited = new bool[w * h];
            var q = new Queue<int>();
            for (int x = 0; x < w; x++)
            {
                int i0 = x, i1 = (h - 1) * w + x;
                if (!visited[i0] && IsBg(pixels[i0], bg, 8)) { visited[i0] = true; q.Enqueue(i0); }
                if (!visited[i1] && IsBg(pixels[i1], bg, 8)) { visited[i1] = true; q.Enqueue(i1); }
            }
            for (int y = 0; y < h; y++)
            {
                int i0 = y * w, i1 = y * w + (w - 1);
                if (!visited[i0] && IsBg(pixels[i0], bg, 8)) { visited[i0] = true; q.Enqueue(i0); }
                if (!visited[i1] && IsBg(pixels[i1], bg, 8)) { visited[i1] = true; q.Enqueue(i1); }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % w, y = i / w;
                if (x > 0) { int n = i - 1; if (!visited[n] && IsBg(pixels[n], bg, 8)) { visited[n] = true; q.Enqueue(n); } }
                if (x < w - 1) { int n = i + 1; if (!visited[n] && IsBg(pixels[n], bg, 8)) { visited[n] = true; q.Enqueue(n); } }
                if (y > 0) { int n = i - w; if (!visited[n] && IsBg(pixels[n], bg, 8)) { visited[n] = true; q.Enqueue(n); } }
                if (y < h - 1) { int n = i + w; if (!visited[n] && IsBg(pixels[n], bg, 8)) { visited[n] = true; q.Enqueue(n); } }
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (visited[i] || !IsBg(pixels[i], bg, 8)) continue;
                    st.enclosedBgPixels++;
                }
            }
            if (st.enclosedBgPixels > 0)
            {
                bool[] seen = new bool[w * h];
                for (int i = 0; i < w * h; i++)
                {
                    if (seen[i] || !IsBg(pixels[i], bg, 8) || visited[i]) continue;
                    st.enclosedBgComponents++;
                    var dq = new Queue<int>();
                    dq.Enqueue(i); seen[i] = true;
                    while (dq.Count > 0)
                    {
                        int c = dq.Dequeue();
                        int x = c % w, y = c / w;
                        if (x > 0) { int n = c - 1; if (!seen[n] && !visited[n] && IsBg(pixels[n], bg, 8)) { seen[n] = true; dq.Enqueue(n); } }
                        if (x < w - 1) { int n = c + 1; if (!seen[n] && !visited[n] && IsBg(pixels[n], bg, 8)) { seen[n] = true; dq.Enqueue(n); } }
                        if (y > 0) { int n = c - w; if (!seen[n] && !visited[n] && IsBg(pixels[n], bg, 8)) { seen[n] = true; dq.Enqueue(n); } }
                        if (y < h - 1) { int n = c + w; if (!seen[n] && !visited[n] && IsBg(pixels[n], bg, 8)) { seen[n] = true; dq.Enqueue(n); } }
                    }
                }
            }
            return st;
        }

        static string SummaryLine(MultiRegionGeometryResult g, MultiRegionDiagnosticResult d)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0} {1} {2} tris={3} inward={4} shadingInward={5} geoShadeOpp={6} geoShade<0.5={7} geoShade<0.9={8} minGeoExp={9:F4} meanGeoExp={10:F4} minGeoShade={11:F4} meanGeoShade={12:F4} vnGeoMin={13:F4} vnGeoOpp={14} vnAnalyticMismatch={15} vnMinDotAnalytic={16:F4} sharedNormMismatch={17} bowties={18} unreferenced={19} signChangeInactive={20} missedCells={21} (L0={22},L1={23},L2={24}) missedSamples={25} ambiguousFaces={26} legacyWrong={27} pairingCorrect={28} pairingSwapped={29} nm={30} internalOpen={31} boundaryCrackFree={32}",
                g.label, g.presetName, g.configId, g.totalTriangles, g.inwardTriangles, g.shadingInwardTriangles, g.geoShadingOpposite,
                g.geoShadingBelowHalf, g.geoShadingBelowPointNine, g.minDotGeoExpected,
                g.totalTriangles > 0 ? (float)(g.sumDotGeoExpected / g.totalTriangles) : 0f, g.minDotGeoShading,
                g.totalTriangles > 0 ? (float)(g.sumDotGeoShading / g.totalTriangles) : 0f,
                g.vertexNormalVsGeometryMinDot, g.vertexNormalOppositeGeometry, g.vertexNormalMismatchVsAnalytic, g.minVertexNormalDot,
                g.sharedNormalMismatchGroups, g.disconnectedVertexLinks, g.activeUnreferencedVertices,
                g.signChangeCellsInactive, g.missedFeatureCells, g.missedFeatureCellsLod0, g.missedFeatureCellsLod1, g.missedFeatureCellsLod2,
                g.missedSamples, g.ambiguousFacesFound, g.ambiguousFacesLegacyDecisionDiffersFromCorrect,
                g.ambiguousFaceVerticesMatchCorrectArcPairing, g.ambiguousFaceVerticesMatchSwappedArcPairing,
                d.nonManifoldEdges, d.internalBoundaryEdges, d.BoundaryCrackFree ? "YES" : "NO");
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator BeforeGeometryDiagnosisAndCaptures()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(cam, "Camera missing.");

            string beforeDir = Path.Combine(OutRoot, "Before");
            string capDir = Path.Combine(beforeDir, "Captures");
            Directory.CreateDirectory(beforeDir);
            Directory.CreateDirectory(capDir);
            var summary = new StringBuilder();
            summary.AppendLine("PHASE: BEFORE (pre-edit state with existing checkerboard resolver)");
            summary.AppendLine("layout: label preset config tris inward shadingInward geoShadeOpp ... nm internalOpen boundaryCrackFree");
            var capLog = new StringBuilder();
            capLog.AppendLine("phase=before capture preset=... view=... mode=... boundaries=... camPos=... fov=... nonBg=... enclosedBgPixels=... enclosedBgComponents=... darkNonBgPixels=... meanLumNonBg=...");

            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "GeometryVisualBefore",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;

            for (int p = 0; p < 3; p++)
            {
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
                Assert.IsTrue(renderer.SetNoisePreset(p));
                yield return null;
                yield return null;

                MultiRegionDiagnosticResult diag = MultiRegionDiagnostics.Run(renderer);
                MultiRegionGeometryResult geo = MultiRegionGeometryDiagnostics.Run(renderer, "S8/D " + MultiRegionNoisePresets.All[p].name, 2);
                File.WriteAllText(Path.Combine(beforeDir, "geometry_" + PresetShort[p] + "_scenario_08_config_D.txt"), geo.ToReportText());
                File.WriteAllText(Path.Combine(beforeDir, "diagnostics_" + PresetShort[p] + "_scenario_08_config_D.txt"), diag.ToReportText());
                summary.AppendLine(SummaryLine(geo, diag));
                Debug.Log("[GeometryTest][Before] " + SummaryLine(geo, diag));

                for (int v = 0; v < Views.Length; v++)
                {
                    ViewSpec view = Views[v];
                    renderer.SetRegionBoundaries(view.boundaries);
                    renderer.SetRenderMode(view.mode);
                    SetCamera(cam, view.position, view.lookAt, view.fov);
                    yield return WaitFrames(6);
                    float nonBg;
                    Color32[] pixels = CapturePng(target, Path.Combine(capDir, PresetShort[p] + "_" + view.name + ".png"), out nonBg);
                    PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
                    capLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "phase=before preset={0} view={1} mode={2} boundaries={3} camPos={4} lookAt={5} fov={6:F1} nonBg={7:F4} enclosedBgPixels={8} enclosedBgComponents={9} darkNonBgPixels={10} meanLumNonBg={11:F2}",
                        PresetShort[p], view.name, MultiRegionTerrainRenderer.GetModeName(view.mode), view.boundaries ? "ON" : "OFF",
                        Fmt(view.position), Fmt(view.lookAt), view.fov, nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
                }

                // Camera aimed at the worst suspicious triangle for this preset (if any).
                if (geo.hasWorstTriangle)
                {
                    Vector3 c = geo.worstTriangleCentroid;
                    Vector3 n = geo.worstTriangleExpectedNormal;
                    if (n.sqrMagnitude < 1e-6f) n = c.normalized;
                    Vector3 pos = c + n.normalized * 2.2f;
                    renderer.SetRegionBoundaries(false);
                    renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
                    SetCamera(cam, pos, c, 32f);
                    yield return WaitFrames(6);
                    float nonBg;
                    Color32[] pixels = CapturePng(target, Path.Combine(capDir, PresetShort[p] + "_suspicious_closeup_shaded.png"), out nonBg);
                    PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
                    capLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "phase=before preset={0} view=suspicious_closeup mode=Shaded target={1} camPos={2} fov=32.0 nonBg={3:F4} enclosedBgPixels={4} enclosedBgComponents={5} darkNonBgPixels={6} meanLumNonBg={7:F2}",
                        PresetShort[p], Fmt(c), Fmt(pos), nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
                }
            }

            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            File.WriteAllText(Path.Combine(beforeDir, "before_summary.txt"), summary.ToString());
            File.WriteAllText(Path.Combine(beforeDir, "capture_log.txt"), capLog.ToString());
            Debug.Log("[GeometryTest][Before] complete\n" + summary);
            // Restore scene-like state for subsequent tests.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail);
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            renderer.SetRegionBoundaries(true);
            yield return null;
#endif
        }

        IEnumerator RunRegressionPreset(int p, string tag)
        {
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Assert.IsNotNull(renderer, "Renderer missing.");
            string dir = Path.Combine(OutRoot, "Regression");
            Directory.CreateDirectory(dir);
            var summary = new StringBuilder();
            summary.AppendLine("# Regression matrix preset=" + MultiRegionNoisePresets.All[p].name + " scenario=S8");
            summary.AppendLine("# columns: config tris inward shadingInward geoShadeOpp vnMismatch sharedNorm vertexLinkDisconnected missedCells(L0,L1,L2) missedSamples ambiguous pairingCorrect pairingSwapped nm internalOpen boundaryCrackFree deterministic combinedHash");
            for (int ci = 0; ci < MultiRegionConfigurations.All.Length; ci++)
            {
                MultiRegionConfig cfg = MultiRegionConfigurations.All[ci];
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                Assert.IsTrue(renderer.SetNoisePreset(p));
                yield return null;
                yield return null;
                MultiRegionDiagnosticResult d1 = MultiRegionDiagnostics.Run(renderer);
                MultiRegionGeometryResult g = MultiRegionGeometryDiagnostics.Run(renderer, "S8/" + cfg.id + " " + MultiRegionNoisePresets.All[p].name, 1);
                string hash1 = d1.combinedHash;
                // Determinism: rebuild the GPU geometry from scratch and compare the combined hash.
                renderer.Rebuild();
                yield return null;
                yield return null;
                MultiRegionDiagnosticResult d2 = MultiRegionDiagnostics.Run(renderer);
                bool deterministic = hash1 == d2.combinedHash;
                string line = string.Format(CultureInfo.InvariantCulture,
                    "{0} tris={1} inward={2} shadingInward={3} geoShadeOpp={4} vnMismatch={5} sharedNorm={6} vertexLinkDisc={7} missedCells={8}({9},{10},{11}) missedSamples={12} ambiguous={13} pairingCorrect={14} pairingSwapped={15} nm={16} internalOpen={17} crackFree={18} deterministic={19} hash={20}",
                    cfg.id, g.totalTriangles, g.inwardTriangles, g.shadingInwardTriangles, g.geoShadingOpposite, g.vertexNormalMismatchVsAnalytic,
                    g.sharedNormalMismatchGroups, g.disconnectedVertexLinks, g.missedFeatureCells, g.missedFeatureCellsLod0, g.missedFeatureCellsLod1, g.missedFeatureCellsLod2,
                    g.missedSamples, g.ambiguousFacesFound, g.ambiguousFaceVerticesMatchCorrectArcPairing, g.ambiguousFaceVerticesMatchSwappedArcPairing,
                    d2.nonManifoldEdges, d2.internalBoundaryEdges, d2.BoundaryCrackFree ? "YES" : "NO", deterministic ? "YES" : "NO", d2.combinedHash);
                summary.AppendLine(line);
                Debug.Log("[GeometryTest][Regression][" + tag + "] " + line);
                var full = new StringBuilder();
                full.AppendLine("=== GEOMETRY ===");
                full.Append(g.ToReportText());
                full.AppendLine("=== BASE DIAGNOSTICS (after rebuild) ===");
                full.Append(d2.ToReportText());
                full.AppendLine("DETERMINISM: " + (deterministic ? "PASS (identical combined hash across rebuild)" : "FAIL"));
                full.AppendLine("COMBINED_HASH: " + hash1);
                File.WriteAllText(Path.Combine(dir, "regression_" + PresetShort[p] + "_config_" + cfg.id + ".txt"), full.ToString());

                string label = MultiRegionNoisePresets.All[p].name + "/" + cfg.id;
                Assert.IsTrue(deterministic, "Non-deterministic rebuild: " + label);
                Assert.IsTrue(d2.BoundaryCrackFree, "Boundary crack: " + label);
                Assert.AreEqual(0, d2.internalBoundaryEdges, "Internal open edges: " + label);
                Assert.AreEqual(0, d2.invalidIndices, "Invalid indices: " + label);
                Assert.AreEqual(0, d2.inactiveVertexRefs, "Inactive vertex refs: " + label);
                Assert.AreEqual(0, d2.degenerateTriangles, "Degenerate triangles: " + label);
                Assert.AreEqual(0, d2.duplicateTriangles, "Duplicate triangles: " + label);
                Assert.AreEqual(0, d2.inconsistentWindingEdges, "Inconsistent winding: " + label);
                Assert.IsFalse(d2.overflow, "Index overflow: " + label);
                Assert.IsFalse(d2.facePoolOverflow, "Face pool overflow: " + label);
                Assert.AreEqual(0, g.signChangeCellsInactive, "Sign-change cell without vertex: " + label);
                Assert.AreEqual(0, g.vertexNormalLengthErrors, "Vertex normal length: " + label);
                Assert.AreEqual(0, g.vertexNormalOppositeGeometry, "Vertex normal opposite emitted geometry: " + label);
                Assert.AreEqual(0, g.sharedNormalMismatchGroups, "Shared-position normal mismatch: " + label);
                Assert.AreEqual(0, g.ambiguousFaceVerticesMatchSwappedArcPairing, "Swapped checkerboard arc pairing: " + label);
                Assert.AreEqual(0, g.ambiguousFaceVertexSlotsMissing, "Missing face vertex slots: " + label);
                Assert.AreEqual(0, g.cornerSignMismatches, "CPU/GPU filtered density parity mismatch: " + label);
            }
            File.WriteAllText(Path.Combine(dir, "summary_" + PresetShort[p] + ".txt"), summary.ToString());
            yield return null;
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator AfterRegressionOriginal() { yield return RunRegressionPreset(0, "Original"); }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator AfterRegressionDetailed() { yield return RunRegressionPreset(1, "Detailed"); }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator AfterRegressionHighDetail() { yield return RunRegressionPreset(2, "HighDetail"); }

        [Timeout(300000)]
        [UnityTest]
        public IEnumerator RuntimeSceneStartupAndControls()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            var ui = UnityEngine.Object.FindAnyObjectByType<MultiRegionUI>();
            Camera cam = Camera.main;
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(controller, "Controller missing.");
            Assert.IsNotNull(ui, "UI missing.");
            Assert.IsNotNull(cam, "Camera missing.");
            string dir = Path.Combine(OutRoot, "Runtime");
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            log.AppendLine("RUNTIME_SCENE_CHECK: MultiRegionLodDemo.unity (PlayMode, fresh scene load)");
            log.AppendLine("STARTUP: noisePreset=" + renderer.NoisePreset + " (" + renderer.CurrentNoisePresetName + ") scenario=" + renderer.Scenario + " (" + renderer.CurrentScenarioName + ") configIndex=" + renderer.CurrentConfigurationIndex + " config=" + renderer.CurrentConfigurationName + " lods=[" + string.Join(",", renderer.RegionLods) + "] mode=" + renderer.CurrentModeName + " boundaries=" + renderer.ShowRegionBoundaries + " overlay=" + ui.overlayVisible + " labels=" + ui.showRegionLabels + " flashlight=" + controller.FlashlightOn + " cursorLockOnStart=" + controller.cursorLockOnStart + " spawnDirection=" + Fmt(controller.spawnDirection) + " spawnLookTarget=" + Fmt(controller.spawnLookTarget));
            log.AppendLine("UI_LABELS: preset=" + ui.CurrentNoisePresetLabel + " config=" + ui.CurrentConfigLabel + " scenario=" + ui.CurrentScenarioLabel + " lodLayout=" + ui.CurrentLodLayoutLabel + " mode=" + ui.CurrentModeLabel);
            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, renderer.NoisePreset, "Scene startup noise preset must be High Detail.");
            Assert.AreEqual(MultiRegionScenarios.DemoComposite, renderer.Scenario, "Scene startup scenario must be S8 Demo composite.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Scene startup config must be D.");
            Assert.AreEqual("D", renderer.CurrentConfiguration.id, "Scene startup config id must be D.");
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 2, 1, 0, 1, 0 }, renderer.RegionLods, "Scene startup LOD layout must match config D.");
            Assert.IsTrue(renderer.ShowRegionBoundaries, "Scene startup boundaries must be ON.");
            Assert.IsTrue(controller.FlashlightOn, "Scene startup flashlight must be ON.");
            Assert.IsTrue(ui.overlayVisible, "Scene startup overlay must be visible.");
            Assert.IsTrue(ui.showRegionLabels, "Scene startup labels must be visible.");
            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, controller.ActivePreset, "Controller active preset must match renderer.");
            Assert.AreEqual(MultiRegionScenarios.DemoComposite, controller.ActiveScenario, "Controller active scenario must match renderer.");

            // Capture the untouched startup view as visual evidence.
            string capDir = Path.Combine(OutRoot, "After", "Captures");
            Directory.CreateDirectory(capDir);
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { name = "GeometryRuntimeStartup", antiAliasing = 4 };
            target.Create();
            cam.targetTexture = target;
            yield return WaitFrames(6);
            float nonBg;
            Color32[] pixels = CapturePng(target, Path.Combine(capDir, "startup_scene_view.png"), out nonBg);
            PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "STARTUP_CAPTURE: nonBg={0:F4} enclosedBgPixels={1} enclosedBgComponents={2} darkNonBgPixels={3} meanLumNonBg={4:F2}", nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);

            // Movement / jump / reset simulation through the controller test hook.
            Vector3 startPos = controller.FeetPosition;
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, new Vector2(0f, 1f), Vector2.zero, false, false);
            float moved = Vector3.Distance(startPos, controller.FeetPosition);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "MOVE: start={0} after={1} moved={2:F3} grounded={3} region={4}", Fmt(startPos), Fmt(controller.FeetPosition), moved, controller.IsGrounded, controller.CurrentRegionLabel));
            Assert.Greater(moved, 0.2f, "Forward movement did not move the player.");
            controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, true, false);
            for (int i = 0; i < 10; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            log.AppendLine("JUMP: velocity=" + Fmt(controller.Velocity) + " grounded=" + controller.IsGrounded);
            controller.ResetToSpawn();
            Assert.Less(Vector3.Distance(startPos, controller.FeetPosition), 0.05f, "ResetToSpawn did not return to spawn.");

            // UI/control hooks: presets, configs, modes, boundaries, labels, flashlight.
            ui.SelectNoisePreset(MultiRegionNoisePresets.Detailed);
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.Detailed, renderer.NoisePreset, "UI preset selection failed.");
            ui.SelectNoisePreset(MultiRegionNoisePresets.Original);
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.Original, renderer.NoisePreset, "UI preset selection failed.");
            ui.SelectNoisePreset(MultiRegionNoisePresets.HighDetail);
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, renderer.NoisePreset, "UI preset selection failed.");
            for (int ci = 0; ci < MultiRegionConfigurations.All.Length; ci++)
            {
                ui.SelectConfiguration(ci);
                yield return null;
                Assert.AreEqual(ci, renderer.CurrentConfigurationIndex, "UI config selection failed for index " + ci);
                Assert.IsTrue(renderer.IsBuilt, "Renderer not built after config " + ci);
            }
            ui.SelectConfiguration(3);
            yield return null;
            renderer.CycleRenderMode();
            renderer.ToggleRegionBoundaries();
            ui.ToggleLabels();
            controller.ToggleFlashlight();
            ui.ToggleOverlay();
            log.AppendLine("CONTROLS: modeAfterCycle=" + renderer.CurrentModeName + " boundariesAfterToggle=" + renderer.ShowRegionBoundaries + " labelsAfterToggle=" + ui.showRegionLabels + " flashlightAfterToggle=" + controller.FlashlightOn + " overlayAfterToggle=" + ui.overlayVisible);
            renderer.CycleRenderMode();
            renderer.ToggleRegionBoundaries();
            ui.ToggleLabels();
            controller.ToggleFlashlight();
            ui.ToggleOverlay();
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            renderer.SetRegionBoundaries(true);
            ui.SetLabels(true);
            controller.SetFlashlight(true);
            yield return null;
            Assert.AreEqual(MultiRegionRenderMode.Shaded, renderer.CurrentMode, "Render mode restore failed.");
            Assert.IsTrue(renderer.ShowRegionBoundaries, "Boundaries restore failed.");
            Assert.IsTrue(controller.FlashlightOn, "Flashlight restore failed.");
            log.AppendLine("RESTORED: preset=" + renderer.CurrentNoisePresetName + " config=" + renderer.CurrentConfigurationName + " mode=" + renderer.CurrentModeName + " boundaries=" + renderer.ShowRegionBoundaries + " labels=" + ui.showRegionLabels + " flashlight=" + controller.FlashlightOn + " overlay=" + ui.overlayVisible);
            log.AppendLine("CONTROLS_REFERENCE: WASD move, Mouse look, Space jump, Left Shift sprint, R reset, L flashlight, F1 render mode, F2 UI, F3 boundaries, F4 labels, F5 LOD config A-E, F6 noise preset, Escape release cursor; UI buttons mirror F1-F6/L.");
            log.AppendLine("RESULT: PASS");
            File.WriteAllText(Path.Combine(dir, "runtime_check.txt"), log.ToString());
            Debug.Log("[GeometryTest][Runtime]\n" + log);
            yield return null;
#endif
        }

        [Timeout(600000)]
        [UnityTest]
        public IEnumerator QuickHighDetailViews()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(cam, "Camera missing.");
            string capDir = Path.Combine(OutRoot, "After", "Captures");
            Directory.CreateDirectory(capDir);
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "GeometryQuickHighDetail",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            Assert.IsTrue(renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail));
            yield return null;
            yield return null;
            var log = new StringBuilder();
            for (int v = 0; v < Views.Length; v++)
            {
                ViewSpec view = Views[v];
                renderer.SetRegionBoundaries(view.boundaries);
                renderer.SetRenderMode(view.mode);
                SetCamera(cam, view.position, view.lookAt, view.fov);
                yield return WaitFrames(6);
                float nonBg;
                Color32[] pixels = CapturePng(target, Path.Combine(capDir, "high_detail_" + view.name + ".png"), out nonBg);
                PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "preset=high_detail view={0} nonBg={1:F4} enclosedBgPixels={2} enclosedBgComponents={3} darkNonBgPixels={4} meanLumNonBg={5:F2}", view.name, nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
            }
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            File.WriteAllText(Path.Combine(OutRoot, "After", "quick_high_detail_capture_log.txt"), log.ToString());
            Debug.Log("[GeometryTest][QuickHigh] done\n" + log);
            yield return null;
#endif
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator AfterGeometryDiagnosisAndCaptures()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(cam, "Camera missing.");

            string afterDir = Path.Combine(OutRoot, "After");
            string capDir = Path.Combine(afterDir, "Captures");
            Directory.CreateDirectory(afterDir);
            Directory.CreateDirectory(capDir);
            var summary = new StringBuilder();
            summary.AppendLine("PHASE: AFTER (decider sign fix + GPU geometry diagnostics + cave shading mask fix)");
            summary.AppendLine("layout: label preset config tris inward shadingInward geoShadeOpp ... nm internalOpen boundaryCrackFree");
            var capLog = new StringBuilder();
            capLog.AppendLine("phase=after capture preset=... view=... mode=... boundaries=... camPos=... lookAt=... fov=... nonBg=... enclosedBgPixels=... enclosedBgComponents=... darkNonBgPixels=... meanLumNonBg=...");

            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "GeometryVisualAfter",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;

            const string OriginalBaselinePositionHash = "66a77b0f8eca496a2461a0bb6057930989474961a03a9fab9831dc86df2ced5b";
            const string OriginalBaselineIndexHash = "6a5323c2509dbf8e0ea3e98b29a3925a3b88849db675f6e41c69cc11f60c3d4a";
            const string OriginalBaselineCounterHash = "849b0c46e687b65d8f06752fc844de74cc5ce42d429a74ae5400ab3608739019";
            var geoResults = new MultiRegionGeometryResult[3];
            var baseResults = new MultiRegionDiagnosticResult[3];
            for (int p = 0; p < 3; p++)
            {
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
                Assert.IsTrue(renderer.SetNoisePreset(p));
                yield return null;
                yield return null;

                MultiRegionDiagnosticResult diag = MultiRegionDiagnostics.Run(renderer);
                MultiRegionGeometryResult geo = MultiRegionGeometryDiagnostics.Run(renderer, "S8/D " + MultiRegionNoisePresets.All[p].name, 2);
                geoResults[p] = geo;
                baseResults[p] = diag;
                File.WriteAllText(Path.Combine(afterDir, "geometry_" + PresetShort[p] + "_scenario_08_config_D.txt"), geo.ToReportText());
                File.WriteAllText(Path.Combine(afterDir, "diagnostics_" + PresetShort[p] + "_scenario_08_config_D.txt"), diag.ToReportText());
                summary.AppendLine(SummaryLine(geo, diag));
                Debug.Log("[GeometryTest][After] " + SummaryLine(geo, diag));

                for (int v = 0; v < Views.Length; v++)
                {
                    ViewSpec view = Views[v];
                    renderer.SetRegionBoundaries(view.boundaries);
                    renderer.SetRenderMode(view.mode);
                    SetCamera(cam, view.position, view.lookAt, view.fov);
                    yield return WaitFrames(6);
                    float nonBg;
                    Color32[] pixels = CapturePng(target, Path.Combine(capDir, PresetShort[p] + "_" + view.name + ".png"), out nonBg);
                    PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
                    capLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "phase=after preset={0} view={1} mode={2} boundaries={3} camPos={4} lookAt={5} fov={6:F1} nonBg={7:F4} enclosedBgPixels={8} enclosedBgComponents={9} darkNonBgPixels={10} meanLumNonBg={11:F2}",
                        PresetShort[p], view.name, MultiRegionTerrainRenderer.GetModeName(view.mode), view.boundaries ? "ON" : "OFF",
                        Fmt(view.position), Fmt(view.lookAt), view.fov, nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
                }

                if (geo.hasWorstTriangle)
                {
                    Vector3 c = geo.worstTriangleCentroid;
                    Vector3 n = geo.worstTriangleExpectedNormal;
                    if (n.sqrMagnitude < 1e-6f) n = c.normalized;
                    Vector3 pos = c + (n.normalized + Vector3.up * 1.5f).normalized * 2.2f;
                    renderer.SetRegionBoundaries(false);
                    renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
                    SetCamera(cam, pos, c, 32f);
                    yield return WaitFrames(6);
                    float nonBg;
                    Color32[] pixels = CapturePng(target, Path.Combine(capDir, PresetShort[p] + "_suspicious_closeup_shaded.png"), out nonBg);
                    PixelStats st = AnalyzePixels(pixels, CaptureWidth, CaptureHeight);
                    capLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "phase=after preset={0} view=suspicious_closeup mode=Shaded target={1} camPos={2} fov=32.0 nonBg={3:F4} enclosedBgPixels={4} enclosedBgComponents={5} darkNonBgPixels={6} meanLumNonBg={7:F2}",
                        PresetShort[p], Fmt(c), Fmt(pos), nonBg, st.enclosedBgPixels, st.enclosedBgComponents, st.darkNonBgPixels, st.meanLuminanceNonBg));
                }
            }

            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            File.WriteAllText(Path.Combine(afterDir, "after_summary.txt"), summary.ToString());
            File.WriteAllText(Path.Combine(afterDir, "capture_log.txt"), capLog.ToString());
            Debug.Log("[GeometryTest][After] complete\n" + summary);

            // Hard acceptance checks for the visual regression.
            Assert.AreEqual(OriginalBaselinePositionHash, baseResults[0].positionHash, "Original geometry positions changed (must be unaffected by filtering).");
            Assert.AreEqual(OriginalBaselineIndexHash, baseResults[0].indexHash, "Original triangle indices changed (must be unaffected by filtering).");
            Assert.AreEqual(OriginalBaselineCounterHash, baseResults[0].counterHash, "Original mesh counters changed.");
            Assert.AreNotEqual("5e57272e478014675af1cde0c66c9c269db006972c9fde51c37d98e2659ede68", baseResults[0].normalHash, "Original normal hash must change because shading normals are now derived from final geometry.");
            Assert.AreEqual(9196, baseResults[0].totalVertices, "Original vertex count changed.");
            Assert.AreEqual(17959, baseResults[0].totalTriangles, "Original triangle count changed.");
            for (int p = 0; p < 3; p++)
            {
                string label = MultiRegionNoisePresets.All[p].name + " S8/D";
                Assert.IsTrue(baseResults[p].BoundaryCrackFree, "Not crack free: " + label);
                Assert.AreEqual(0, baseResults[p].internalBoundaryEdges, "Internal open edges: " + label);
                Assert.AreEqual(0, baseResults[p].invalidIndices, "Invalid indices: " + label);
                Assert.AreEqual(0, baseResults[p].inactiveVertexRefs, "Inactive vertex refs: " + label);
                Assert.AreEqual(0, baseResults[p].degenerateTriangles, "Degenerate triangles: " + label);
                Assert.AreEqual(0, baseResults[p].duplicateTriangles, "Duplicate triangles: " + label);
                Assert.AreEqual(0, baseResults[p].inconsistentWindingEdges, "Inconsistent winding: " + label);
                Assert.IsFalse(baseResults[p].overflow, "Overflow: " + label);
                Assert.IsFalse(baseResults[p].facePoolOverflow, "Face pool overflow: " + label);
                Assert.AreEqual(0, geoResults[p].signChangeCellsInactive, "Sign-change cell without active vertex: " + label);
                Assert.AreEqual(0, geoResults[p].vertexNormalLengthErrors, "Bad vertex normal length: " + label);
                Assert.AreEqual(0, geoResults[p].vertexNormalOppositeGeometry, "Vertex normal opposite dense emitted geometry: " + label);
                Assert.AreEqual(0, geoResults[p].sharedNormalMismatchGroups, "Shared-position normal mismatch: " + label);
                Assert.AreEqual(geoResults[p].ambiguousFacesFound, geoResults[p].ambiguousFaceVerticesMatchCorrectArcPairing + geoResults[p].ambiguousFaceVertexDistanceAmbiguous,
                    "Checkerboard face resolver still uses swapped arc pairing: " + label);
                Assert.AreEqual(0, geoResults[p].ambiguousFaceVertexSlotsMissing, "Missing face vertex slots: " + label);
            }
            // Detailed and High Detail geometry must change relative to the pre-fix resolver hashes.
            Assert.AreNotEqual("bb2f911c725914a4e6add8c4cf52f3d690cdf421c376a36063d7aabc6cac187c", baseResults[1].combinedHash, "Detailed hash must change after resolver fix.");
            Assert.AreNotEqual("8d0b252ae8810d1d4ca7402a7f67cb60f1ddfdd4bb5be08ee1a8929b85fd5471", baseResults[2].combinedHash, "High Detail hash must change after resolver fix.");
            yield return null;
#endif
        }
    }
}
