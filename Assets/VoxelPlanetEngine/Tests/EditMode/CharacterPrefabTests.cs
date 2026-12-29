using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VoxelPlanetEngine.Characters;

namespace VoxelPlanetEngine.Tests.EditMode
{
    /// <summary>
    /// Structural check of the generated first-person character prefab: the rig is present, the
    /// gameplay components are attached, the materials are URP (the downloaded model ships with
    /// built-in Standard shaders, which render magenta in URP) and the body is human height.
    /// </summary>
    public sealed class CharacterPrefabTests
    {
        const string PrefabPath = "Assets/VoxelPlanetEngine/Prefabs/PlanetFPSCharacter.prefab";

        [Test]
        public void PrefabHasTheFpsStackAndUrpMaterials()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, $"Character prefab missing at {PrefabPath}");

            Assert.IsNotNull(prefab.GetComponent<CharacterController>(), "CharacterController missing.");
            Assert.IsNotNull(prefab.GetComponent<PlanetCharacterMotor>(), "Motor missing.");
            Assert.IsNotNull(prefab.GetComponent<PlanetFirstPersonCamera>(), "FPS camera script missing.");
            Assert.IsNotNull(prefab.GetComponent<HumanoidWalk>(), "Procedural walk missing.");
            Assert.IsNotNull(prefab.GetComponentInChildren<Camera>(true), "Eye camera missing.");

            // The demo scene has no camera of its own any more, so this one must be Camera.main:
            // the mesh visualiser and the floating origin both resolve the player through it.
            Camera eye = prefab.GetComponentInChildren<Camera>(true);
            Assert.AreEqual("MainCamera", eye.gameObject.tag, "The eye camera must be tagged MainCamera.");

            SkinnedMeshRenderer[] renderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.Greater(renderers.Length, 0, "The suit mesh must be inside the prefab.");
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    Assert.IsNotNull(material, "A material slot is empty.");
                    Assert.IsTrue(material.shader != null &&
                                  material.shader.name.StartsWith("Universal"),
                        $"Material {material.name} still uses {material.shader?.name}; URP needs Universal/Lit.");
                }
            }

            // The walk rig resolves bones by these names at runtime.
            string[] requiredBones =
            {
                "pelvis", "spine_02", "thigh_l", "calf_l", "foot_l",
                "thigh_r", "calf_r", "foot_r", "upperarm_l", "lowerarm_l", "upperarm_r", "lowerarm_r", "head"
            };
            Transform[] all = prefab.GetComponentsInChildren<Transform>(true);
            foreach (string bone in requiredBones)
            {
                bool found = false;
                for (int i = 0; i < all.Length && !found; i++)
                {
                    found = all[i].name == bone;
                }
                Assert.IsTrue(found, $"Rig bone '{bone}' not found - the walk animation would not bind.");
            }
        }

        [Test]
        public void CameraPitchIsLimitedToEightyDegrees()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab);

            GameObject instance = Object.Instantiate(prefab);
            try
            {
                var look = instance.GetComponent<PlanetFirstPersonCamera>();
                Assert.IsNotNull(look);

                look.SetPitch(-89f);
                Assert.AreEqual(-80f, look.Pitch, 1e-3f, "Looking down must stop at -80 degrees.");
                look.SetPitch(120f);
                Assert.AreEqual(80f, look.Pitch, 1e-3f, "Looking up must stop at +80 degrees.");
                look.SetPitch(35f);
                Assert.AreEqual(35f, look.Pitch, 1e-3f, "Pitch inside the limits must pass through.");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void PrefabIsAboutHumanHeightAndStandsOnItsFeet()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab);

            GameObject instance = Object.Instantiate(prefab);
            try
            {
                Bounds bounds = new Bounds(instance.transform.position, Vector3.zero);
                bool started = false;
                foreach (SkinnedMeshRenderer renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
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

                Assert.IsTrue(started, "No skinned renderer to measure.");
                Assert.AreEqual(1.8f, bounds.size.y, 0.15f, "The suit must be scaled to human height.");
                Assert.AreEqual(0f, bounds.min.y, 0.15f, "The feet must sit on the pivot plane (y = 0).");

                var controller = instance.GetComponent<CharacterController>();
                Assert.AreEqual(1.8f, controller.height, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
