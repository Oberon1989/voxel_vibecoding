using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Generation;
using VoxelPlanetEngine.Mesh;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Debugging
{
    /// <summary>
    /// Stage 3 view: draws the Dual Contouring mesh produced by <see cref="OctreeMeshBuilder"/>
    /// with a single indirect draw. Positions, normals and indices all live in GPU buffers; the
    /// mesh shader fetches its own index through SV_VertexID.
    /// </summary>
    [RequireComponent(typeof(OctreeMeshBuilder))]
    [AddComponentMenu("Voxel Planet/Mesh Visualizer")]
    public sealed class PlanetMeshVisualizer : MonoBehaviour
    {
        [SerializeField]
        Shader _shaderOverride;

        [SerializeField]
        Camera _camera;

        [SerializeField]
        bool _draw = true;

        [SerializeField]
        bool _showStats = true;

        [SerializeField]
        int _statsReadbackInterval = 60;

        OctreeMeshBuilder _builder;
        OctreeManager _octree;
        VoxelPlanetManager _planet;
        Material _material;
        string _failure;
        int _framesSinceStats;
        MeshCounters? _counters;

        public bool IsReady => _failure == null && _material != null && _builder != null && _builder.IsReady;
        public string Failure => _failure;
        public int DrawCalls => _draw && IsReady ? 1 : 0;
        public MeshCounters? Counters => _counters;

        void Awake()
        {
            _builder = GetComponent<OctreeMeshBuilder>();
            _octree = GetComponent<OctreeManager>();
            _planet = GetComponent<VoxelPlanetManager>();
        }

        void LateUpdate()
        {
            if (_failure != null || _builder == null)
            {
                return;
            }

            Camera camera = _camera != null ? _camera : Camera.main;
            if (camera == null)
            {
                _failure = "No camera available for the mesh visualiser.";
                return;
            }

            if (!_builder.EnsureInitialized())
            {
                _failure = _builder.Failure ?? "Mesh builder initialisation failed.";
                return;
            }

            if (_material == null && !LoadMaterial())
            {
                return;
            }

            _builder.RebuildMesh(camera);

            if (IsReady && _draw)
            {
                IssueDraw();
            }

            UpdateStats();
        }

        bool LoadMaterial()
        {
            Shader shader = _shaderOverride != null ? _shaderOverride : Resources.Load<Shader>("Shaders/Mesh");
            if (shader == null)
            {
                shader = Shader.Find("VoxelPlanet/Mesh");
            }
            if (shader == null)
            {
                _failure = "Mesh shader 'VoxelPlanet/Mesh' could not be loaded.";
                Debug.LogError($"[VoxelPlanetEngine] {_failure}");
                return false;
            }

            _material = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave,
                name = "VoxelPlanet.Mesh (runtime)"
            };
            return true;
        }

        void IssueDraw()
        {
            OctreeMeshSettings settings = _builder.Settings;
            PlanetData planet = _planet != null ? _planet.Planet : null;
            PlanetParameters parameters = planet != null ? planet.Parameters : default;

            // Stage 5: the mesh lives in planet-local coordinates, but the floating origin moves
            // the planet root. The draw applies that offset so the surface stays under the player.
            Vector3 planetOffset = _planet != null ? _planet.transform.position : Vector3.zero;

            _material.SetBuffer("_VertexPositions", _builder.VertexBuffer);
            _material.SetBuffer("_VertexNormals", _builder.NormalBuffer);
            _material.SetBuffer("_MeshIndices", _builder.IndexBuffer);

            _material.SetVector("_SunDirection", settings.SunDirection.normalized);
            _material.SetVector("_SunColor", settings.SunColor);
            _material.SetVector("_AmbientTop", settings.AmbientTop);
            _material.SetVector("_AmbientBottom", settings.AmbientBottom);
            _material.SetVector("_GrassColor", settings.GrassColor);
            _material.SetVector("_RockColor", settings.RockColor);
            _material.SetVector("_SnowColor", settings.SnowColor);
            _material.SetFloat("_SnowLine", settings.SnowLine);
            _material.SetVector("_PlanetCenterRadius", new Vector4(
                (float)parameters.CenterX, (float)parameters.CenterY, (float)parameters.CenterZ,
                parameters.Radius));
            _material.SetVector("_PlanetOffset", planetOffset);

            Bounds bounds = _octree != null ? _octree.RootBounds : new Bounds(Vector3.zero, Vector3.one * 1e6f);
            bounds.center += planetOffset;
            var renderParams = new RenderParams(_material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer
            };

            Graphics.RenderPrimitivesIndirect(renderParams, MeshTopology.Triangles, _builder.DrawArgs, 1, 0);
        }

        void UpdateStats()
        {
            if (!_showStats || !_draw || !IsReady)
            {
                return;
            }
            _framesSinceStats++;
            if (_framesSinceStats < Mathf.Max(_statsReadbackInterval, 1))
            {
                return;
            }
            _framesSinceStats = 0;
            _builder.RequestCountersReadback(counters => _counters = counters);
        }

        void OnGUI()
        {
            if (!_showStats || _counters == null)
            {
                return;
            }

            MeshCounters c = _counters.Value;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.UpperRight };
            GUI.Label(new Rect(Screen.width - 340f, 96f, 332f, 46f),
                $"DC mesh: {c.Quads} quads / {c.Triangles} tris, {c.LeavesMeshed} leaves meshed\n" +
                $"Budget {_builder.MaxLeaves} leaves, {_builder.Settings.MaxQuadsPerLeaf} quads/leaf" +
                (c.IndexOverflows > 0 ? $", INDEX OVERFLOW {c.IndexOverflows}" : string.Empty),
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
