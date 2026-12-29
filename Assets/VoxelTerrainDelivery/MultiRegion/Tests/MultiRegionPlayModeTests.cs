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
    public sealed class MultiRegionPlayModeTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;

        static string OutDir
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion")); }
        }

        [UnityTest]
        public IEnumerator MultiRegionSceneControlsAndWalk()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            var ui = UnityEngine.Object.FindAnyObjectByType<MultiRegionUI>();
            Camera cam = Camera.main;
            Assert.IsNotNull(controller, "MultiRegionFirstPersonController missing.");
            Assert.IsNotNull(renderer, "MultiRegionTerrainRenderer missing.");
            Assert.IsNotNull(ui, "MultiRegionUI missing.");
            Assert.IsNotNull(cam, "Main camera missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Multi-region GPU terrain build did not run.");
            yield return null;
            yield return null;

            controller.useManualInput = true;
            controller.cursorLockOnStart = false;
            controller.ResetToSpawn();
            yield return null;

            string outDir = OutDir;
            Directory.CreateDirectory(outDir);
            var log = new StringBuilder();

            // Default scene configuration and scenario.
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Default configuration should be D.");
            Assert.AreEqual("D", renderer.CurrentConfigurationId, "Default configuration id should be D.");
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 1, 2, 1, 0, 1, 0 }, renderer.RegionLods, "Default D LOD layout mismatch.");
            Assert.AreEqual(MultiRegionScenarios.DemoComposite, renderer.Scenario, "Default scenario should be S8 demo composite.");
            Assert.AreEqual(9, MultiRegionTerrainRenderer.RegionCount, "Expected 3x3 regions.");
            log.AppendLine("default_config=" + renderer.CurrentConfigurationName + " scenario=" + renderer.CurrentScenarioName + " lods=[" + string.Join(",", renderer.RegionLods) + "]");

            // UI and control state methods (F1-F5 / R wiring).
            bool overlayBefore = ui.overlayVisible;
            ui.ToggleOverlay();
            Assert.AreEqual(!overlayBefore, ui.overlayVisible, "F2 overlay toggle failed.");
            ui.ToggleOverlay();
            Assert.AreEqual(overlayBefore, ui.overlayVisible, "F2 overlay toggle did not restore.");

            bool labelsBefore = ui.showRegionLabels;
            ui.ToggleLabels();
            Assert.AreEqual(!labelsBefore, ui.showRegionLabels, "F4 label toggle failed.");
            ui.ToggleLabels();
            Assert.AreEqual(labelsBefore, ui.showRegionLabels, "F4 label toggle did not restore.");

            bool boundsBefore = renderer.ShowRegionBoundaries;
            renderer.ToggleRegionBoundaries();
            Assert.AreEqual(!boundsBefore, renderer.ShowRegionBoundaries, "F3 boundary toggle failed.");
            renderer.ToggleRegionBoundaries();
            Assert.AreEqual(boundsBefore, renderer.ShowRegionBoundaries, "F3 boundary toggle did not restore.");

            MultiRegionRenderMode modeBefore = renderer.CurrentMode;
            MultiRegionRenderMode cycledMode = renderer.CycleRenderMode();
            Assert.AreEqual((MultiRegionRenderMode)(((int)modeBefore + 1) % 5), cycledMode, "F1 render mode cycle failed.");
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);

            // F5 cycles A-E and returns to D.
            var seenConfigs = new List<string>();
            for (int i = 0; i < MultiRegionConfigurations.All.Length; i++)
            {
                renderer.CycleConfiguration();
                yield return null;
                seenConfigs.Add(renderer.CurrentConfigurationId);
                Assert.IsTrue(renderer.IsBuilt, "Renderer lost built state after config cycle.");
            }
            CollectionAssert.AreEqual(new[] { "E", "A", "B", "C", "D" }, seenConfigs, "F5 cycle order A-E mismatch.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "F5 cycle did not return to D.");

            // Unsupported 4:1 configuration must be rejected before dispatch.
            string rejectReason;
            Assert.IsFalse(MultiRegionConfigurations.Validate(MultiRegionConfigurations.Unsupported4To1.lods, out rejectReason), "4:1 probe should fail validation.");
            Assert.IsFalse(renderer.SetConfiguration(MultiRegionConfigurations.Unsupported4To1), "4:1 probe should be rejected by renderer.");
            Assert.AreEqual(3, renderer.CurrentConfigurationIndex, "Rejected config changed active configuration.");
            log.AppendLine("unsupported_4to1_rejected=" + rejectReason);

            // Spawn and settle.
            Vector3 spawnFeet = controller.FeetPosition;
            Vector3 spawnUp = controller.CurrentUp;
            log.AppendLine("spawn_feet=" + Fmt(spawnFeet) + " region=" + controller.CurrentRegionIndex + " up=" + Fmt(spawnUp));
            Assert.Greater(spawnFeet.magnitude, 20f, "Spawn is too close to the planet center.");
            Assert.Greater(MultiRegionCollisionField.Density(renderer.Scenario, spawnFeet + spawnUp * 0.9f), 0f, "Spawn capsule is inside solid terrain.");
            for (int i = 0; i < 45; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Assert.IsTrue(controller.IsGrounded, "Player did not become grounded at spawn.");
            Assert.Greater(controller.FeetPosition.magnitude, 20f, "Player fell through the surface at spawn.");
            log.AppendLine("settled_feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " region=" + controller.CurrentRegionIndex);

            // Walk across several region boundaries on the surface, avoiding the cave/overhang cut at z=-1.5/1.5.
            var regionSequence = new List<int>();
            regionSequence.Add(controller.CurrentRegionIndex);
            Vector3[] targets =
            {
                new Vector3(-7f, 24f, -4.5f),
                new Vector3(0f, 24f, -4.5f),
                new Vector3(0f, 24f, 6f),
                new Vector3(6f, 24f, 6f)
            };
            string[] labels = { "west_center", "center_south", "north_center", "north_east" };
            for (int i = 0; i < targets.Length; i++)
            {
                WalkToward(controller, targets[i], 8f, log, labels[i]);
                int r = controller.CurrentRegionIndex;
                if (regionSequence[regionSequence.Count - 1] != r) regionSequence.Add(r);
                log.AppendLine("after_" + labels[i] + " feet=" + Fmt(controller.FeetPosition) + " region=" + r + " grounded=" + controller.IsGrounded + " density_up=" + MultiRegionCollisionField.Density(renderer.Scenario, controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
                Assert.IsTrue(controller.IsGrounded, "Player is not grounded after walking to " + labels[i] + ".");
                Assert.Greater(controller.FeetPosition.magnitude, 20f, "Player fell through the surface near " + labels[i] + ".");
            }
            log.AppendLine("region_sequence=" + string.Join("->", regionSequence));
            Assert.GreaterOrEqual(regionSequence.Count, 4, "Player did not cross several region boundaries.");
            Assert.AreEqual(8, controller.CurrentRegionIndex, "Player did not reach the north-east region.");

            // Jump and land.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Vector3 jumpStart = controller.FeetPosition;
            controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, true, false);
            bool leftGround = !controller.IsGrounded;
            float maxRise = 0f;
            for (int i = 0; i < 18; i++)
            {
                controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
                maxRise = Mathf.Max(maxRise, Vector3.Dot(controller.FeetPosition - jumpStart, jumpStart.normalized));
            }
            Assert.IsTrue(leftGround, "Jump did not leave the ground.");
            Assert.Greater(maxRise, 0.25f, "Jump did not raise the player.");
            for (int i = 0; i < 150; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Assert.IsTrue(controller.IsGrounded, "Player did not land after jumping.");
            log.AppendLine("jump_max_rise=" + maxRise.ToString("F3", CultureInfo.InvariantCulture) + " landed_feet=" + Fmt(controller.FeetPosition));

            // Reset and flashlight toggle.
            controller.ResetToSpawn();
            Assert.Less(Vector3.Distance(controller.FeetPosition, spawnFeet), 0.35f, "Reset did not return to spawn.");
            bool flashBefore = controller.FlashlightOn;
            controller.ToggleFlashlight();
            Assert.AreEqual(!flashBefore, controller.FlashlightOn, "Flashlight toggle failed.");
            Assert.AreEqual(controller.FlashlightOn, renderer.FlashlightOn, "Renderer flashlight state mismatch.");
            controller.ToggleFlashlight();
            Assert.AreEqual(flashBefore, controller.FlashlightOn, "Flashlight toggle did not restore.");

            File.WriteAllText(Path.Combine(outDir, "playable_controls_log.txt"), log.ToString());
            Debug.Log("[MultiRegionTest] controls/walk passed\n" + log);
#endif
        }

        [UnityTest]
        public IEnumerator MultiRegionConfigurationsAndCaptures()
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

            string outDir = OutDir;
            Directory.CreateDirectory(outDir);
            var log = new StringBuilder();
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "MultiRegionEvidence",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;

            // Overview of the 3x3 arrangement, one capture per configuration in LOD Colors.
            SetCamera(cam, new Vector3(0f, 38f, -16f), new Vector3(0f, 23.5f, 0f), 55f);
            renderer.SetRegionBoundaries(false);
            for (int i = 0; i < MultiRegionConfigurations.All.Length; i++)
            {
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, i), "Config " + i + " failed to build.");
                yield return null;
                renderer.SetRenderMode(MultiRegionRenderMode.LodColors);
                yield return WaitFrames(8);
                var stats = CapturePng(target, outDir, "config_" + MultiRegionConfigurations.All[i].id + "_lod_colors.png", cam, "config_" + MultiRegionConfigurations.All[i].id + "_lod_colors", log);
                Assert.Greater(stats.nonBgFraction, 0.02f, "Config " + MultiRegionConfigurations.All[i].id + " overview capture is blank.");
                if (i == 3)
                {
                    Assert.Greater(stats.blue, 1000, "Config D LOD colors should show fine blue regions.");
                    Assert.Greater(stats.green, 1000, "Config D LOD colors should show medium green regions.");
                    Assert.Greater(stats.orange, 1000, "Config D LOD colors should show coarse orange regions.");
                }
            }

            // Config D: shaded overview with boundary overlay, wireframe overview, shaded+wireframe, normals.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            yield return null;
            renderer.SetRegionBoundaries(true);
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "config_D_shaded_boundaries.png", cam, "config_D_shaded_boundaries", log);

            renderer.SetRegionBoundaries(false);
            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "config_D_wireframe_overview.png", cam, "config_D_wireframe_overview", log);

            renderer.SetRenderMode(MultiRegionRenderMode.ShadedWireframe);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "config_D_shaded_wireframe.png", cam, "config_D_shaded_wireframe", log);

            renderer.SetRenderMode(MultiRegionRenderMode.Normals);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "config_D_normals.png", cam, "config_D_normals", log);

            // Wireframe close-ups of shared boundaries and the mixed-LOD corner.
            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            SetCamera(cam, new Vector3(-4f, 30f, -11f), new Vector3(-4f, 24.4f, -3f), 55f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "wireframe_boundary_x-4.png", cam, "wireframe_boundary_x-4", log);

            SetCamera(cam, new Vector3(-11f, 30f, -4f), new Vector3(-3f, 24.4f, -4f), 55f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "wireframe_boundary_z-4.png", cam, "wireframe_boundary_z-4", log);

            SetCamera(cam, new Vector3(-9f, 29f, -9f), new Vector3(-4f, 24.4f, -4f), 55f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "wireframe_lod_corner.png", cam, "wireframe_lod_corner", log);

            // Cave and overhang crossing the x=-4 boundary in the demo composite scenario.
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            SetCamera(cam, new Vector3(-8.5f, 26.8f, -1.5f), new Vector3(-4f, 24.2f, -1.5f), 60f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "cave_boundary_shaded.png", cam, "cave_boundary_shaded", log);

            SetCamera(cam, new Vector3(-8.5f, 27.6f, 1.5f), new Vector3(-4f, 25.2f, 1.5f), 60f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "overhang_boundary_shaded.png", cam, "overhang_boundary_shaded", log);

            renderer.SetRenderMode(MultiRegionRenderMode.Wireframe);
            SetCamera(cam, new Vector3(-8.5f, 27.6f, 1.5f), new Vector3(-4f, 25.2f, 1.5f), 60f);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "overhang_boundary_wireframe.png", cam, "overhang_boundary_wireframe", log);

            File.WriteAllText(Path.Combine(outDir, "capture_log.txt"), log.ToString());
            Debug.Log("[MultiRegionTest] captures passed\n" + log);
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
#endif
        }

        [UnityTest]
        public IEnumerator MultiRegionDiagnosticsAndDeterminism()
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

            string outDir = Path.Combine(OutDir, "Diagnostics");
            Directory.CreateDirectory(outDir);
            var summary = new StringBuilder();
            var failures = new List<string>();
            var findings = new List<string>();
            summary.AppendLine("scenario_id scenario_name config_id config_name boundary_crack_free manifold topology_accepted undersampled_regions total_vertices total_triangles invalid_indices inactive_vertex_refs degenerate duplicate boundary_edges external_boundary_edges internal_boundary_edges non_manifold inconsistent_winding overflow shared_vertex_mismatch shared_position_mismatch deterministic combined_hash");

            var runs = new List<DiagRun>
            {
                new DiagRun(0, 3, "scenario_00_smooth_sphere_config_D", false),
                new DiagRun(1, 3, "scenario_01_moderate_noise_config_D", false),
                new DiagRun(2, 0, "scenario_02_high_amplitude_noise_config_A", false),
                new DiagRun(3, 3, "scenario_03_cave_crossing_boundary_config_D", false),
                new DiagRun(4, 3, "scenario_04_tunnel_different_lod_config_D", false),
                new DiagRun(5, 3, "scenario_05_overhang_crossing_boundary_config_D", false),
                new DiagRun(6, 0, "scenario_06_thin_feature_config_A", false),
                new DiagRun(7, 3, "scenario_07_surface_approaches_lod_corner_config_D", false),
                new DiagRun(8, 3, "scenario_08_demo_composite_config_D", false),
                new DiagRun(2, 3, "probe_scenario_02_high_amplitude_noise_config_D_undersampled", true),
                new DiagRun(6, 3, "probe_scenario_06_thin_feature_config_D_undersampled", true),
                new DiagRun(8, 0, "config_A_uniform_fine_scenario_08", false),
                new DiagRun(8, 1, "config_B_one_coarser_center_scenario_08", false),
                new DiagRun(8, 2, "config_C_two_adjacent_coarser_scenario_08", false),
                new DiagRun(8, 4, "config_E_max_supported_2to1_scenario_08", false)
            };

            foreach (var run in runs)
            {
                Assert.IsTrue(renderer.SetScenarioAndConfiguration(run.scenario, run.config), "Failed to build " + run.file);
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
                File.WriteAllText(Path.Combine(outDir, run.file + ".txt"), report);
                summary.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} {1} {2} {3} {4} {5} {6} {7} {8} {9} {10} {11} {12} {13} {14} {15} {16} {17} {18} {19} {20} {21} {22} {23}",
                    first.scenario, first.scenarioName, first.configId, first.configName,
                    first.BoundaryCrackFree ? "YES" : "NO", first.nonManifoldEdges == 0 ? "YES" : "NO", first.TopologyAccepted ? "YES" : "NO",
                    first.undersampledRegions.Length == 0 ? "none" : string.Join(",", first.undersampledRegions),
                    first.totalVertices, first.totalTriangles, first.invalidIndices, first.inactiveVertexRefs,
                    first.degenerateTriangles, first.duplicateTriangles, first.boundaryEdges, first.externalBoundaryEdges,
                    first.internalBoundaryEdges, first.nonManifoldEdges, first.inconsistentWindingEdges,
                    first.overflow ? "YES" : "NO", first.sharedBoundaryVertexMismatches, first.sharedBoundaryPositionMismatches,
                    deterministic ? "YES" : "NO", first.combinedHash));

                if (!deterministic) failures.Add("Non-deterministic output for " + run.file + ": " + first.combinedHash + " vs " + second.combinedHash);
                if (!first.BoundaryCrackFree) failures.Add("Boundary/crack diagnostics failed for " + run.file + ": invalid=" + first.invalidIndices + " inactive=" + first.inactiveVertexRefs + " degenerate=" + first.degenerateTriangles + " duplicate=" + first.duplicateTriangles + " internalOpen=" + first.internalBoundaryEdges + " winding=" + first.inconsistentWindingEdges + " sharedVertex=" + first.sharedBoundaryVertexMismatches + " sharedPos=" + first.sharedBoundaryPositionMismatches + " unmatchedTri=" + first.unmatchedBoundaryTriangles + " unmatchedOpen=" + first.unmatchedInternalOpenEdges + " overflow=" + first.overflow);
                if (first.nonManifoldEdges > 0) findings.Add(run.file + ": nonManifoldEdges=" + first.nonManifoldEdges + " (boundary/crack criteria still pass; known surface-nets ambiguous-face limitation)");
                if (run.expectUndersampled)
                {
                    if (first.undersampledRegions.Length == 0) failures.Add("Expected undersampled regions for " + run.file);
                }
                else
                {
                    if (first.undersampledRegions.Length != 0) failures.Add("Unexpected undersampled regions for " + run.file + ": " + string.Join(",", first.undersampledRegions));
                }
            }

            // Explicitly rejected 4:1 configuration probe.
            int configBefore = renderer.CurrentConfigurationIndex;
            string reason;
            bool valid = MultiRegionConfigurations.Validate(MultiRegionConfigurations.Unsupported4To1.lods, out reason);
            bool accepted = renderer.SetConfiguration(MultiRegionConfigurations.Unsupported4To1);
            Assert.IsFalse(valid, "Unsupported 4:1 probe unexpectedly passed validation.");
            Assert.IsFalse(accepted, "Unsupported 4:1 probe unexpectedly accepted by renderer.");
            Assert.AreEqual(configBefore, renderer.CurrentConfigurationIndex, "Rejected 4:1 probe changed active configuration.");
            File.WriteAllText(Path.Combine(outDir, "unsupported_config_4to1.txt"),
                "CONFIG: " + MultiRegionConfigurations.Unsupported4To1.id + "\n" +
                "DESCRIPTION: " + MultiRegionConfigurations.Unsupported4To1.description + "\n" +
                "LODS: [" + string.Join(",", MultiRegionConfigurations.Unsupported4To1.lods) + "]\n" +
                "VALIDATION_ACCEPTED: NO\n" +
                "RENDERER_ACCEPTED: NO\n" +
                "REASON: " + reason + "\n" +
                "GPU_DISPATCH: none (rejected before dispatch; no invalid topology generated)\n");
            summary.AppendLine("UNSUPPORTED_4TO1: rejected reason=" + reason);

            if (findings.Count > 0) summary.AppendLine("FINDINGS: " + string.Join(" | ", findings));
            if (failures.Count > 0) summary.AppendLine("FAILURES: " + string.Join(" | ", failures));
            File.WriteAllText(Path.Combine(outDir, "diagnostics_summary.txt"), summary.ToString());
            Assert.AreEqual(0, failures.Count, "Diagnostics failures:\n" + string.Join("\n", failures));
            Debug.Log("[MultiRegionTest] diagnostics passed\n" + summary);
