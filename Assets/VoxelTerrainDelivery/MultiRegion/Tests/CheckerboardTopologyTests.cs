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
    /// Checkerboard topology fix validation. Writes only under
    /// Logs/TerrainDelivery/MultiRegion/CheckerboardFix so previous reports
    /// (including NoiseDetail evidence) stay untouched.
    /// </summary>
    public sealed class CheckerboardTopologyTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const string OriginalBaselineCombinedHash = "184a8633013ddfe8511456ca6486863d051fc223033b2818b35f6740907093fb";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;

        static string OutRoot
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "CheckerboardFix")); }
        }

        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };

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

        static string ClassCounts(MultiRegionDiagnosticResult result)
        {
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < result.nonManifoldEdgeList.Count; i++)
            {
                string c = result.nonManifoldEdgeList[i].classification;
                int n;
                counts.TryGetValue(c, out n);
                counts[c] = n + 1;
            }
            var sb = new StringBuilder();
            foreach (var kv in counts) sb.Append(kv.Key + "=" + kv.Value + " ");
            return sb.ToString().Trim();
        }

        static int CountClass(MultiRegionDiagnosticResult result, string classification)
        {
            int n = 0;
            for (int i = 0; i < result.nonManifoldEdgeList.Count; i++)
                if (result.nonManifoldEdgeList[i].classification == classification) n++;
            return n;
        }

        static void AssertCrackFree(MultiRegionDiagnosticResult r, string label)
        {
            Assert.IsFalse(r.overflow, "Overflow for " + label);
            Assert.IsFalse(r.facePoolOverflow, "Face pool overflow for " + label);
            Assert.AreEqual(0, r.invalidIndices, "Invalid indices for " + label);
            Assert.AreEqual(0, r.inactiveVertexRefs, "Inactive vertex refs for " + label);
            Assert.AreEqual(0, r.degenerateTriangles, "Degenerate triangles for " + label);
            Assert.AreEqual(0, r.duplicateTriangles, "Duplicate triangles for " + label);
            Assert.AreEqual(0, r.internalBoundaryEdges, "Internal boundary edges for " + label);
            Assert.AreEqual(0, r.inconsistentWindingEdges, "Inconsistent winding for " + label);
            Assert.AreEqual(0, r.sharedBoundaryVertexMismatches, "Shared boundary vertex mismatches for " + label);
            Assert.AreEqual(0, r.sharedBoundaryPositionMismatches, "Shared boundary position mismatches for " + label);
            Assert.AreEqual(0, r.unmatchedBoundaryTriangles, "Unmatched boundary triangles for " + label);
            Assert.AreEqual(0, r.unmatchedInternalOpenEdges, "Unmatched internal open edges for " + label);
            Assert.IsTrue(r.BoundaryCrackFree, "BoundaryCrackFree is false for " + label);
            Assert.AreEqual(r.nonManifoldEdges, r.nonManifoldEdgeList.Count, "Not every non-manifold edge was stored/classified for " + label);
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator AfterFixDiagnosticsAndBeforeAfterSummary()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            string outDir = Path.Combine(OutRoot, "After");
            Directory.CreateDirectory(outDir);

            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, renderer.NoisePreset, "Serialized scene startup preset must be High Detail.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Default configuration should be D.");
            Assert.AreEqual(MultiRegionScenarios.DemoComposite, renderer.Scenario, "Default scenario should be S8.");

            var summary = new StringBuilder();
            summary.AppendLine("preset_id preset_name total_vertices cell_vertices face_vertices ambiguous_faces total_triangles non_manifold_edges class_counts boundary_crack_free deterministic combined_hash");
            var results = new MultiRegionDiagnosticResult[3];
            var deterministic = new bool[3];
            for (int p = 0; p < 3; p++)
            {
                MultiRegionNoisePreset preset = MultiRegionNoisePresets.All[p];
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
                Assert.IsTrue(renderer.SetNoisePreset(p));
                yield return null;
                yield return null;
                MultiRegionDiagnosticResult first = MultiRegionDiagnostics.Run(renderer);
                renderer.Rebuild();
                yield return null;
                yield return null;
                MultiRegionDiagnosticResult second = MultiRegionDiagnostics.Run(renderer);
                deterministic[p] = first.combinedHash == second.combinedHash;

                string report = first.ToReportText();
                report += "\nDETERMINISM_SECOND_HASH: " + second.combinedHash + "\n";
                report += "DETERMINISTIC: " + (deterministic[p] ? "YES" : "NO") + "\n";
                File.WriteAllText(Path.Combine(outDir, "preset_" + PresetShort[p] + "_scenario_08_config_D.txt"), report);
                results[p] = first;

                string classes = ClassCounts(first);
                summary.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} {1} {2} {3} {4} {5} {6} {7} {8} {9} {10} {11}",
                    first.noisePreset, first.noisePresetName, first.totalVertices, first.cellVertices, first.faceVertices,
                    first.ambiguousFaces, first.totalTriangles, first.nonManifoldEdges,
                    classes.Length == 0 ? "none" : classes, first.BoundaryCrackFree ? "YES" : "NO",
                    deterministic[p] ? "YES" : "NO", first.combinedHash));
                Debug.Log("[CheckerboardTest] preset=" + preset.name + " verts=" + first.totalVertices + " faceVerts=" + first.faceVertices +
                    " faces=" + first.ambiguousFaces + " tris=" + first.totalTriangles + " NM=" + first.nonManifoldEdges + " classes=" + classes + " hash=" + first.combinedHash);

                AssertCrackFree(first, preset.name + " S8/D");
                Assert.IsTrue(deterministic[p], "Non-deterministic output for " + preset.name);
                Assert.AreEqual(0, CountClass(first, "CHECKERBOARD_FACE_AMBIGUITY"), "Unresolved checkerboard edge for " + preset.name);
                Assert.AreEqual(first.ambiguousFaces, first.faceVertices / 2, "Every ambiguous face must create exactly one face-vertex pair for " + preset.name);
            }

            // Original must stay byte-identical: its density/topology path has no checkerboard faces.
            Assert.AreEqual(OriginalBaselineCombinedHash, results[0].combinedHash, "Original preset combined hash changed.");
            Assert.AreEqual(9196, results[0].totalVertices, "Original vertex count changed.");
            Assert.AreEqual(17959, results[0].totalTriangles, "Original triangle count changed.");
            Assert.AreEqual(0, results[0].ambiguousFaces, "Original should have no same-LOD checkerboard faces in S8/D.");
            Assert.AreEqual(1, results[0].nonManifoldEdges, "Original transition defect count changed unexpectedly.");
            Assert.AreEqual(1, CountClass(results[0], "LOD_TRANSITION_DEFECT"), "Original single defect must be classified as LOD transition.");

            // Detail presets remain richer and their checkerboard defects are resolved.
            Assert.Greater(results[1].totalTriangles, results[0].totalTriangles, "Detailed triangle count did not increase.");
            Assert.Greater(results[2].totalTriangles, results[1].totalTriangles, "High Detail triangle count did not increase over Detailed.");
            Assert.Greater(results[1].faceVertices, 0, "Detailed should resolve same-LOD checkerboard faces.");
            Assert.Greater(results[2].faceVertices, results[1].faceVertices, "High Detail should resolve more checkerboard faces than Detailed.");
            Assert.Greater(results[1].radiusStdDev, results[0].radiusStdDev, "Detailed radius variation did not increase.");
            Assert.Greater(results[2].radiusStdDev, results[1].radiusStdDev, "High Detail radius variation did not increase.");
            Assert.Less(results[1].nonManifoldEdges, 14, "Detailed non-manifold count did not decrease.");
            Assert.Less(results[2].nonManifoldEdges, 114, "High Detail non-manifold count did not decrease.");
            for (int p = 1; p < 3; p++)
            {
                Assert.AreEqual(0, CountClass(results[p], "CROSS_REGION_OWNERSHIP_DEFECT"), "Cross-region ownership defect for " + PresetShort[p]);
                Assert.AreEqual(0, CountClass(results[p], "OTHER_TOPOLOGY_DEFECT"), "Other topology defect for " + PresetShort[p]);
                Assert.AreEqual(0, CountClass(results[p], "INTRINSIC_SINGULARITY"), "Intrinsic singularity for " + PresetShort[p]);
            }

            // Smooth sphere has no noise: presets must still give the same mesh.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.SmoothSphere, 0));
            Assert.IsTrue(renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail));
            yield return null;
            yield return null;
            MultiRegionDiagnosticResult smoothHigh = MultiRegionDiagnostics.Run(renderer);
            Assert.IsTrue(renderer.SetNoisePreset(MultiRegionNoisePresets.Original));
            yield return null;
            yield return null;
            MultiRegionDiagnosticResult smoothOrig = MultiRegionDiagnostics.Run(renderer);
            Assert.AreEqual(smoothOrig.combinedHash, smoothHigh.combinedHash, "Smooth sphere preset invariance failed.");
            summary.AppendLine("SMOOTH_SPHERE_PRESET_INVARIANCE: YES");
            File.WriteAllText(Path.Combine(outDir, "after_summary.txt"), summary.ToString());

            // Restore S8/D High Detail as the playable scene state.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail);
            if (controller != null) controller.ResetToSpawn();
            yield return null;
