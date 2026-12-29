using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelTerrainDelivery.PlayableDemo.EditorTools
{
    public static class PlayableDemoSceneBuilder
    {
        public const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/VoxelPlanetPlayableDemo.unity";

        [MenuItem("Tools/Voxel Terrain Delivery/Build Playable Demo Scene")]
        public static void Build()
        {
            Directory.CreateDirectory("Assets/VoxelTerrainDelivery/Scenes");
            AssetDatabase.Refresh();

            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/VoxelTerrainDelivery/VoxelTerrainGpu.compute");
            Shader shaded = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/VoxelTerrainDelivery/PlayableDemo/Shaders/PlayableTerrainShaded.shader");
            Shader wire = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/VoxelTerrainDelivery/PlayableDemo/Shaders/PlayableTerrainWireframe.shader");
            Shader depth = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/VoxelTerrainDelivery/PlayableDemo/Shaders/PlayableTerrainDepth.shader");
            if (compute == null) { Debug.LogError("VoxelTerrainGpu.compute not found"); return; }
            if (shaded == null) { Debug.LogError("PlayableTerrainShaded.shader not found"); return; }
            if (wire == null) { Debug.LogError("PlayableTerrainWireframe.shader not found"); return; }
            if (depth == null) { Debug.LogError("PlayableTerrainDepth.shader not found"); return; }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Vector3 sunDir = new Vector3(0.35f, 0.85f, -0.4f).normalized;
            var sunGo = new GameObject("Sun");
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.96f, 0.88f);
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.LookRotation(-sunDir);
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.17f, 0.20f, 0.25f);

            var terrainGo = new GameObject("Voxel Terrain");
            var terrain = terrainGo.AddComponent<PlayableDemoTerrainRenderer>();
            terrain.computeShader = compute;
            terrain.shadedShader = shaded;
            terrain.wireframeShader = wire;
            terrain.depthShader = depth;
            terrain.sunDirection = sunDir;
            terrain.sunColor = new Color(1.0f, 0.96f, 0.88f, 1.0f);
            terrain.ambient = new Color(0.24f, 0.28f, 0.34f, 1.0f);
            terrain.flashlightOn = true;

            var playerGo = new GameObject("Player");
            var controller = playerGo.AddComponent<PlayableFirstPersonController>();

            var cameraGo = new GameObject("Player Camera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.SetParent(playerGo.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, controller.eyeHeight, 0f);
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.045f, 0.075f, 1f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 70f;
            cameraGo.AddComponent<AudioListener>();
            controller.playerCamera = camera;
            controller.terrainRenderer = terrain;

            Vector3 spawnPoint;
            Vector3 spawnNormal;
            TerrainCollisionField.FindSurfaceRadial(controller.spawnDirection, out spawnPoint, out spawnNormal);
            Vector3 up = spawnPoint.normalized;
            Vector3 lookForward = Vector3.ProjectOnPlane(controller.spawnLookTarget - spawnPoint, up);
            if (lookForward.sqrMagnitude < 1e-6f) lookForward = Vector3.Cross(up, Vector3.right);
            playerGo.transform.position = spawnPoint;
            playerGo.transform.rotation = Quaternion.LookRotation(lookForward.normalized, up);

            terrain.viewCamera = camera;

            var uiGo = new GameObject("Demo UI");
            var ui = uiGo.AddComponent<PlayableDemoUI>();
            ui.controller = controller;
            ui.terrainRenderer = terrain;

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PlayableDemo] Saved scene " + ScenePath);
        }
    }
}
