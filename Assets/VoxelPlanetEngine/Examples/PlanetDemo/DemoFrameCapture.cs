using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using VoxelPlanetEngine.Characters;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Debugging;
using VoxelPlanetEngine.Generation;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Mesh;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Examples
{
    /// <summary>
    /// Renders the demo scene into PNG frames so the image can be inspected without a human at the
    /// keyboard: cameras are redirected into a RenderTexture (no window or swapchain needed) and the
    /// frames are read back with ReadPixels.
    ///
    /// Used by the PlayMode capture test (start the editor with <c>-voxelcapture &lt;dir&gt;</c>).
    /// </summary>
    public static class DemoFrameCapture
    {
        public const int DefaultWidth = 1280;
        public const int DefaultHeight = 720;

        /// <summary>
        /// Waits for the pipeline, then captures: the spawn view, a close ground view, the LOD rings
        /// from 2 km up, the whole planet and a low orbit. Yields frames.
        /// </summary>
        public static IEnumerator Capture(string outputDirectory, int width, int height)
        {
            Directory.CreateDirectory(outputDirectory);

            Camera eye = null;
            PlanetMeshVisualizer visualizer = null;
            for (int i = 0; i < 900; i++)
            {
                eye = Camera.main;
                visualizer = Object.FindAnyObjectByType<PlanetMeshVisualizer>();
                if (eye != null && visualizer != null && visualizer.IsReady)
                {
                    break;
                }
                yield return null;
            }

            if (eye == null)
            {
                Debug.LogError("[Capture] No Camera.main in the loaded scene; nothing captured.");
                yield break;
            }

            string state = visualizer == null
                ? "no PlanetMeshVisualizer"
                : $"meshReady={visualizer.IsReady} failure={visualizer.Failure ?? "none"}";
            Debug.Log($"[Capture] camera '{eye.name}' at {eye.transform.position}, {state}");

            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "DemoCapture"
            };
            target.Create();
            eye.targetTexture = target;

            var motor = Object.FindAnyObjectByType<PlanetCharacterMotor>();
            var look = Object.FindAnyObjectByType<PlanetFirstPersonCamera>();
            var origin = Object.FindAnyObjectByType<FloatingOrigin>();
            var planet = Object.FindAnyObjectByType<VoxelPlanetManager>();
            OctreeMeshBuilder builder = Object.FindAnyObjectByType<OctreeMeshBuilder>();
            OctreeManager octree = Object.FindAnyObjectByType<OctreeManager>();

            if (origin != null)
            {
                Debug.Log($"[Capture] origin target={(origin.Target != null ? origin.Target.name : "null")}, " +
                          $"roots={(origin.Roots != null && origin.Roots.Length > 0 ? origin.Roots[0].name : "none")}");
            }

            yield return WaitFrames(90);

            // Frame cost of the steady state: octree updates and mesh rebuilds included.
            float started = Time.realtimeSinceStartup;
            int startUpdates = octree != null ? octree.UpdateCount : 0;
            yield return WaitFrames(60);
            float elapsed = Time.realtimeSinceStartup - started;
            int updates = octree != null ? octree.UpdateCount - startUpdates : 0;
            Debug.Log($"[Capture] frame cost: {elapsed / 60f * 1000f:F1} ms/frame over 60 frames " +
                      $"({60f / Mathf.Max(elapsed, 1e-4f):F1} fps), octree updates {updates}, " +
                      $"mesh builds {(builder != null ? builder.BuildCount : -1)}");

            Debug.Log($"[Capture] after warm-up: camera at {eye.transform.position}, " +
                      $"character {(motor != null ? motor.transform.position.ToString() : "none")}, " +
                      $"planet root {(planet != null ? planet.transform.position.ToString() : "none")}, " +
                      $"origin {(origin != null ? origin.Origin.ToString() : "none")}, " +
                      $"rebases {(origin != null ? origin.RebaseCount : -1)}");
            if (octree != null)
            {
                octree.RequestCountersReadback(counters => Debug.Log(
                    $"[Capture] octree: allocated {counters.AllocatedNodes}/{counters.Capacity}, " +
                    $"visible leaves {counters.VisibleLeaves}, allocation failures {counters.AllocationFailures}, " +
                    $"max depth {octree.MaxDepth}, leaf {octree.LeafSize:F3} m, root {octree.RootSize:F0} m"));
                LogDepthHistogram(octree);
            }

            yield return Save(target, outputDirectory, "01_spawn_horizon");
            yield return SaveStats(builder, "01_spawn_horizon");

            // Positive pitch looks down in PlanetFirstPersonCamera.
            if (look != null)
            {
                look.SetPitch(38f);
            }
            yield return WaitFrames(30); // mesher rebuild throttle is 10 frames
            yield return Save(target, outputDirectory, "02_ground_detail");
            yield return SaveStats(builder, "02_ground_detail");
            if (look != null)
            {
                look.SetPitch(0f);
            }

            if (planet != null && planet.Planet.IsValid)
            {
                PlanetParameters parameters = planet.Planet.Parameters;
                float radius = parameters.Radius;
                Vector3 center = planet.transform.position + new Vector3(
                    (float)parameters.CenterX, (float)parameters.CenterY, (float)parameters.CenterZ);
                Vector3 up = motor != null ? motor.Up : Vector3.up;
                PlanetCoordinates.SurfaceBasis(up, out Vector3 east, out Vector3 north);

                // 2 km above the surface, looking at the terrain ahead: the LOD rings and every
                // seam between two levels are in this frame.
                Camera free = BuildFreeCamera(
                    center + up * (radius + 2000f),
                    center + up * (radius + 10f) + north * 1800f,
                    radius * 6f);
                yield return CaptureFrom(free, target, outputDirectory, "03_lod_rings", eye, builder);

                // Low orbit: the near hemisphere plus the far shell.
                PlaceFreeCamera(free, center + up * (radius * 1.3f), center, up);
                free.farClipPlane = radius * 6f;
                yield return CaptureFrom(free, target, outputDirectory, "04_low_orbit", eye, builder);

                // Whole planet.
                PlaceFreeCamera(free, center + up * (radius * 3.2f), center, up);
                free.farClipPlane = radius * 10f;
                yield return CaptureFrom(free, target, outputDirectory, "05_planet_wide", eye, builder);

                free.targetTexture = null;
                Object.Destroy(free.gameObject);
                eye.enabled = true;
                eye.tag = "MainCamera";
            }

            eye.targetTexture = null;
            Object.Destroy(target);
            Debug.Log($"[Capture] done, frames written to {Path.GetFullPath(outputDirectory)}");
        }

        /// <summary>Makes <paramref name="camera"/> the render camera and saves one frame.</summary>
        static IEnumerator CaptureFrom(Camera camera, RenderTexture target, string directory, string fileName,
            Camera eye, OctreeMeshBuilder builder)
        {
            if (camera == null)
            {
                Debug.LogWarning($"[Capture] {fileName}: no free camera (planet not generated).");
                yield break;
            }

            eye.enabled = false;
            eye.tag = "Untagged";
            camera.tag = "MainCamera";
            camera.targetTexture = target;

            yield return WaitFrames(150);
            yield return Save(target, directory, fileName);
            yield return SaveStats(builder, fileName);
        }

        static Camera BuildFreeCamera(Vector3 position, Vector3 lookAt, float farClip)
        {
            var freeObject = new GameObject("Capture Free Camera");
            var camera = freeObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
            camera.nearClipPlane = 1f;
            camera.farClipPlane = farClip;
            camera.fieldOfView = 60f;
            camera.tag = "Untagged";
            PlaceFreeCamera(camera, position, lookAt, Vector3.up);
            return camera;
        }

        static void PlaceFreeCamera(Camera camera, Vector3 position, Vector3 lookAt, Vector3 radialUp)
        {
            camera.transform.position = position;
            Vector3 forward = lookAt - position;
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = -radialUp;
            }
            forward.Normalize();

            // Looking straight down the radius is the common case here, so the up hint must not be
            // parallel to the view direction (LookRotation would be undefined).
            Vector3 hint = Mathf.Abs(Vector3.Dot(forward, radialUp)) > 0.95f
                ? (Mathf.Abs(Vector3.Dot(forward, Vector3.forward)) > 0.95f ? Vector3.right : Vector3.forward)
                : radialUp;
            camera.transform.rotation = Quaternion.LookRotation(forward, hint);
        }

        /// <summary>Diagnostics: where the node pool actually goes, level by level.</summary>
        static void LogDepthHistogram(OctreeManager octree)
        {
            octree.RequestNodesReadback(nodes =>
            {
                const int levels = 24;
                var allocated = new int[levels];
                var leaves = new int[levels];
                var visible = new int[levels];
                int totalLeaves = 0;
                for (int i = 0; i < nodes.Length; i++)
                {
                    OctreeNodeGPU node = nodes[i];
                    if (i != 0 && node.Meta.X < 0)
                    {
                        continue; // free slot
                    }
                    int depth = Mathf.Clamp(node.Depth, 0, levels - 1);
                    allocated[depth]++;
                    if (node.IsLeaf)
                    {
                        leaves[depth]++;
                        totalLeaves++;
                    }
                    if (node.Visible)
                    {
                        visible[depth]++;
                    }
                }

                var text = new StringBuilder();
                for (int depth = 0; depth < levels; depth++)
                {
                    if (allocated[depth] == 0 && leaves[depth] == 0)
                    {
                        continue;
                    }
                    text.Append($"d{depth}:{allocated[depth]}/{leaves[depth]}/{visible[depth]} ");
                }
                Debug.Log($"[Capture] octree depth histogram (nodes/leaves/visible, {totalLeaves} leaves): {text}");
            });
        }

        static IEnumerator SaveStats(OctreeMeshBuilder builder, string label)
        {
            if (builder == null)
            {
                yield break;
            }
            int vertexCapacity = builder.VertexCapacity;
            builder.RequestCountersReadback(counters =>
                Debug.Log($"[Capture] {label}: {Describe(counters)}, vertex buffer {vertexCapacity}"));
            yield return null;
        }

        static string Describe(object counters)
        {
            if (counters is MeshCounters mesh)
            {
                return $"{mesh.Quads} quads, {mesh.Triangles} tris, {mesh.LeavesMeshed} leaves, " +
                       $"overflows {mesh.IndexOverflows}";
            }
            return counters == null ? "none" : counters.ToString();
        }

        static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }
        }

        /// <summary>Copies the last completed frame out of the RenderTexture into a PNG.</summary>
        static IEnumerator Save(RenderTexture source, string directory, string fileName)
        {
            // One more frame so the render into 'source' is complete before the readback.
            yield return null;

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            string path = Path.Combine(directory, fileName + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.Destroy(texture);
            Debug.Log($"[Capture] wrote {Path.GetFullPath(path)}");
        }
    }
}