#endif
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator RuntimeInteractionAndSceneStartup()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            var ui = UnityEngine.Object.FindAnyObjectByType<MultiRegionUI>();
            Camera cam = Camera.main;
            Assert.IsNotNull(controller, "Controller missing.");
            Assert.IsNotNull(ui, "UI missing.");
            Assert.IsNotNull(cam, "Camera missing.");

            string outDir = Path.Combine(OutRoot, "Runtime");
            var capturesDir = Path.Combine(OutRoot, "Captures");
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(capturesDir);
            var log = new StringBuilder();

            // 1) Startup state comes from the serialized scene (no manual override).
            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, renderer.NoisePreset, "High Detail must be active immediately after startup.");
            Assert.AreEqual("High Detail", ui.CurrentNoisePresetLabel, "UI preset label must show High Detail at startup.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Default LOD configuration D expected.");
            StringAssert.Contains("[0,1,0,1,2,1,0,1,0]", ui.CurrentLodLayoutLabel, "UI LOD layout label must show active configuration.");
            Assert.IsTrue(ui.overlayVisible, "Preset/LOD UI overlay must be visible at startup.");
            Assert.IsTrue(renderer.ShowRegionBoundaries, "LOD configuration boundary overlay should be visible.");
            log.AppendLine("startup_preset=" + renderer.CurrentNoisePresetName + " startup_preset_label=" + ui.CurrentNoisePresetLabel +
                " config=" + renderer.CurrentConfigurationId + " lod_layout=" + ui.CurrentLodLayoutLabel);
            log.AppendLine("ui_controls preset_buttons=Original,Detailed,High Detail config_buttons=A,B,C,D,E wireframe_controls=F1,render_buttons=F2,F3,F4,F6");

            MultiRegionDiagnosticResult highStart = MultiRegionDiagnostics.Run(renderer);
            Assert.AreEqual(0, CountClass(highStart, "CHECKERBOARD_FACE_AMBIGUITY"), "Startup High Detail has unresolved checkerboard edges.");
            AssertCrackFree(highStart, "runtime startup High Detail");

            // 2-4) Switch presets through the same UI selection helper used by the on-screen buttons.
            ui.SelectNoisePreset(MultiRegionNoisePresets.Original);
            yield return null;
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.Original, renderer.NoisePreset, "UI selection did not activate Original.");
            Assert.AreEqual("Original", ui.CurrentNoisePresetLabel);
            MultiRegionDiagnosticResult orig = MultiRegionDiagnostics.Run(renderer);
            Assert.AreNotEqual(highStart.combinedHash, orig.combinedHash, "Original geometry hash equals High Detail.");
            Assert.AreNotEqual(highStart.totalTriangles, orig.totalTriangles, "Original triangle count equals High Detail.");
            Assert.AreEqual(OriginalBaselineCombinedHash, orig.combinedHash, "UI Original geometry is not the preserved baseline.");

            ui.SelectNoisePreset(MultiRegionNoisePresets.Detailed);
            yield return null;
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.Detailed, renderer.NoisePreset, "UI selection did not activate Detailed.");
            Assert.AreEqual("Detailed", ui.CurrentNoisePresetLabel);
            MultiRegionDiagnosticResult detailed = MultiRegionDiagnostics.Run(renderer);
            Assert.AreNotEqual(orig.combinedHash, detailed.combinedHash, "Detailed geometry hash equals Original.");
            Assert.AreNotEqual(highStart.combinedHash, detailed.combinedHash, "Detailed geometry hash equals High Detail.");
            Assert.AreNotEqual(orig.totalTriangles, detailed.totalTriangles, "Detailed triangle count equals Original.");

            ui.SelectNoisePreset(MultiRegionNoisePresets.HighDetail);
            yield return null;
            yield return null;
            Assert.AreEqual(MultiRegionNoisePresets.HighDetail, renderer.NoisePreset, "UI selection did not return to High Detail.");
            Assert.AreEqual("High Detail", ui.CurrentNoisePresetLabel);
            MultiRegionDiagnosticResult highAgain = MultiRegionDiagnostics.Run(renderer);
            Assert.AreEqual(highStart.combinedHash, highAgain.combinedHash, "High Detail geometry changed after switching back.");
            Assert.AreNotEqual(orig.totalTriangles, highAgain.totalTriangles);
            Assert.AreNotEqual(detailed.totalTriangles, highAgain.totalTriangles);
            log.AppendLine("preset_switch geometry_changed=YES hashes_original_detailed_high=" + orig.combinedHash + "," + detailed.combinedHash + "," + highAgain.combinedHash);
            log.AppendLine("preset_switch triangles original=" + orig.totalTriangles + " detailed=" + detailed.totalTriangles + " high_detail=" + highAgain.totalTriangles);

            // 5) Wireframe mode renders real generated triangles.
            renderer.SetRegionBoundaries(false);
            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            Assert.AreEqual(MultiRegionRenderMode.Wireframe, renderer.CurrentMode);
            Assert.Greater(highAgain.totalTriangles, 1000, "Generated triangle count too low for wireframe.");
            cam.transform.position = new Vector3(-9.8f, 28.6f, -9.8f);
            cam.transform.rotation = Quaternion.LookRotation((new Vector3(-6.2f, 24.6f, -6.2f) - cam.transform.position).normalized, Vector3.up);
            cam.fieldOfView = 50f;
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { name = "CheckerboardRuntimeCapture", antiAliasing = 4 };
            target.Create();
            cam.targetTexture = target;
            yield return WaitFrames(8);
            Color32[] wirePixels;
            float wireNonBg = CapturePng(target, Path.Combine(capturesDir, "runtime_wireframe_high_detail.png"), out wirePixels);
            Assert.Greater(wireNonBg, 0.02f, "Wireframe capture is blank.");
            int brightWire = 0;
            for (int i = 0; i < wirePixels.Length; i += 3)
                if (wirePixels[i].b > 100 && wirePixels[i].b >= wirePixels[i].r) brightWire++;
            Assert.Greater(brightWire, 200, "Wireframe capture does not contain visible wire geometry.");
            log.AppendLine("wireframe mode=" + renderer.CurrentModeName + " triangles_drawn=" + highAgain.totalTriangles + " nonBg=" + wireNonBg.ToString("F4", CultureInfo.InvariantCulture) + " brightWireSamples=" + brightWire);

            // Also capture the three presets in shaded close-up and High Detail wireframe close-up.
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            SetCamera(cam, new Vector3(-9.8f, 28.6f, -9.8f), new Vector3(-6.2f, 24.6f, -6.2f), 50f);
            for (int p = 0; p < 3; p++)
            {
                ui.SelectNoisePreset(p);
                yield return WaitFrames(8);
                CapturePng(target, Path.Combine(capturesDir, PresetShort[p] + "_closeup_shaded.png"), out wirePixels);
            }
            SetCamera(cam, new Vector3(-4f, 30f, -11f), new Vector3(-4f, 24.4f, -3f), 55f);
            renderer.SetRegionBoundaries(true);
            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            ui.SelectNoisePreset(MultiRegionNoisePresets.HighDetail);
            yield return WaitFrames(8);
            CapturePng(target, Path.Combine(capturesDir, "high_detail_wireframe_lod_boundary.png"), out wirePixels);
            renderer.SetRegionBoundaries(false);
            SetCamera(cam, new Vector3(0f, 38f, -16f), new Vector3(0f, 23.5f, 0f), 55f);
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            for (int p = 0; p < 3; p++)
            {
                ui.SelectNoisePreset(p);
                yield return WaitFrames(8);
                CapturePng(target, Path.Combine(capturesDir, PresetShort[p] + "_wide_shaded.png"), out wirePixels);
            }

            // 6) LOD configurations A-E remain accessible through the UI helper.
            ui.SelectNoisePreset(MultiRegionNoisePresets.HighDetail);
            yield return null;
            for (int i = 0; i < MultiRegionConfigurations.All.Length; i++)
            {
                ui.SelectConfiguration(i);
                yield return null;
                Assert.AreEqual(i, renderer.CurrentConfigurationIndex, "UI could not select config " + MultiRegionConfigurations.All[i].id);
                CollectionAssert.AreEqual(MultiRegionConfigurations.All[i].lods, renderer.RegionLods, "LOD layout mismatch for config " + MultiRegionConfigurations.All[i].id);
                StringAssert.Contains("[" + string.Join(",", MultiRegionConfigurations.All[i].lods) + "]", ui.CurrentLodLayoutLabel, "UI LOD label mismatch for config " + MultiRegionConfigurations.All[i].id);
                log.AppendLine("config_select " + MultiRegionConfigurations.All[i].id + " lods=[" + string.Join(",", renderer.RegionLods) + "] label=" + ui.CurrentLodLayoutLabel);
            }
            ui.SelectConfiguration(3);
            yield return null;
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex);

            // 7) Player can move through the scene.
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            controller.ResetToSpawn();
            for (int i = 0; i < 45; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Assert.IsTrue(controller.IsGrounded, "Player is not grounded at startup spawn.");
            Vector3 start = controller.FeetPosition;
            for (int i = 0; i < 120; i++) controller.StepSimulation(1f / 60f, new Vector2(0f, 1f), Vector2.zero, false, false);
            float moved = Vector3.Distance(start, controller.FeetPosition);
            Assert.Greater(moved, 0.5f, "Player did not move with forward input.");
            Assert.Greater(controller.FeetPosition.magnitude, 20f, "Player moved inside the planet.");
            log.AppendLine("movement start=" + Fmt(start) + " after=" + Fmt(controller.FeetPosition) + " moved=" + moved.ToString("F3", CultureInfo.InvariantCulture) + " grounded_at_spawn=YES grounded_after_run=" + (controller.IsGrounded ? "YES" : "NO"));

            // Flashlight and wireframe controls still work.
            bool flashBefore = controller.FlashlightOn;
            controller.ToggleFlashlight();
            Assert.AreNotEqual(flashBefore, controller.FlashlightOn, "Flashlight toggle failed.");
            Assert.AreEqual(controller.FlashlightOn, renderer.FlashlightOn, "Renderer flashlight state mismatch.");
            controller.ToggleFlashlight();
            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            Assert.AreEqual(MultiRegionRenderMode.Wireframe, renderer.CurrentMode);
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);

            File.WriteAllText(Path.Combine(outDir, "runtime_interaction_log.txt"), log.ToString());
            Debug.Log("[CheckerboardTest] runtime interaction passed\n" + log);
