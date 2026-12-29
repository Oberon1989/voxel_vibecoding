using UnityEditor;
using UnityEngine;
using VoxelPlanetEngine.Characters;

namespace VoxelPlanetEngine.EditorTools
{
    /// <summary>
    /// Builds the first-person character prefab from the downloaded protective-suit model:
    /// CharacterController + spherical-gravity motor + roll-free FPS camera + procedural walk,
    /// with the model scaled to human height and its built-in Standard materials converted to URP.
    ///
    /// Menu: Tools > Voxel Planet > Create FPS Character Prefab.
    /// Headless: -executeMethod VoxelPlanetEngine.EditorTools.CharacterPrefabMenu.CreateFpsCharacterPrefab
    /// </summary>
    public static class CharacterPrefabMenu
    {
        public const string ModelPath = "Assets/Sky_Protective_suit/Prefab/sky_protectiv_suit_rig_UNITY.prefab";
        public const string PrefabFolder = "Assets/VoxelPlanetEngine/Prefabs";
        public const string MaterialFolder = PrefabFolder + "/Materials";
        public const string PrefabPath = PrefabFolder + "/PlanetFPSCharacter.prefab";

        const string TextureFolder = "Assets/Sky_Protective_suit/Textures";
        const float TargetHeight = 1.8f;

        [MenuItem("Tools/Voxel Planet/Create FPS Character Prefab")]
        public static void CreateFpsCharacterPrefab()
        {
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (modelAsset == null)
            {
                Debug.LogError($"[VoxelPlanetEngine] Character model not found: {ModelPath}");
                return;
            }

            EnsureFolder(PrefabFolder);
            EnsureFolder(MaterialFolder);

            Material suit = BuildMaterial("ProtectiveSuitURP", false);
            Material glass = BuildMaterial("ProtectiveSuitGlassURP", true);

            var root = new GameObject("PlanetFPSCharacter");
            var controller = root.AddComponent<CharacterController>();
            controller.height = TargetHeight;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, TargetHeight * 0.5f, 0f);
            controller.slopeLimit = 50f;
            controller.stepOffset = 0.4f;
            controller.skinWidth = 0.02f;

            GameObject visual = Object.Instantiate(modelAsset);
            visual.name = "Suit";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            float rawHeight = Mathf.Max(0.01f, WorldBounds(visual).size.y);
            float scale = TargetHeight / rawHeight;
            visual.transform.localScale = Vector3.one * scale;
            visual.transform.position += Vector3.up * (root.transform.position.y - WorldBounds(visual).min.y);

            int converted = 0;
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                Material[] source = renderer.sharedMaterials;
                var target = new Material[source.Length];
                for (int i = 0; i < source.Length; i++)
                {
                    bool isGlass = source[i] != null && source[i].name.ToLowerInvariant().Contains("glass");
                    target[i] = isGlass ? glass : suit;
                    converted++;
                }
                renderer.sharedMaterials = target;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            var eye = new GameObject("Eye Camera");
            eye.transform.SetParent(root.transform, false);
            eye.transform.localPosition = new Vector3(0f, TargetHeight * 0.9f, 0.08f);
            var camera = eye.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 12000f;
            camera.fieldOfView = 70f;
            eye.AddComponent<AudioListener>();

            // The demo scene no longer owns a camera: this one is Camera.main, so the mesh
            // visualiser and the floating origin find it.
            eye.tag = "MainCamera";

            // References are resolved by the components themselves (name lookup in the rig and
            // GetComponentInParent), so the prefab needs no manual wiring.
            root.AddComponent<PlanetCharacterMotor>();
            root.AddComponent<PlanetFirstPersonCamera>();
            root.AddComponent<HumanoidWalk>();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[VoxelPlanetEngine] FPS character prefab created at {PrefabPath}: " +
                      $"model height {rawHeight:F2} m scaled by {scale:F3}, {converted} material slot(s) " +
                      "converted to URP, CharacterController + spherical gravity + procedural walk.");
        }

        /// <summary>URP/Lit material with the suit textures; the glass variant is transparent.</summary>
        static Material BuildMaterial(string name, bool glass)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[VoxelPlanetEngine] URP/Lit shader not found; is the URP package active?");
                return null;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = material == null;
            if (isNew)
            {
                material = new Material(shader) { name = name };
            }
            material.shader = shader;

            Texture albedo = AssetDatabase.LoadAssetAtPath<Texture>($"{TextureFolder}/M_Sky_Protectiv_suit_AlbedoTransparency.tga");
            Texture normal = AssetDatabase.LoadAssetAtPath<Texture>($"{TextureFolder}/M_Sky_Protectiv_suit_Normal.tga");
            Texture metallic = AssetDatabase.LoadAssetAtPath<Texture>($"{TextureFolder}/M_Sky_Protectiv_suit_MetallicSmoothness.tga");
            Texture emission = AssetDatabase.LoadAssetAtPath<Texture>($"{TextureFolder}/M_Sky_Protectiv_suit_Emission.tga");

            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", Color.white);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }
            if (metallic != null)
            {
                material.SetTexture("_MetallicGlossMap", metallic);
                material.EnableKeyword("_METALLICGLOSSMAP");
                material.SetFloat("_Metallic", 1f);
            }
            if (emission != null)
            {
                material.SetTexture("_EmissionMap", emission);
                material.SetColor("_EmissionColor", Color.white * 0.4f);
                material.EnableKeyword("_EMISSION");
            }
            material.SetFloat("_Smoothness", 0.45f);

            if (glass)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Smoothness", 0.95f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_ZWrite", 1f);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }

            if (isNew)
            {
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        static Bounds WorldBounds(GameObject go)
        {
            bool started = false;
            Bounds bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || renderer is LineRenderer || renderer is TrailRenderer)
                {
                    continue;
                }
                if (!started)
                {
                    bounds = renderer.bounds;
                    started = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return bounds;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
