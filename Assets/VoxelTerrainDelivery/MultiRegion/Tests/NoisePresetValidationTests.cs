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
    /// Targeted validation for the three fixed noise detail presets on the existing
    /// 3x3 multi-region GPU terrain. Outputs are written only under
    /// Logs/TerrainDelivery/MultiRegion/NoiseDetail so previous reports stay intact.
    /// </summary>
    public sealed class NoisePresetValidationTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        const string OriginalBaselineCombinedHash = "184a8633013ddfe8511456ca6486863d051fc223033b2818b35f6740907093fb";

        static string OutDir
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "NoiseDetail")); }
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
            new ViewSpec { name = "wireframe_surface", mode = MultiRegionRenderMode.Wireframe, boundaries = false,
                position = new Vector3(-9.8f, 28.6f, -9.8f), lookAt = new Vector3(-6.2f, 24.6f, -6.2f), fov = 50f },
            new ViewSpec { name = "cave_interior", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-8.5f, 26.8f, -1.5f), lookAt = new Vector3(-4f, 24.2f, -1.5f), fov = 60f },
            new ViewSpec { name = "overhang_rocky", mode = MultiRegionRenderMode.Shaded, boundaries = false,
                position = new Vector3(-8.5f, 27.6f, 1.5f), lookAt = new Vector3(-4f, 25.2f, 1.5f), fov = 60f },
            new ViewSpec { name = "mixed_lod_boundary", mode = MultiRegionRenderMode.Wireframe, boundaries = true,
                position = new Vector3(-4f, 30f, -11f), lookAt = new Vector3(-4f, 24.4f, -3f), fov = 55f }
        };

        [Timeout(600000)]
        [UnityTest]
        public IEnumerator NoisePresetDiagnosticsAndDeterminism()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Assert.IsNotNull(controller, "Controller missing.");
            Assert.IsNotNull(renderer, "Renderer missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Renderer did not build.");
            controller.useManualInput = true;
            controller.cursorLockOnStart = false;
            yield return null;

            Assert.AreEqual(MultiRegionNoisePresets.Original, renderer.NoisePreset, "Default noise preset must be Original.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Default configuration should be D.");
            Assert.AreEqual(MultiRegionScenarios.DemoComposite, renderer.Scenario, "Default scenario should be S8.");

            string outDir = Path.Combine(OutDir, "Diagnostics");
            Directory.CreateDirectory(outDir);
            var summary = new StringBuilder();
            var failures = new List<string>();
            var findings = new List<string>();
            summary.AppendLine("preset_id preset_name config_id scenario_id boundary_crack_free manifold topology_accepted undersampled_regions total_vertices total_triangles radius_mean radius_stddev invalid_indices inactive_vertex_refs degenerate duplicate internal_boundary_edges non_manifold inconsistent_winding overflow shared_vertex_mismatch shared_position_mismatch deterministic generation_ms_avg generation_ms_min generation_ms_max combined_hash");

            var results = new MultiRegionDiagnosticResult[MultiRegionNoisePresets.Count];
            for (int p = 0; p < MultiRegionNoisePresets.Count; p++)
            {
                MultiRegionNoisePreset preset = MultiRegionNoisePresets.All[p];
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3), "Failed to set S8 config D.");
                Assert.IsTrue(renderer.SetNoisePreset(p), "Failed to set preset " + preset.name);
                yield return null;
                yield return null;

                // Collision parity check: the player must find and stand on the preset surface.
                controller.ResetToSpawn();
                for (int i = 0; i < 45; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
                Assert.IsTrue(controller.IsGrounded, "Player not grounded on " + preset.name + " surface.");
                Assert.Greater(MultiRegionCollisionField.Density(renderer.Scenario, controller.FeetPosition + controller.CurrentUp * 0.9f, p), 0f,
                    "Player capsule is inside solid terrain on " + preset.name + ".");
                float spawnRadius = controller.FeetPosition.magnitude;
                Assert.Greater(spawnRadius, 20f, "Spawn is too close to planet center on " + preset.name + ".");

                // Generation timing: Rebuild dispatch + GPU synchronization via counter readback.
                const int timingSamples = 5;
                float[] times = new float[timingSamples];
                uint[] sync = new uint[2];
                var sw = new System.Diagnostics.Stopwatch();
                for (int t = 0; t < timingSamples; t++)
                {
                    sw.Restart();
                    renderer.Rebuild();
                    renderer.CounterBuffer.GetData(sync);
                    sw.Stop();
                    times[t] = (float)sw.Elapsed.TotalMilliseconds;
                }
                float tMin = float.MaxValue, tMax = 0f, tSum = 0f;
                for (int t = 0; t < times.Length; t++)
                {
                    tMin = Mathf.Min(tMin, times[t]);
                    tMax = Mathf.Max(tMax, times[t]);
                    tSum += times[t];
                }

                MultiRegionDiagnosticResult first = MultiRegionDiagnostics.Run(renderer);
                first.generationMeasured = true;
                first.generationSamples = timingSamples;
                first.generationMsAvg = tSum / timingSamples;
                first.generationMsMin = tMin;
                first.generationMsMax = tMax;

                renderer.Rebuild();
                yield return null;
                yield return null;
                MultiRegionDiagnosticResult second = MultiRegionDiagnostics.Run(renderer);
                bool deterministic = first.combinedHash == second.combinedHash;

                string report = first.ToReportText();
                report += "\nDETERMINISM_SECOND_HASH: " + second.combinedHash + "\n";
                report += "DETERMINISTIC: " + (deterministic ? "YES" : "NO") + "\n";
                report += "SPAWN_SETTLED_RADIUS: " + spawnRadius.ToString("F3", CultureInfo.InvariantCulture) + " grounded=YES\n";
                File.WriteAllText(Path.Combine(outDir, "preset_" + preset.shortId + "_scenario_08_config_D.txt"), report);
                results[p] = first;
                Debug.Log("[NoisePresetTest] preset=" + preset.name + " verts=" + first.totalVertices + " tris=" + first.totalTriangles + " nonManifold=" + first.nonManifoldEdges + " genMsAvg=" + first.generationMsAvg.ToString("F2", CultureInfo.InvariantCulture) + " hash=" + first.combinedHash);

                summary.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} {1} {2} {3} {4} {5} {6} {7} {8} {9} {10:F4} {11:F4} {12} {13} {14} {15} {16} {17} {18} {19} {20} {21} {22} {23:F3} {24:F3} {25:F3} {26}",
                    first.noisePreset, first.noisePresetName, first.configId, first.scenario,
                    first.BoundaryCrackFree ? "YES" : "NO", first.nonManifoldEdges == 0 ? "YES" : "NO", first.TopologyAccepted ? "YES" : "NO",
                    first.undersampledRegions.Length == 0 ? "none" : string.Join(",", first.undersampledRegions),
                    first.totalVertices, first.totalTriangles, first.radiusMean, first.radiusStdDev,
                    first.invalidIndices, first.inactiveVertexRefs, first.degenerateTriangles, first.duplicateTriangles,
                    first.internalBoundaryEdges, first.nonManifoldEdges, first.inconsistentWindingEdges,
                    first.overflow ? "YES" : "NO", first.sharedBoundaryVertexMismatches, first.sharedBoundaryPositionMismatches,
                    deterministic ? "YES" : "NO", first.generationMsAvg, first.generationMsMin, first.generationMsMax, first.combinedHash));

                if (!deterministic) failures.Add("Non-deterministic output for preset " + preset.name + ": " + first.combinedHash + " vs " + second.combinedHash);
                if (!first.BoundaryCrackFree)
                    failures.Add("Boundary/crack diagnostics failed for preset " + preset.name + ": invalid=" + first.invalidIndices + " inactive=" + first.inactiveVertexRefs + " degenerate=" + first.degenerateTriangles + " duplicate=" + first.duplicateTriangles + " internalOpen=" + first.internalBoundaryEdges + " winding=" + first.inconsistentWindingEdges + " sharedVertex=" + first.sharedBoundaryVertexMismatches + " sharedPos=" + first.sharedBoundaryPositionMismatches + " unmatchedTri=" + first.unmatchedBoundaryTriangles + " unmatchedOpen=" + first.unmatchedInternalOpenEdges + " overflow=" + first.overflow);
                bool expectUndersampled = !preset.isOriginal;
                if (expectUndersampled && first.undersampledRegions.Length == 0)
                    failures.Add("Expected undersampled LOD1/LOD2 regions for preset " + preset.name + " (effective min feature " + first.effectiveMinFeatureSize.ToString("F4", CultureInfo.InvariantCulture) + ").");
                if (!expectUndersampled && first.undersampledRegions.Length != 0)
                    failures.Add("Unexpected undersampled regions for Original preset: " + string.Join(",", first.undersampledRegions));

                if (first.nonManifoldEdges > 0)
                {
                    var classCounts = new Dictionary<string, int>();
                    for (int e = 0; e < first.nonManifoldEdgeList.Count; e++)
                    {
                        string c = first.nonManifoldEdgeList[e].classification;
                        int count;
                        classCounts.TryGetValue(c, out count);
                        classCounts[c] = count + 1;
                    }
                    var classText = new StringBuilder();
                    foreach (var kv in classCounts) classText.Append(kv.Key + "=" + kv.Value + " ");
                    findings.Add("preset " + preset.name + ": nonManifoldEdges=" + first.nonManifoldEdges + " (boundary/crack criteria pass; classified: " + classText.ToString().Trim() + ")");
                    // Non-manifold findings are classified per edge in the report. They are recorded
                    // as findings (not hidden); boundary cracks/open edges remain hard failures above.
                    summary.AppendLine("NON_MANIFOLD_FINDING preset=" + preset.name + " edges=" + first.nonManifoldEdges + " classes=" + classText.ToString().Trim());
                    for (int e = 0; e < first.nonManifoldEdgeList.Count; e++)
                    {
                        MultiRegionNonManifoldEdge nm = first.nonManifoldEdgeList[e];
                        Debug.Log("[NoisePresetTest] NM preset=" + preset.name + " r" + nm.regionLo + "/r" + nm.regionHi + " count=" + nm.count + " class=" + nm.classification + " " + nm.evidence);
                    }
                }
                if (first.noisePreset != p) failures.Add("Preset id mismatch: expected " + p + " got " + first.noisePreset);
            }

            // Original preset must be byte-for-byte identical to the previous S8 config D diagnostics.
            Assert.AreEqual(OriginalBaselineCombinedHash, results[MultiRegionNoisePresets.Original].combinedHash,
                "Original preset hash changed from the previous terrain baseline.");
            Assert.AreEqual(9196, results[MultiRegionNoisePresets.Original].totalVertices, "Original preset vertex count changed.");
            Assert.AreEqual(17959, results[MultiRegionNoisePresets.Original].totalTriangles, "Original preset triangle count changed.");
            Assert.AreEqual(0, results[MultiRegionNoisePresets.Original].undersampledRegions.Length, "Original preset must keep previous sampling flags.");

            // Detail presets must change actual generated geometry, not only shading.
            Assert.AreNotEqual(results[0].combinedHash, results[1].combinedHash, "Detailed preset did not change GPU mesh output.");
            Assert.AreNotEqual(results[0].combinedHash, results[2].combinedHash, "High Detail preset did not change GPU mesh output.");
            Assert.AreNotEqual(results[1].combinedHash, results[2].combinedHash, "Detailed and High Detail presets produced identical meshes.");
            Assert.AreNotEqual(results[1].totalTriangles, results[0].totalTriangles, "Detailed triangle count equals Original.");
            Assert.AreNotEqual(results[2].totalTriangles, results[0].totalTriangles, "High Detail triangle count equals Original.");
            Assert.Greater(results[1].radiusStdDev, results[0].radiusStdDev, "Detailed radius variation did not increase over Original.");
            Assert.Greater(results[2].radiusStdDev, results[1].radiusStdDev, "High Detail radius variation did not increase over Detailed.");

            // Smooth sphere has no noise: all presets must give the same mesh.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.SmoothSphere, 0), "Failed to set S0 config A.");
            Assert.IsTrue(renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail), "Failed to set High Detail.");
            yield return null;
            yield return null;
            MultiRegionDiagnosticResult smoothHigh = MultiRegionDiagnostics.Run(renderer);
            Assert.IsTrue(renderer.SetNoisePreset(MultiRegionNoisePresets.Original), "Failed to restore Original.");
            yield return null;
            yield return null;
            MultiRegionDiagnosticResult smoothOriginal = MultiRegionDiagnostics.Run(renderer);
            bool smoothInvariant = smoothHigh.combinedHash == smoothOriginal.combinedHash;
            summary.AppendLine("SMOOTH_SPHERE_PRESET_INVARIANCE: " + (smoothInvariant ? "YES" : "NO"));
            if (!smoothInvariant) failures.Add("Smooth sphere hash changed between Original and High Detail: " + smoothOriginal.combinedHash + " vs " + smoothHigh.combinedHash);

            if (findings.Count > 0) summary.AppendLine("FINDINGS: " + string.Join(" | ", findings));
            if (failures.Count > 0) summary.AppendLine("FAILURES: " + string.Join(" | ", failures));
            File.WriteAllText(Path.Combine(outDir, "diagnostics_summary.txt"), summary.ToString());
            Assert.AreEqual(0, failures.Count, "Noise preset diagnostic failures:\n" + string.Join("\n", failures));

            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.Original);
            yield return null;
            Debug.Log("[NoisePresetTest] all diagnostics complete");