#endif
        }

        struct DiagRun
        {
            public int scenario;
            public int config;
            public string file;
            public bool expectUndersampled;
            public DiagRun(int scenario, int config, string file, bool expectUndersampled)
            {
                this.scenario = scenario;
                this.config = config;
                this.file = file;
                this.expectUndersampled = expectUndersampled;
            }
        }

        struct CaptureStats
        {
            public float nonBgFraction;
            public int blue;
            public int green;
            public int orange;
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

        static CaptureStats CapturePng(RenderTexture source, string directory, string fileName, Camera cam, string label, StringBuilder log)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            string path = Path.Combine(directory, fileName);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Color32[] pixels = texture.GetPixels32();
            Color32 bg = pixels[0];
            int nonBg = 0, blue = 0, green = 0, orange = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (Math.Abs(p.r - bg.r) > 10 || Math.Abs(p.g - bg.g) > 10 || Math.Abs(p.b - bg.b) > 10) nonBg++;
                if (p.b > p.r + 25 && p.b > 80) blue++;
                if (p.g > p.r + 20 && p.g > p.b + 10 && p.g > 70) green++;
                if (p.r > p.b + 25 && p.r > 80) orange++;
            }
            UnityEngine.Object.Destroy(texture);
            float frac = pixels.Length > 0 ? (float)nonBg / pixels.Length : 0f;
            log.AppendLine("capture " + fileName + " label=" + label + " camPos=" + Fmt(cam.transform.position) + " camForward=" + Fmt(cam.transform.forward) + " fov=" + cam.fieldOfView.ToString("F1", CultureInfo.InvariantCulture) + " nonBg=" + frac.ToString("F4", CultureInfo.InvariantCulture) + " blue=" + blue + " green=" + green + " orange=" + orange);
            return new CaptureStats { nonBgFraction = frac, blue = blue, green = green, orange = orange };
        }

        static void WalkToward(MultiRegionFirstPersonController controller, Vector3 target, float maxSeconds, StringBuilder log, string label)
        {
            float dt = 1f / 60f;
            int steps = Mathf.CeilToInt(maxSeconds / dt);
            for (int i = 0; i < steps; i++)
            {
                Vector3 up = controller.CurrentUp;
                Vector3 to = Vector3.ProjectOnPlane(target - controller.FeetPosition, up);
                if (to.magnitude < 0.45f) break;
                controller.SetFacing(to);
                controller.StepSimulation(dt, new Vector2(0f, 1f), Vector2.zero, false, false);
            }
            log.AppendLine("walk_" + label + " target=" + Fmt(target) + " feet=" + Fmt(controller.FeetPosition) + " region=" + controller.CurrentRegionIndex + " grounded=" + controller.IsGrounded);
        }
    }
}
