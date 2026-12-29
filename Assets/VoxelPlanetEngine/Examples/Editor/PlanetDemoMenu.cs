using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VoxelPlanetEngine.Characters;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Debugging;
using VoxelPlanetEngine.Generation;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.EditorTools
{
    /// <summary>
    /// Creates the Stage 1..5 demo scene as a real asset. Runnable from the menu
    /// (Tools > Voxel Planet > Create Density Demo Scene) and headlessly with
    /// <c>-executeMethod VoxelPlanetEngine.EditorTools.PlanetDemoMenu.CreateDensityDemoScene</c>.
    ///
    /// The scene has no camera of its own: the character prefab brings the eye camera and the
    /// first-person stack, and it is spawned <see cref="SpawnAltitude"/> metres above the surface.
    /// </summary>
    public static class PlanetDemoMenu
    {
        public const string ScenePath = "Assets/VoxelPlanetEngine/Examples/PlanetDemo/PlanetDensityDemo.unity";

        /// <summary>Height of the spawned character above the sampled surface, metres.</summary>
        public const float SpawnAltitude = 50f;

        [MenuItem("Tools/Voxel Planet/Create Density Demo Scene")]
        public static void CreateDensityDemoScene()
        {
            GameObject characterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabMenu.PrefabPath);
            if (characterPrefab == null)
            {
                Debug.LogError($"[VoxelPlanetEngine] Cannot build demo: character prefab missing at " +
                               $"{CharacterPrefabMenu.PrefabPath}. Run Tools > Voxel Planet > Create FPS Character Prefab first.");
                return;
            }

            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var planetObject = new GameObject("Voxel Planet");
            var manager = planetObject.AddComponent<VoxelPlanetManager>();
            planetObject.AddComponent<OctreeManager>();
            planetObject.AddComponent<VoxelPlanetEngine.Mesh.OctreeMeshBuilder>();
            planetObject.AddComponent<PlanetMeshVisualizer>();
            planetObject.AddComponent<PlanetProfiler>();

            if (!PlanetGenerator.TryBuildParameters(manager.Settings, out PlanetParameters parameters, out string error))
            {
                Debug.LogError($"[VoxelPlanetEngine] Cannot build demo: {error}");
                return;
            }

            Vector3 anchor = PlanetGenerator.AnchorPoint(parameters, manager.Settings.SurfaceAnchorDirection);
            Vector3 center = new Vector3((float)parameters.CenterX, (float)parameters.CenterY, (float)parameters.CenterZ);
            Vector3 up = (anchor - center).normalized;
            PlanetCoordinates.SurfaceBasis(up, out Vector3 east, out Vector3 north);

            // Player: the prefab carries CharacterController, spherical-gravity motor, eye camera
            // and the procedural walk. Spawned above the real density surface, not the reference
            // sphere, so 50 m is 50 m even on a mountain slope.
            float surfaceRadius = SurfaceRadiusAlong(parameters, up);
            Vector3 spawn = center + up * (surfaceRadius + SpawnAltitude);

            var character = (GameObject)PrefabUtility.InstantiatePrefab(characterPrefab);
            character.name = "Planet FPS Character";
            character.transform.position = spawn;
            character.transform.rotation = SphericalGravity.BuildRotation(0f, up);

            var motor = character.GetComponent<PlanetCharacterMotor>();
            if (motor != null)
            {
                var motorProperties = new SerializedObject(motor);
                motorProperties.FindProperty("_startYaw").floatValue = 0f;
                // The voxel surface has no colliders until Stage 9, so the demo hovers instead of
                // falling through the planet. Press F in play mode to walk (and fall).
                motorProperties.FindProperty("_startInFlight").boolValue = true;
                motorProperties.ApplyModifiedPropertiesWithoutUndo();
            }

            Camera eye = character.GetComponentInChildren<Camera>(true);
            if (eye != null)
            {
                eye.clearFlags = CameraClearFlags.SolidColor;
                eye.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
            }

            // Stage 5: the player is kept on the scene origin, so the numbers Unity and the GPU
            // work with stay small; the accumulated offset lives in double precision.
            var floatingOrigin = planetObject.AddComponent<FloatingOrigin>();
            var originProperties = new SerializedObject(floatingOrigin);
            originProperties.FindProperty("_target").objectReferenceValue = character.transform;
            SerializedProperty roots = originProperties.FindProperty("_roots");
            roots.arraySize = 1;
            roots.GetArrayElementAtIndex(0).objectReferenceValue = planetObject.transform;
            originProperties.ApplyModifiedPropertiesWithoutUndo();

            var lightObject = new GameObject("Directional Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(0.35f, -0.72f, -0.6f));
            // A 50 km planet under one uncascaded shadow map self-shadows into dark teeth on every
            // large triangle. Shadows need cascades over kilometres before they can be switched on.
            light.shadows = LightShadows.None;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeGameObject = character;

            Debug.Log($"[VoxelPlanetEngine] Density demo scene created at {ScenePath} " +
                      $"(planet radius {parameters.Radius / 1000f:F1} km, GPU Dual Contouring mesh, " +
                      $"character at {SpawnAltitude:F0} m above the surface, facing {north}).");
        }

        /// <summary>
        /// Radius of the outermost solid-to-air crossing along <paramref name="direction"/>, from the
        /// same CPU density reference the GPU mirrors. Used only for placement, never per frame.
        /// </summary>
        public static float SurfaceRadiusAlong(in PlanetParameters parameters, Vector3 direction)
        {
            Vector3 dir = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.up;
            var center = new Float3((float)parameters.CenterX, (float)parameters.CenterY, (float)parameters.CenterZ);
            float amplitude = parameters.ContinentAmplitude + parameters.MountainAmplitude +
                              parameters.LocalAmplitude + parameters.OverhangAmplitude;
            float low = Mathf.Max(parameters.Radius - amplitude - 200f, parameters.Radius * 0.5f);
            float high = parameters.Radius + amplitude + 200f;

            // Caves make the field sign-change below the surface, so keep the *last* solid->air
            // crossing on the way out: that one is the real surface.
            const float step = 8f;
            float found = parameters.Radius;
            float previousRadius = low;
            float previousDensity = DensityAt(center, dir, parameters, previousRadius);
            for (float radius = low + step; radius <= high; radius += step)
            {
                float density = DensityAt(center, dir, parameters, radius);
                if (previousDensity > 0f && density <= 0f)
                {
                    float a = previousRadius;
                    float b = radius;
                    for (int i = 0; i < 24; i++)
                    {
                        float middle = (a + b) * 0.5f;
                        if (DensityAt(center, dir, parameters, middle) > 0f)
                        {
                            a = middle;
                        }
                        else
                        {
                            b = middle;
                        }
                    }
                    found = (a + b) * 0.5f;
                }
                previousRadius = radius;
                previousDensity = density;
            }
            return found;
        }

        static float DensityAt(Float3 center, Vector3 dir, in PlanetParameters parameters, float radius)
        {
            var position = center + new Float3(dir.x, dir.y, dir.z) * radius;
            return PlanetDensityCpu.SampleDensity(parameters, position);
        }
    }
}