#endif
        }

        [Timeout(600000)]
        [UnityTest]
        public IEnumerator NoisePresetCaptures()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(controller, "Controller missing.");
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(cam, "Camera missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Renderer did not build.");
            controller.useManualInput = true;
            controller.cursorLockOnStart = false;
            yield return null;

            string captureDir = Path.Combine(OutDir, "Captures");
            Directory.CreateDirectory(captureDir);
            var log = new StringBuilder();
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "NoiseDetailEvidence",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;

            var baseline = new Dictionary<string, Color32[]>();
            var viewDiffs = new Dictionary<string, float[]>();

            for (int p = 0; p < MultiRegionNoisePresets.Count; p++)
            {
                MultiRegionNoisePreset preset = MultiRegionNoisePresets.All[p];
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3), "Failed to set S8 config D.");
                Assert.IsTrue(renderer.SetNoisePreset(p), "Failed to set preset " + preset.name);
                yield return null;

                Debug.Log("[NoisePresetTest] capturing preset=" + preset.name);
                for (int v = 0; v < Views.Length; v++)
                {
                    ViewSpec view = Views[v];
                    renderer.SetRegionBoundaries(view.boundaries);
                    renderer.SetRenderMode(view.mode);
                    SetCamera(cam, view.position, view.lookAt, view.fov);
                    yield return WaitFrames(8);

                    Color32[] pixels;
                    float nonBg;
                    string fileName = preset.shortId + "_" + view.name + ".png";
                    string path = Path.Combine(captureDir, fileName);
                    CapturePng(target, path, out pixels, out nonBg);
                    Assert.Greater(nonBg, 0.02f, "Capture is blank: " + fileName);

                    float diff = -1f;
                    if (p == 0)
                    {
                        baseline[view.name] = pixels;
                    }
                    else
                    {
                        Color32[] basePixels = baseline[view.name];
                        double sum = 0.0;
                        int count = 0;
                        for (int i = 0; i < pixels.Length; i += 7)
                        {
                            sum += Math.Abs(pixels[i].r - basePixels[i].r) + Math.Abs(pixels[i].g - basePixels[i].g) + Math.Abs(pixels[i].b - basePixels[i].b);
                            count += 3;
                        }
                        diff = count > 0 ? (float)(sum / count) : 0f;
                        viewDiffs[preset.shortId + "_" + view.name] = new[] { diff };
                    }

                    log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "capture preset={0} view={1} mode={2} boundaries={3} camPos={4} camForward={5} fov={6:F1} nonBg={7:F4} meanAbsDiffVsOriginal={8}",
                        preset.shortId, view.name, MultiRegionTerrainRenderer.GetModeName(view.mode), view.boundaries ? "ON" : "OFF",
                        Fmt(cam.transform.position), Fmt(cam.transform.forward), cam.fieldOfView, nonBg,
                        p == 0 ? "baseline" : diff.ToString("F3", CultureInfo.InvariantCulture)));
                }
            }

            // The shaded geometry comparison views must show a real pixel difference.
            float wideHigh = viewDiffs["high_detail_wide_terrain"][0];
            float closeHigh = viewDiffs["high_detail_closeup_surface"][0];
            float wireHigh = viewDiffs["high_detail_wireframe_surface"][0];
            log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "visual_difference_summary wide_terrain_high_detail_vs_original={0:F3} closeup_surface_high_detail_vs_original={1:F3} wireframe_surface_high_detail_vs_original={2:F3}",
                wideHigh, closeHigh, wireHigh));
            File.WriteAllText(Path.Combine(OutDir, "capture_log.txt"), log.ToString());
            Assert.Greater(wideHigh, 0.05f, "Wide terrain capture does not differ visibly between Original and High Detail.");
            Assert.Greater(closeHigh, 0.05f, "Close-up capture does not differ visibly between Original and High Detail.");
            Assert.Greater(wireHigh, 0.05f, "Wireframe capture does not differ visibly between Original and High Detail.");

            Debug.Log("[NoisePresetTest] captures passed\n" + log);
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
#endif
        }

        static string Fmt(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);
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

        static void CapturePng(RenderTexture source, string path, out Color32[] pixels, out float nonBgFraction)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, texture.EncodeToPNG());
            pixels = texture.GetPixels32();
            Color32 bg = pixels[0];
            int nonBg = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (Math.Abs(p.r - bg.r) > 10 || Math.Abs(p.g - bg.g) > 10 || Math.Abs(p.b - bg.b) > 10) nonBg++;
            }
            nonBgFraction = pixels.Length > 0 ? (float)nonBg / pixels.Length : 0f;
            UnityEngine.Object.Destroy(texture);
        }
    }
}
