using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelTerrainDelivery.EditorTools
{
    public static class VoxelTerrainDeliverySceneBuilder
    {
        public const string ScenePath = "Assets/VoxelTerrainDelivery/TerrainDeliveryDemo.unity";

        [MenuItem("Tools/Voxel Terrain Delivery/Rebuild Demo Scene")]
        public static void Build()
        {
            Directory.CreateDirectory("Assets/VoxelTerrainDelivery");
            AssetDatabase.Refresh();

            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/VoxelTerrainDelivery/VoxelTerrainGpu.compute");
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/VoxelTerrainDelivery/VoxelTerrainGpu.shader");
            if (compute == null) { Debug.LogError("VoxelTerrainGpu.compute not found"); return; }
            if (shader == null) { Debug.LogError("VoxelTerrainGpu.shader not found"); return; }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.96f, 0.88f);
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.LookRotation(new Vector3(-0.35f, -0.85f, 0.4f));
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.20f, 0.24f, 0.30f);

            var terrainGo = new GameObject("Voxel Terrain Delivery");
            var renderer = terrainGo.AddComponent<VoxelTerrainDeliveryRenderer>();
            renderer.computeShader = compute;
            renderer.renderShader = shader;
            renderer.sunDirection = new Vector3(0.35f, 0.85f, -0.4f);

            var cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.045f, 0.075f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 48f;
            cameraGo.transform.position = new Vector3(6.2f, 30.8f, -15.8f);
            cameraGo.transform.LookAt(new Vector3(0.0f, 24.7f, 0.0f));
            cameraGo.AddComponent<AudioListener>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[VoxelTerrainDelivery] Saved scene {ScenePath}");
        }
    }
}
