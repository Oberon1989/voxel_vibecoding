using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelV2.EditorTools
{
    public static class V2NoisyTestSceneBuilder
    {
        const string DefinitionPath =
            "Assets/VoxelV2/VoxelPlanetDefinition_NoisyTest.asset";

        const string ScenePath =
            "Assets/VoxelPlanetEngine/Scenes/Tests/AdaptiveDC_Noisy_Test.unity";

        public static void Build()
        {
            if (File.Exists(ScenePath))
            {
                Debug.LogError(
                    "[V2NoisyTestSceneBuilder] Scene already exists: " +
                    ScenePath
                );
                return;
            }

            if (!AssetDatabase.IsValidFolder(
                    "Assets/VoxelPlanetEngine/Scenes"))
            {
                AssetDatabase.CreateFolder(
                    "Assets/VoxelPlanetEngine",
                    "Scenes"
                );
            }

            if (!AssetDatabase.IsValidFolder(
                    "Assets/VoxelPlanetEngine/Scenes/Tests"))
            {
                AssetDatabase.CreateFolder(
                    "Assets/VoxelPlanetEngine/Scenes",
                    "Tests"
                );
            }

            var definition =
                CreateDefinition();

            var scene =
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene,
                    NewSceneMode.Single
                );

            var lightGo =
                new GameObject("Directional Light");
            var light =
                lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            lightGo.transform.rotation =
                Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = light;

            var planetGo =
                new GameObject("Voxel Planet");
            planetGo.transform.position = Vector3.zero;

            var hierarchy =
                planetGo.AddComponent<VoxelGpuHierarchy>();
            var planet =
                planetGo.AddComponent<VoxelPlanet>();
            var renderer =
                planetGo.AddComponent<VoxelPlanetGpuRenderer>();
            var collider =
                planetGo.AddComponent<VoxelGpuCollider>();

            var def =
                AssetDatabase.LoadAssetAtPath<
                    VoxelPlanetDefinition>(DefinitionPath);
            var density =
                AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/VoxelV2/ComputeShaders/V/VoxelDensity.compute");
            var renderShader =
                AssetDatabase.LoadAssetAtPath<Shader>(
                    "Assets/VoxelV2/ComputeShaders/VoxelPlanetGpu.shader");
            var renderArgs =
                AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/VoxelV2/ComputeShaders/VoxelPlanetRenderArgs.compute");

            if (def == null)
                Debug.LogError("V2NoisyTestSceneBuilder: planet definition not found");
            if (density == null)
                Debug.LogError("V2NoisyTestSceneBuilder: density compute not found");
            if (renderShader == null)
                Debug.LogError("V2NoisyTestSceneBuilder: render shader not found");
            if (renderArgs == null)
                Debug.LogError("V2NoisyTestSceneBuilder: render args compute not found");

            SetObject(hierarchy, "voxelDensityShader", density);
            SetObject(planet, "definition", def);
            SetObject(planet, "gpuHierarchy", hierarchy);
            SetObject(renderer, "planet", planet);
            SetObject(renderer, "renderShader", renderShader);
            SetObject(renderer, "renderArgsShader", renderArgs);
            SetObject(renderer, "directionalLight", light);
            SetObject(collider, "hierarchy", hierarchy);

            var camGo =
                new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam =
                camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor =
                new Color(0.03f, 0.05f, 0.09f);
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 100000f;
            cam.fieldOfView = 60f;

            float radius =
                def != null ? def.PlanetRadius : 30000f;
            float camDist = 34000f;
            if (camDist < 80f)
                camDist = 80f;

            camGo.transform.position =
                new Vector3(0f, 0f, camDist);
            camGo.transform.LookAt(Vector3.zero);

            camGo.AddComponent<NoisyTestFlyCamera>();

            SetObject(planet, "lodTarget", camGo.transform);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                "[V2NoisyTestSceneBuilder] saved " +
                ScenePath
            );
        }

        static VoxelPlanetDefinition CreateDefinition()
        {
            var existing =
                AssetDatabase.LoadAssetAtPath<
                    VoxelPlanetDefinition>(DefinitionPath);

            if (existing != null)
                return existing;

            var definition =
                ScriptableObject.CreateInstance<
                    VoxelPlanetDefinition>();

            var so =
                new SerializedObject(definition);
            SetSerializedFloat(
                so, "planetRadius", 30000.0f);
            SetSerializedInt(
                so, "noiseSeed", 12345);
            SetSerializedFloat(
                so, "noiseFrequency", 0.00025f);
            SetSerializedFloat(
                so, "noiseHeight", 4000.0f);

            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.CreateAsset(
                definition,
                DefinitionPath
            );

            return definition;
        }

        static void SetObject(
            Object target,
            string fieldName,
            Object value)
        {
            var so =
                new SerializedObject(target);
            var prop =
                so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogError(
                    "V2NoisyTestSceneBuilder: field '" +
                    fieldName +
                    "' not found on " +
                    target.GetType().Name
                );
                return;
            }

            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetSerializedFloat(
            SerializedObject so,
            string fieldName,
            float value)
        {
            var prop =
                so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogError(
                    "V2NoisyTestSceneBuilder: float field '" +
                    fieldName +
                    "' not found."
                );
                return;
            }

            prop.floatValue = value;
        }

        static void SetSerializedInt(
            SerializedObject so,
            string fieldName,
            int value)
        {
            var prop =
                so.FindProperty(fieldName);

            if (prop == null)
            {
                Debug.LogError(
                    "V2NoisyTestSceneBuilder: int field '" +
                    fieldName +
                    "' not found."
                );
                return;
            }

            prop.intValue = value;
        }
    }
}
