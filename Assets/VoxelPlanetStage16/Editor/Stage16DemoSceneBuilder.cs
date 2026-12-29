using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelPlanetStage16.Editor
{
    public static class Stage16DemoSceneBuilder
    {
        public const string ScenePath = "Assets/VoxelPlanetStage16/Scenes/VoxelPlanetStage16Demo.unity";

        public static void BuildScene()
        {
            Directory.CreateDirectory("Assets/VoxelPlanetStage16/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 260f, 1500f);
            cam.transform.LookAt(Vector3.zero);
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 6000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.015f, 0.025f, 0.05f, 1f);
            camGo.AddComponent<AudioListener>();

            var lightGo = new GameObject("Sun Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.color = new Color(1f, 0.96f, 0.88f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            var demoGo = new GameObject("Stage16PlanetDemo");
            var demo = demoGo.AddComponent<Stage16DemoController>();
            demo.cam = cam;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.18f, 0.21f, 0.27f, 1f);
            RenderSettings.skybox = null;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Stage16DemoSceneBuilder] Saved " + ScenePath);
        }
    }
}
