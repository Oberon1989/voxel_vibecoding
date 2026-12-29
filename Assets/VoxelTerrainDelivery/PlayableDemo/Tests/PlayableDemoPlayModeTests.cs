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

namespace VoxelTerrainDelivery.PlayableDemo.Tests
{
    public sealed class PlayableDemoPlayModeTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/VoxelPlanetPlayableDemo.unity";

        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;

        [UnityTest]
        public IEnumerator PlayableDemoSmokeAndRendering()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            var controller = UnityEngine.Object.FindAnyObjectByType<PlayableFirstPersonController>();
            var renderer = UnityEngine.Object.FindAnyObjectByType<PlayableDemoTerrainRenderer>();
            var ui = UnityEngine.Object.FindAnyObjectByType<PlayableDemoUI>();
            Camera cam = Camera.main;
            Assert.IsNotNull(controller, "PlayableFirstPersonController missing.");
            Assert.IsNotNull(renderer, "PlayableDemoTerrainRenderer missing.");
            Assert.IsNotNull(ui, "PlayableDemoUI missing.");
            Assert.IsNotNull(cam, "Main camera missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "GPU terrain build did not run.");
            yield return null;
            yield return null;

            controller.useManualInput = true;
            controller.cursorLockOnStart = false;
            yield return null;

            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "PlayableDemo"));
            Directory.CreateDirectory(outDir);
            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "PlayableDemoEvidence",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;
            var log = new StringBuilder();

            // Startup screenshot in the default respawn view (RT capture; UI is runtime IMGUI).
            renderer.SetRenderMode(DemoRenderMode.Shaded);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "01_startup_shaded.png", cam, "startup", log);

            Vector3 spawnPoint = Vector3.zero;
            Vector3 spawnNormal = Vector3.zero;
            TerrainCollisionField.FindSurfaceRadial(controller.spawnDirection, out spawnPoint, out spawnNormal);

            // Scene initialization and spawn.
            Vector3 spawnFeet = controller.FeetPosition;
            Vector3 spawnUp = controller.CurrentUp;
            log.AppendLine("spawn_feet=" + Fmt(spawnFeet) + " spawn_point=" + Fmt(spawnPoint) + " spawn_up=" + Fmt(spawnUp));
            Assert.Greater(spawnFeet.magnitude, 20f, "Spawn is too close to the planet center.");
            Assert.Less(Vector3.Distance(spawnFeet, spawnPoint), 0.5f, "Player did not spawn on the surface lookup.");
            Assert.Greater(TerrainCollisionField.Density(spawnFeet + spawnUp * 0.9f), 0f, "Spawn capsule is inside solid terrain.");
            Assert.IsTrue(controller.FlashlightOn, "Flashlight should start on.");
            Assert.IsTrue(renderer.FlashlightOn, "Renderer flashlight should match controller.");

            // Settle under gravity.
            for (int i = 0; i < 45; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Assert.IsTrue(controller.IsGrounded, "Player did not become grounded at spawn.");
            Assert.Greater(controller.FeetPosition.magnitude, 20f, "Player fell through the surface at spawn.");
            Assert.Greater(controller.FeetPosition.x, -7.5f, "Spawn is outside the rendered terrain domain.");
            Assert.Less(controller.FeetPosition.x, 7.5f, "Spawn is outside the rendered terrain domain.");
            Assert.Greater(controller.FeetPosition.z, -7.5f, "Spawn is outside the rendered terrain domain.");
            Assert.Less(controller.FeetPosition.z, 7.5f, "Spawn is outside the rendered terrain domain.");
            log.AppendLine("settled_feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_up=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));

            // Look and planet-relative upright checks.
            Vector3 forwardBefore = cam.transform.forward;
            controller.StepSimulation(1f / 60f, Vector2.zero, new Vector2(25f, 0f), false, false);
            Assert.Greater(Vector3.Angle(forwardBefore, cam.transform.forward), 5f, "Mouse look did not rotate the camera.");
            Assert.Greater(Vector3.Dot(cam.transform.up, controller.CurrentUp), 0.98f, "Camera is not upright relative to radial up.");
            controller.MouseSensitivity = 3.2f;
            Assert.AreEqual(3.2f, controller.MouseSensitivity, 0.001f);

            // Walk and sprint.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Vector3 walkStart = controller.FeetPosition;
            Vector3 walkStartUp = controller.CurrentUp;
            for (int i = 0; i < 60; i++) controller.StepSimulation(1f / 60f, new Vector2(0f, 1f), Vector2.zero, false, false);
            float walkDistance = Vector3.Distance(walkStart, controller.FeetPosition);
            Assert.Greater(walkDistance, 1.5f, "Walk input did not move the player.");
            Assert.IsTrue(controller.IsGrounded, "Player is not grounded after walking.");
            Assert.Less(Vector3.Dot(controller.CurrentUp, walkStartUp), 0.99995f, "Player up did not follow planet curvature while walking.");
            Assert.Greater(Vector3.Dot(cam.transform.up, controller.CurrentUp), 0.98f, "Camera drifted from radial up while walking.");
            log.AppendLine("walk_distance=" + walkDistance.ToString("F3", CultureInfo.InvariantCulture) + " up_dot=" + Vector3.Dot(controller.CurrentUp, walkStartUp).ToString("F5", CultureInfo.InvariantCulture));

            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Vector3 sprintStart = controller.FeetPosition;
            for (int i = 0; i < 60; i++) controller.StepSimulation(1f / 60f, new Vector2(0f, 1f), Vector2.zero, false, true);
            float sprintDistance = Vector3.Distance(sprintStart, controller.FeetPosition);
            Assert.Greater(sprintDistance, walkDistance * 1.15f, "Sprint did not move faster than walking.");

            // Jump.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            Vector3 jumpStart = controller.FeetPosition;
            float jumpStartRadius = jumpStart.magnitude;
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

            // Reset.
            controller.ResetToSpawn();
            Assert.Less(Vector3.Distance(controller.FeetPosition, spawnFeet), 0.35f, "Reset did not return to spawn.");
            Assert.Less(controller.Velocity.magnitude, 0.01f, "Reset did not clear velocity.");

            // Flashlight switching.
            bool initialState = controller.FlashlightOn;
            controller.ToggleFlashlight();
            Assert.AreEqual(!initialState, controller.FlashlightOn, "Flashlight toggle failed.");
            Assert.AreEqual(controller.FlashlightOn, renderer.FlashlightOn, "Renderer flashlight state mismatch.");
            controller.ToggleFlashlight();
            Assert.AreEqual(initialState, controller.FlashlightOn, "Flashlight did not toggle back.");

            // Rendering modes and UI.
            foreach (DemoRenderMode mode in Enum.GetValues(typeof(DemoRenderMode)))
            {
                renderer.SetRenderMode(mode);
                yield return null;
                Assert.AreEqual(mode, renderer.CurrentMode, "Render mode did not switch.");
                Assert.AreEqual(PlayableDemoTerrainRenderer.GetModeName(mode), renderer.CurrentModeName, "Mode name mismatch.");
                Assert.AreEqual(renderer.CurrentModeName, ui.CurrentModeLabel, "UI mode label mismatch.");
            }
            renderer.SetRenderMode(DemoRenderMode.Shaded);
            DemoRenderMode cycled = renderer.CycleRenderMode();
            Assert.AreEqual(DemoRenderMode.Wireframe, cycled, "CycleRenderMode did not advance from Shaded.");
            renderer.SetRenderMode(DemoRenderMode.Shaded);
            bool visBefore = ui.overlayVisible;
            ui.ToggleOverlay();
            Assert.AreEqual(!visBefore, ui.overlayVisible, "F2 overlay toggle failed.");
            ui.ToggleOverlay();
            Assert.AreEqual(visBefore, ui.overlayVisible, "Overlay did not toggle back.");

            // Walk across the LOD transition at z = spawn z (surface only).
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            string lodBefore = controller.CurrentLodLabel;
            Vector3 lodStart = controller.FeetPosition;
            Vector3 lodTarget = new Vector3(lodStart.x + 8.0f, lodStart.y, lodStart.z);
            WalkToward(controller, lodTarget, 4.0f, log, "lod");
            string lodAfter = controller.CurrentLodLabel;
            log.AppendLine("lod_walk start=" + Fmt(lodStart) + " end=" + Fmt(controller.FeetPosition) + " before=" + lodBefore + " after=" + lodAfter + " grounded=" + controller.IsGrounded);
            Assert.AreNotEqual(lodBefore, lodAfter, "Did not cross the LOD boundary.");
            Assert.IsTrue(controller.IsGrounded, "Player is not grounded on the coarse side.");
            Assert.Greater(controller.FeetPosition.magnitude, 20f, "Player fell through the surface crossing LOD.");

            // Guided surface walk toward the front cave entrance.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            WalkToward(controller, new Vector3(0.63f, 24.0f, -6.4f), 4.0f, log, "approach");
            log.AppendLine("approach feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_mid=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
            WalkToward(controller, new Vector3(0.63f, 23.9f, -5.2f), 3.0f, log, "mouth");
            log.AppendLine("mouth feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_mid=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
            WalkToward(controller, new Vector3(0.63f, 23.4f, -4.2f), 3.0f, log, "entrance");
            log.AppendLine("entrance feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_mid=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
            Assert.IsTrue(controller.FeetPosition.z > -5.2f && controller.FeetPosition.z < -3.1f && controller.FeetPosition.x > -1.7f && controller.FeetPosition.x < 3.0f, "Player did not move underneath the overhang footprint.");
            WalkToward(controller, new Vector3(0.63f, 22.7f, -3.0f), 3.0f, log, "tunnel1");
            log.AppendLine("tunnel1 feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_mid=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
            WalkToward(controller, new Vector3(0.63f, 22.2f, -1.5f), 3.0f, log, "tunnel2");
            log.AppendLine("tunnel2 feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded + " density_mid=" + TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f).ToString("F3", CultureInfo.InvariantCulture));
            Assert.Greater(controller.FeetPosition.z, -2.8f, "Player did not enter the main cave tunnel.");
            Assert.Greater(TerrainCollisionField.Density(controller.FeetPosition + controller.CurrentUp * 0.9f), 0f, "Player is not inside the cave passage.");

            // Cave interior evidence: looking deeper along the passage with and without wireframe.
            Vector3 caveLook = new Vector3(0.63f, 22.8f, 0.8f);
            controller.SetFacing(caveLook - controller.FeetPosition);
            renderer.SetRenderMode(DemoRenderMode.Shaded);
            controller.SetFlashlight(true);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "02_cave_inside_shaded.png", cam, "cave_inside_shaded", log);
            renderer.SetRenderMode(DemoRenderMode.Wireframe);
            yield return WaitFrames(8);
            CapturePng(target, outDir, "03_cave_inside_wireframe.png", cam, "cave_inside_wireframe", log);
            renderer.SetRenderMode(DemoRenderMode.Shaded);

            // Under the overhang: stand outside the front lip, on the lower approach,
            // and look up at the protruding rock brow and its underside.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            WalkToward(controller, new Vector3(3.1f, 23.2f, -7.7f), 5.0f, log, "overhang_side");
            Vector3 underFeet = controller.FeetPosition;
            Vector3 underUp = controller.CurrentUp;
            Vector3 eyePos = underFeet + underUp * controller.eyeHeight;
            Vector3 browLook = new Vector3(0.63f, 25.20f, -4.85f);
            Vector3 toBrow = browLook - eyePos;
            controller.SetFacing(toBrow);
            float elevationDeg = Mathf.Asin(Mathf.Clamp(Vector3.Dot(toBrow.normalized, underUp), -1f, 1f)) * Mathf.Rad2Deg;
            if (Mathf.Abs(elevationDeg) > 1f) controller.StepSimulation(1f / 60f, Vector2.zero, new Vector2(0f, elevationDeg), false, false);
            yield return WaitFrames(8);
            log.AppendLine("overhang_view feet=" + Fmt(underFeet) + " eye=" + Fmt(eyePos) + " browLook=" + Fmt(browLook) + " elevationDeg=" + elevationDeg.ToString("F1", CultureInfo.InvariantCulture) + " forward=" + Fmt(cam.transform.forward));
            Assert.Less(underFeet.z, -5.2f, "Overhang viewpoint should be in front of the protruding brow.");
            Assert.Greater(cam.transform.forward.y, 0.05f, "Camera did not look upward toward the overhang underside.");
            CapturePng(target, outDir, "04_under_overhang_shaded.png", cam, "under_overhang_shaded", log);

            // LOD seam view: stand just on the coarse side, look back across x=0 and down.
            controller.ResetToSpawn();
            for (int i = 0; i < 30; i++) controller.StepSimulation(1f / 60f, Vector2.zero, Vector2.zero, false, false);
            WalkToward(controller, new Vector3(3.2f, 23.2f, -6.8f), 4.0f, log, "seam_view_walk");
            Vector3 seamFeet = controller.FeetPosition;
            controller.SetFacing(new Vector3(-1f, 0f, 0f));
            controller.StepSimulation(1f / 60f, Vector2.zero, new Vector2(0f, -10f), false, false);
            controller.SetFlashlight(true);
            yield return WaitFrames(6);
            cameraConfigs.Clear();
            foreach (DemoRenderMode mode in new[] { DemoRenderMode.Shaded, DemoRenderMode.Wireframe, DemoRenderMode.ShadedWireframe, DemoRenderMode.Normals, DemoRenderMode.LodColors })
            {
                renderer.SetRenderMode(mode);
                yield return WaitFrames(8);
                string modeFile = ModeFile(mode);
                float nonBg = CapturePng(target, outDir, modeFile, cam, "mode_" + mode, log);
                if (mode == DemoRenderMode.Wireframe)
                {
                    File.Copy(Path.Combine(outDir, modeFile), Path.Combine(outDir, "05_lod_transition_wireframe.png"), true);
                    log.AppendLine("lod_transition_wireframe camera=" + Fmt(cam.transform.position) + " forward=" + Fmt(cam.transform.forward) + " feet=" + Fmt(seamFeet));
                }
                if (mode == DemoRenderMode.LodColors)
                {
                    log.AppendLine("lod_colors_pixels blue=" + lastBlue + " orange=" + lastOrange + " seam_feet=" + Fmt(seamFeet));
                    Assert.Greater(lastBlue, 3000, "LOD Colors view does not show the fine region.");
                    Assert.Greater(lastOrange, 3000, "LOD Colors view does not show the coarse region.");
                }
            }
            renderer.SetRenderMode(DemoRenderMode.Shaded);
            log.AppendLine("sidePocketBarrierSample=" + TerrainCollisionField.Density(new Vector3(-1.0f, 22.7f, -1.0f)).ToString("F3", CultureInfo.InvariantCulture) + " (existing fixed field closes side pocket from tunnel)");

            File.WriteAllText(Path.Combine(outDir, "playable_demo_smoke_log.txt"), log.ToString());
            Debug.Log("[PlayableDemoTest]\n" + log);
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

        static readonly List<string> cameraConfigs = new List<string>();
        static int lastBlue;
        static int lastOrange;

        static string ModeFile(DemoRenderMode mode)
        {
            switch (mode)
            {
                case DemoRenderMode.Shaded: return "06_mode_shaded.png";
                case DemoRenderMode.Wireframe: return "07_mode_wireframe.png";
                case DemoRenderMode.ShadedWireframe: return "08_mode_shaded_wireframe.png";
                case DemoRenderMode.Normals: return "09_mode_normals.png";
                case DemoRenderMode.LodColors: return "10_mode_lod_colors.png";
                default: return "mode_unknown.png";
            }
        }

        static float CapturePng(RenderTexture source, string directory, string fileName, Camera cam, string label, StringBuilder log)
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
            int nonBg = 0; int blue = 0; int orange = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (Math.Abs(p.r - bg.r) > 10 || Math.Abs(p.g - bg.g) > 10 || Math.Abs(p.b - bg.b) > 10) nonBg++;
                if (p.b > p.r + 25 && p.b > 80) blue++;
                if (p.r > p.b + 25 && p.r > 80) orange++;
            }
            UnityEngine.Object.Destroy(texture);
            lastBlue = blue;
            lastOrange = orange;
            float frac = pixels.Length > 0 ? (float)nonBg / pixels.Length : 0f;
            log.AppendLine("capture " + fileName + " mode=" + label + " camPos=" + Fmt(cam.transform.position) + " camForward=" + Fmt(cam.transform.forward) + " camUp=" + Fmt(cam.transform.up) + " fov=" + cam.fieldOfView.ToString("F1", CultureInfo.InvariantCulture) + " nonBg=" + frac.ToString("F4", CultureInfo.InvariantCulture) + " blue=" + blue + " orange=" + orange);
            return frac;
        }

        static bool WalkToward(PlayableFirstPersonController controller, Vector3 target, float maxSeconds, StringBuilder log, string label)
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
            log.AppendLine("walk_" + label + " target=" + Fmt(target) + " feet=" + Fmt(controller.FeetPosition) + " grounded=" + controller.IsGrounded);
            return true;
        }
    }
}
