using UnityEngine;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Debugging;
using VoxelPlanetEngine.Mesh;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Examples
{
    /// <summary>
    /// One-component demo bootstrap for the Stage 1 density probe. Drop it on an empty
    /// GameObject (or use Tools > Voxel Planet > Create Density Demo Scene); it creates
    /// the manager, the GPU visualiser and the profiler overlay and frames the probe grid.
    /// </summary>
    [AddComponentMenu("Voxel Planet/Density Demo")]
    public sealed class PlanetDensityDemo : MonoBehaviour
    {
        [SerializeField]
        bool _createCameraIfMissing = true;

        [SerializeField, Range(0.4f, 4f)]
        float _cameraDistanceFactor = 1.15f;

        void Start()
        {
            VoxelPlanetManager manager = GetComponent<VoxelPlanetManager>();
            if (manager == null)
            {
                manager = FindAnyObjectByType<VoxelPlanetManager>();
            }
            if (manager == null)
            {
                manager = gameObject.AddComponent<VoxelPlanetManager>();
            }

            if (manager.GetComponent<OctreeManager>() == null)
            {
                manager.gameObject.AddComponent<OctreeManager>();
            }
            if (manager.GetComponent<OctreeMeshBuilder>() == null)
            {
                manager.gameObject.AddComponent<OctreeMeshBuilder>();
            }
            if (manager.GetComponent<PlanetMeshVisualizer>() == null)
            {
                manager.gameObject.AddComponent<PlanetMeshVisualizer>();
            }
            if (FindAnyObjectByType<PlanetProfiler>() == null)
            {
                manager.gameObject.AddComponent<PlanetProfiler>();
            }

            manager.EnsureInitialized();
            if (!manager.Planet.IsValid)
            {
                Debug.LogError("[VoxelPlanetEngine] Demo could not generate the planet; see the log above.");
                return;
            }

            if (_createCameraIfMissing)
            {
                FrameCamera(manager);
            }
        }

        void FrameCamera(VoxelPlanetManager manager)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Demo Camera") { tag = "MainCamera" };
                camera = cameraObject.AddComponent<Camera>();
            }

            // Free-fly inspection so the generated surface can be flown around with WASD.
            if (camera.GetComponent<PlanetFlyCamera>() == null)
            {
                camera.gameObject.AddComponent<PlanetFlyCamera>();
            }

            PlanetData planet = manager.Planet;
            Vector3 up = (planet.Anchor - PlanetCoordinates.ToVector3(planet.Center)).normalized;
            PlanetCoordinates.SurfaceBasis(up, out Vector3 east, out Vector3 north);

            Vector3 center = PlanetCoordinates.ToVector3(planet.Center);
            Vector3 position = center
                               + up * planet.Parameters.Radius * 2.4f * _cameraDistanceFactor
                               + north * planet.Parameters.Radius * 0.5f * _cameraDistanceFactor;

            camera.transform.position = position;
            camera.transform.LookAt(center);
            camera.nearClipPlane = 1f;
            camera.farClipPlane = Mathf.Max(1000f, planet.Parameters.Radius * 12f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
        }
    }
}
