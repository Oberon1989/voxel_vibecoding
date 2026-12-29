using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelV2.EditorTools
{
    public static class V2SceneBuilder
    {
        const string ScenePath = "Assets/VoxelV2/VoxelV2Demo.unity";

        public static void Build()
        {
            // New empty scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = light;

            // Planet root
            var planetGo = new GameObject("Voxel Planet");
            planetGo.transform.position = Vector3.zero;

            var hierarchy = planetGo.AddComponent<VoxelGpuHierarchy>();
            var planet = planetGo.AddComponent<VoxelPlanet>();
            var renderer = planetGo.AddComponent<VoxelPlanetGpuRenderer>();
            var collider = planetGo.AddComponent<VoxelGpuCollider>();

            // Assign assets
            var def = AssetDatabase.LoadAssetAtPath<VoxelPlanetDefinition>(
                "Assets/VoxelV2/VoxelPlanetDefinition.asset");
            var density = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/VoxelV2/ComputeShaders/V/VoxelDensity.compute");
            var renderShader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/VoxelV2/ComputeShaders/VoxelPlanetGpu.shader");
            var renderArgs = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                "Assets/VoxelV2/ComputeShaders/VoxelPlanetRenderArgs.compute");

            if (def == null) Debug.LogError("V2SceneBuilder: planet definition not found");
            if (density == null) Debug.LogError("V2SceneBuilder: density compute not found");
            if (renderShader == null) Debug.LogError("V2SceneBuilder: render shader not found");
            if (renderArgs == null) Debug.LogError("V2SceneBuilder: render args compute not found");

            // Wire via SerializedObject to set private serialized fields
            SetField(hierarchy, "voxelDensityShader", density);
            SetField(planet, "definition", def);
            SetField(planet, "gpuHierarchy", hierarchy);
            SetField(renderer, "planet", planet);
            SetField(renderer, "renderShader", renderShader);
            SetField(renderer, "renderArgsShader", renderArgs);
            SetField(renderer, "directionalLight", light);
            SetField(collider, "hierarchy", hierarchy);

            // Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 100000f;
            cam.fieldOfView = 60f;
            float radius = (def != null ? def.PlanetRadius : 30000f);
            float camDist = radius + 10f;
            if (camDist < 80f) camDist = 80f;
            camGo.transform.position = new Vector3(0f, 0f, camDist);
            camGo.transform.LookAt(Vector3.zero);

            // Set lodTarget on planet to camera
            SetField(planet, "lodTarget", camGo.transform);

            // Simple player movement (optional, for parity) - skip to keep static camera for capture
            // Actually add it for input parity but capture uses camera transforms anyway.

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[V2SceneBuilder] saved {ScenePath}");
        }

        static void SetField(Object target, string fieldName, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop == null)
            {
                Debug.LogError($"V2SceneBuilder: field '{fieldName}' not found on {target.GetType().Name}");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}