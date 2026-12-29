using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace VoxelComponentDCProtoStage5_3Exp.EditorTools
{
    public static class Stage5_3DiagnosticBatch
    {
        private const string ScenePath = "Assets/VoxelComponentDCProtoStage5_3Exp/Scenes/Stage5_3_MixedLOD_Diagnostic.unity";

        public static void BuildScene()
        {
            Directory.CreateDirectory("Assets/VoxelComponentDCProtoStage5_3Exp/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Stage5_3_DiagnosticCamera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.001f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.065f, 0.08f, 1f);
            cam.allowHDR = false;
            cam.allowMSAA = true;
            camGo.transform.position = new Vector3(1.2f, 1.0f, 1.2f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.25f, 0.25f, 0.25f) - camGo.transform.position);

            var lightGo = new GameObject("Stage5_3_DiagnosticLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.color = new Color(1f, 0.97f, 0.92f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.28f, 0.30f, 0.34f, 1f);
            RenderSettings.fog = false;

            var terrainGo = new GameObject("Stage5_3_GPU_Terrain_Generator");
            var renderer = terrainGo.AddComponent<CadcStage5Renderer>();
            renderer.ShowWireframe = false;
            renderer.ShowLODBoundaries = false;
            renderer.ShowRejectedDiagnostic = true;
            var controller = terrainGo.AddComponent<CadcStage5_3DiagnosticController>();
            controller.diagnosticCamera = cam;
            controller.diagnosticLight = light;
            controller.terrainRenderer = renderer;
            controller.captureWidth = 1280;
            controller.captureHeight = 720;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("STAGE5_3_SCENE_BUILT " + ScenePath);
        }

        private static string GetArg(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return fallback;
        }

        public static void Run()
        {
            string outDir = GetArg("-stage53out", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage5_3/Screenshots"));
            string metaDir = GetArg("-stage53meta", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage5_3/ScreenshotMetadata"));
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var controller = UnityEngine.Object.FindFirstObjectByType<CadcStage5_3DiagnosticController>();
                if (controller == null)
                {
                    Debug.LogError("STAGE5_3_BATCH_ERROR scene controller not found");
                    EditorApplication.Exit(2);
                    return;
                }
                controller.EnsureSceneReferences();
                Debug.Log("STAGE5_3_BATCH_START scene=" + ScenePath + " unity=" + Application.unityVersion + " gpu=" + SystemInfo.graphicsDeviceName + " api=" + SystemInfo.graphicsDeviceVersion + " graphicsDeviceType=" + SystemInfo.graphicsDeviceType);
                controller.CaptureAll(outDir, metaDir);
                Debug.Log("STAGE5_3_BATCH_DONE captures=" + Directory.GetFiles(Path.Combine(outDir), "*.png").Length);
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError("STAGE5_3_BATCH_EXCEPTION " + ex);
                EditorApplication.Exit(1);
            }
        }
    }
}