#endif
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator GeometryRegressionAllPresetsAndConfigs()
        {
#if UNITY_EDITOR
            yield return LoadBuiltScene();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            string outDir = Path.Combine(OutRoot, "Regression");
            Directory.CreateDirectory(outDir);
            var summary = new StringBuilder();
            summary.AppendLine("preset config scenario boundary_crack_free manifold topology_accepted face_vertices ambiguous_faces non_manifold_edges class_counts internal_boundary_edges invalid_indices inactive_vertex_refs degenerate duplicate inconsistent_winding shared_vertex_mismatch shared_position_mismatch unmatched_triangles unmatched_open overflow deterministic combined_hash");
            var failures = new List<string>();

            for (int p = 0; p < 3; p++)
            {
                MultiRegionNoisePreset preset = MultiRegionNoisePresets.All[p];
                for (int ci = 0; ci < MultiRegionConfigurations.All.Length; ci++)
                {
                    MultiRegionConfig config = MultiRegionConfigurations.All[ci];
                    string label = preset.name + " " + config.id + " S8";
                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
                    yield return null;
                    MultiRegionDiagnosticResult first = MultiRegionDiagnostics.Run(renderer);
                    renderer.Rebuild();
                    yield return null;
                    yield return null;
                    MultiRegionDiagnosticResult second = MultiRegionDiagnostics.Run(renderer);
                    bool deterministic = first.combinedHash == second.combinedHash;

                    string report = first.ToReportText();
                    report += "\nDETERMINISM_SECOND_HASH: " + second.combinedHash + "\n";
                    report += "DETERMINISTIC: " + (deterministic ? "YES" : "NO") + "\n";
                    File.WriteAllText(Path.Combine(outDir, "regression_" + PresetShort[p] + "_config_" + config.id + "_scenario_08.txt"), report);

                    string classes = ClassCounts(first);
                    summary.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0} {1} {2} {3} {4} {5} {6} {7} {8} {9} {10} {11} {12} {13} {14} {15} {16} {17} {18} {19} {20} {21} {22}",
                        first.noisePresetName, first.configId, first.scenario, first.BoundaryCrackFree ? "YES" : "NO", first.nonManifoldEdges == 0 ? "YES" : "NO",
                        first.TopologyAccepted ? "YES" : "NO", first.faceVertices, first.ambiguousFaces, first.nonManifoldEdges,
                        classes.Length == 0 ? "none" : classes, first.internalBoundaryEdges, first.invalidIndices, first.inactiveVertexRefs,
                        first.degenerateTriangles, first.duplicateTriangles, first.inconsistentWindingEdges,
                        first.sharedBoundaryVertexMismatches, first.sharedBoundaryPositionMismatches, first.unmatchedBoundaryTriangles,
                        first.unmatchedInternalOpenEdges, first.overflow ? "YES" : "NO", deterministic ? "YES" : "NO", first.combinedHash));

                    if (!first.BoundaryCrackFree) failures.Add(label + ": not boundary/crack free");
                    if (!deterministic) failures.Add(label + ": non-deterministic");
                    if (CountClass(first, "CHECKERBOARD_FACE_AMBIGUITY") > 0) failures.Add(label + ": unresolved checkerboard face ambiguity");

                    AssertCrackFree(first, label);
                    Assert.IsTrue(deterministic, "Non-deterministic geometry for " + label);
                    Assert.AreEqual(first.ambiguousFaces, first.faceVertices / 2, "Face vertex pair count mismatch for " + label);
                    Assert.AreEqual(0, CountClass(first, "CHECKERBOARD_FACE_AMBIGUITY"), "Unresolved checkerboard face ambiguity for " + label);
                    Assert.AreEqual(0, CountClass(first, "CROSS_REGION_OWNERSHIP_DEFECT"), "Cross-region ownership defect for " + label);
                    Assert.AreEqual(0, CountClass(first, "OTHER_TOPOLOGY_DEFECT"), "Other topology defect for " + label);
                    Assert.AreEqual(0, CountClass(first, "INTRINSIC_SINGULARITY"), "Intrinsic singularity for " + label);
                    int remainingSum = CountClass(first, "LOD_TRANSITION_DEFECT");
                    Assert.AreEqual(first.nonManifoldEdges, remainingSum, "Remaining non-manifold edges must all be classified LOD transition defects for " + label);
                }
            }
            if (failures.Count > 0) summary.AppendLine("FAILURES: " + string.Join(" | ", failures));
            File.WriteAllText(Path.Combine(outDir, "regression_summary.txt"), summary.ToString());
            Assert.AreEqual(0, failures.Count, "Regression failures:\n" + string.Join("\n", failures));
            Debug.Log("[CheckerboardTest] regression passed\n" + summary);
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

        static float CapturePng(RenderTexture source, string path, out Color32[] pixels)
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
            UnityEngine.Object.Destroy(texture);
            return pixels.Length > 0 ? (float)nonBg / pixels.Length : 0f;
        }
    }
}
