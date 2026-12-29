using System;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Debugging
{
    /// <summary>
    /// Stage 2 debug view: draws the visible octree leaves as one indirect draw, coloured
    /// by LOD level (deep/refined = blue, coarse = orange). This is the octree structure,
    /// not the planet surface - the Dual Contouring mesh arrives in Stage 3.
    /// </summary>
    [RequireComponent(typeof(OctreeManager))]
    [AddComponentMenu("Voxel Planet/Octree Visualizer")]
    public sealed class PlanetOctreeVisualizer : MonoBehaviour
    {
        [Header("Rendering")]
        [SerializeField]
        Shader _shaderOverride;

        [SerializeField]
        Camera _camera;

        [SerializeField]
        bool _draw = true;

        [SerializeField]
        Vector3 _sunDirection = new Vector3(-0.35f, 0.72f, 0.6f);

        [SerializeField]
        Color _sunColor = new Color(1.05f, 1f, 0.92f);

        [SerializeField]
        Color _ambientTop = new Color(0.30f, 0.38f, 0.50f);

        [SerializeField]
        Color _ambientBottom = new Color(0.09f, 0.10f, 0.12f);

        [Header("Diagnostics")]
        [SerializeField]
        bool _showStats = true;

        [SerializeField]
        int _statsReadbackInterval = 30;

        OctreeManager _octree;
        Material _material;
        string _failure;
        int _framesSinceStats;
        OctreeCounters? _counters;

        public bool IsReady => _failure == null && _material != null && _octree != null && _octree.UpdateCount > 0;
        public string Failure => _failure;
        public int DrawCalls => _draw && IsReady ? 1 : 0;
        public OctreeCounters? Counters => _counters;

        void Awake()
        {
            _octree = GetComponent<OctreeManager>();
        }

        void LateUpdate()
        {
            if (_failure != null || _octree == null)
            {
                return;
            }

            Camera camera = _camera != null ? _camera : Camera.main;
            if (camera == null)
            {
                _failure = "No camera available for the octree visualiser.";
                return;
            }

            if (!_octree.EnsureInitialized())
            {
                _failure = _octree.Failure ?? "Octree initialisation failed.";
                return;
            }

            if (_material == null && !LoadMaterial())
            {
                return;
            }

            _octree.UpdateOctreeIfNeeded(camera);

            if (IsReady)
            {
                IssueDraw();
            }

            UpdateStats();
        }

        bool LoadMaterial()
        {
            Shader shader = _shaderOverride != null ? _shaderOverride : Resources.Load<Shader>("Shaders/Surface");
            if (shader == null)
            {
                shader = Shader.Find("VoxelPlanet/Surface");
            }
            if (shader == null)
            {
                _failure = "Surface shader 'VoxelPlanet/Surface' could not be loaded.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return false;
            }

            _material = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
                name = "VoxelPlanet.OctreeLeaves (runtime)"
            };
            return true;
        }

        void IssueDraw()
        {
            if (!_draw || _octree.LeafInstanceBuffer == null || _octree.LeafDrawArgs == null)
            {
                return;
            }

            _material.SetBuffer("_VoxelInstances", _octree.LeafInstanceBuffer);
            _material.SetVector("_SunDirection", _sunDirection.normalized);
            _material.SetVector("_SunColor", _sunColor);
            _material.SetVector("_AmbientTop", _ambientTop);
            _material.SetVector("_AmbientBottom", _ambientBottom);

            var renderParams = new RenderParams(_material)
            {
                worldBounds = _octree.RootBounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer
            };

            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, _octree.LeafDrawArgs, 1, 0);
        }

        void UpdateStats()
        {
            if (!_showStats || !_draw)
            {
                return;
            }
            _framesSinceStats++;
            if (_framesSinceStats < Mathf.Max(_statsReadbackInterval, 1))
            {
                return;
            }
            _framesSinceStats = 0;
            _octree.RequestCountersReadback(counters => _counters = counters);
        }

        void OnGUI()
        {
            if (!_showStats || _counters == null)
            {
                return;
            }

            OctreeCounters c = _counters.Value;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperRight };
            GUI.Label(new Rect(Screen.width - 340f, 88f, 332f, 46f),
                $"Octree: {c.AllocatedNodes} / {c.Capacity} nodes, {c.VisibleLeaves} visible leaves\n" +
                $"Max depth {_octree.MaxDepth}, leaf {_octree.LeafSize:0.#} m, updates {_octree.UpdateCount}" +
                (c.AllocationFailures > 0 ? $", ALLOC FAILURES {c.AllocationFailures}" : string.Empty),
                style);
        }

        void OnDestroy()
        {
            if (_material != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_material);
                }
                else
                {
                    DestroyImmediate(_material);
                }
                _material = null;
            }
        }
    }
}
