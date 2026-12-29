using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace VoxelTerrainDelivery.Tests
{
    /// <summary>
    /// PlayMode demonstration capture. Loads the saved prototype scene, lets the GPU build
    /// and indirect draw run, writes PNG screenshots, and performs targeted mesh checks.
    /// Readback here is diagnostic only; production topology is never built on the CPU.
    /// </summary>
    public sealed class TerrainDeliveryCaptureTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/TerrainDeliveryDemo.unity";
        const int Width = 1280;
        const int Height = 720;

        [UnityTest]
        public IEnumerator CapturesTerrainDelivery()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            var terrain = UnityEngine.Object.FindAnyObjectByType<VoxelTerrainDeliveryRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(terrain, "VoxelTerrainDeliveryRenderer missing from scene.");
            Assert.IsNotNull(cam, "Main camera missing from scene.");
            for (int i = 0; i < 600 && (!terrain.IsBuilt); i++) yield return null;
            Assert.IsTrue(terrain.IsBuilt, "GPU terrain build did not run.");
            yield return null;
            yield return null;

            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery"));
            Directory.CreateDirectory(outDir);

            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainDeliveryCapture",
                antiAliasing = 4
            };
            target.Create();
            cam.targetTexture = target;

            // 1) Wide view: curved sphere patch, LOD split at x=0, cave mouth in the middle.
            PlaceCamera(cam, new Vector3(6.0f, 30.7f, -15.5f), new Vector3(0.0f, 24.65f, -0.6f), 48f);
            yield return WaitFrames(12);
            yield return Save(target, outDir, "terrain_delivery_wide.png");

            // 2) Close view of the front cave mouth and its overhanging roof.
            PlaceCamera(cam, new Vector3(1.8f, 24.9f, -11.8f), new Vector3(0.45f, 24.35f, -4.8f), 50f);
            yield return WaitFrames(12);
            yield return Save(target, outDir, "terrain_delivery_cave_overhang.png");

            // 3) LOD boundary view across x=0 on the surface. Diagnostic tint
            // marks fine (cool, x<0) and coarse (warm, x>=0) sampling regions.
            terrain.lodTint = 1f;
            PlaceCamera(cam, new Vector3(-6.8f, 31.0f, -10.5f), new Vector3(0.0f, 24.8f, -1.2f), 46f);
            yield return WaitFrames(12);
            yield return Save(target, outDir, "terrain_delivery_lod_boundary.png");
            terrain.lodTint = 0f;

            // 4) Inside the enclosed passage looking toward the roofed mouth.
            PlaceCamera(cam, new Vector3(0.63f, 22.44f, 0.0f), new Vector3(0.63f, 24.15f, -4.8f), 68f);
            yield return WaitFrames(12);
            yield return Save(target, outDir, "terrain_delivery_inside_cave.png");

            // 5) Side view showing the spherical silhouette and cave opening.
            PlaceCamera(cam, new Vector3(-11.5f, 28.5f, -12.0f), new Vector3(0.0f, 24.7f, -1.0f), 48f);
            yield return WaitFrames(12);
            yield return Save(target, outDir, "terrain_delivery_sphere.png");

            yield return RunDiagnostics(terrain, outDir);
            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            Debug.Log("[VoxelTerrainDelivery] Capture complete: " + outDir);
#else
            Assert.Ignore("Terrain delivery capture runs in the editor PlayMode.");
            yield break;
#endif
        }

        static void PlaceCamera(Camera camera, Vector3 position, Vector3 lookAt, float fov)
        {
            camera.transform.position = position;
            camera.transform.LookAt(lookAt, Vector3.up);
            camera.fieldOfView = fov;
        }

        static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        static IEnumerator Save(RenderTexture source, string directory, string fileName)
        {
            yield return null;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            string path = Path.Combine(directory, fileName);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log("[VoxelTerrainDelivery] wrote " + path);
        }

        static IEnumerator RunDiagnostics(VoxelTerrainDeliveryRenderer terrain, string outDir)
        {
            uint[] counters = new uint[2];
            terrain.CounterBuffer.GetData(counters);
            uint overflow = counters[1];
            int indexCount = (int)Math.Min(counters[0], (uint)VoxelTerrainDeliveryRenderer.IndexCapacity);
            uint[] indices = new uint[indexCount];
            terrain.IndexBuffer.GetData(indices, 0, 0, indexCount);
            var positions = new Vector4[VoxelTerrainDeliveryRenderer.TotalCellSlots];
            terrain.PositionBuffer.GetData(positions);

            int invalidIndices = 0;
            int degenerateIndex = 0;
            int degenerateArea = 0;
            int duplicateTriangles = 0;
            int nonManifoldEdges = 0;
            int inconsistentWindingEdges = 0;
            int boundaryEdgesTotal = 0;
            int boundaryEdgesOnDomainBox = 0;
            int internalBoundaryEdges = 0;
            var nonManifoldSamples = new List<string>();
            var edgeCounts = new Dictionary<long, int>();
            var directedCounts = new Dictionary<long, int>();
            var triKeys = new HashSet<(uint, uint, uint)>();
            var sortedTriHash = new List<(uint, uint, uint)>();
            int triCount = indexCount / 3;

            for (int t = 0; t < triCount; t++)
            {
                uint i0 = indices[t * 3];
                uint i1 = indices[t * 3 + 1];
                uint i2 = indices[t * 3 + 2];
                if (i0 >= positions.Length || i1 >= positions.Length || i2 >= positions.Length)
                {
                    invalidIndices++;
                    continue;
                }
                if (i0 == i1 || i1 == i2 || i0 == i2)
                {
                    degenerateIndex++;
                    continue;
                }
                Vector3 p0 = positions[i0];
                Vector3 p1 = positions[i1];
                Vector3 p2 = positions[i2];
                Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                if (n.sqrMagnitude <= 1e-12f) degenerateArea++;

                var key = OrderTriangle(i0, i1, i2);
                if (!triKeys.Add(key)) duplicateTriangles++;
                sortedTriHash.Add(key);

                AddEdge(edgeCounts, i0, i1);
                AddEdge(edgeCounts, i1, i2);
                AddEdge(edgeCounts, i2, i0);
                AddDirected(directedCounts, i0, i1);
                AddDirected(directedCounts, i1, i2);
                AddDirected(directedCounts, i2, i0);
            }

            float pMinX = -8f, pMaxX = 8f, pMinY = 19f, pMaxY = 31f, pMinZ = -8f, pMaxZ = 8f;
            foreach (var kv in edgeCounts)
            {
                int a = (int)(kv.Key / 10000000L);
                int b = (int)(kv.Key % 10000000L);
                Vector3 va = positions[a];
                Vector3 vb = positions[b];
                Vector3 mid = (va + vb) * 0.5f;
                bool onBox = mid.x < pMinX + 0.9f || mid.x > pMaxX - 0.9f ||
                             mid.y < pMinY + 0.9f || mid.y > pMaxY - 0.9f ||
                             mid.z < pMinZ + 0.9f || mid.z > pMaxZ - 0.9f;
                if (kv.Value == 1)
                {
                    boundaryEdgesTotal++;
                    if (onBox) boundaryEdgesOnDomainBox++;
                    else internalBoundaryEdges++;
                }
                else if (kv.Value != 2)
                {
                    nonManifoldEdges++;
                    if (nonManifoldSamples.Count < 12)
                        nonManifoldSamples.Add($"{nonManifoldEdges}:{mid.x:F3},{mid.y:F3},{mid.z:F3}:count={kv.Value}");
                }
                else
                {
                    directedCounts.TryGetValue((long)a * 10000000L + b, out int forward);
                    directedCounts.TryGetValue((long)b * 10000000L + a, out int backward);
                    if (forward != 1 || backward != 1) inconsistentWindingEdges++;
                }
            }

            // Diagnostic determinism check: re-run GPU build and compare readbacks.
            bool deterministicVertices = false;
            bool deterministicTriangleSet = false;
            bool deterministicIndexSequence = false;
            terrain.Rebuild();
            yield return null;
            yield return null;
            uint[] counters2 = new uint[2];
            terrain.CounterBuffer.GetData(counters2);
            int indexCount2 = (int)Math.Min(counters2[0], (uint)VoxelTerrainDeliveryRenderer.IndexCapacity);
            uint[] indices2 = new uint[indexCount2];
            terrain.IndexBuffer.GetData(indices2, 0, 0, indexCount2);
            var positions2 = new Vector4[VoxelTerrainDeliveryRenderer.TotalCellSlots];
            terrain.PositionBuffer.GetData(positions2);
            deterministicVertices = true;
            for (int i = 0; i < positions.Length; i++)
            {
                if (positions[i] != positions2[i]) { deterministicVertices = false; break; }
            }
            deterministicIndexSequence = indexCount == indexCount2;
            if (deterministicIndexSequence)
            {
                for (int i = 0; i < indexCount; i++) if (indices[i] != indices2[i]) { deterministicIndexSequence = false; break; }
            }
            sortedTriHash.Sort();
            if (indexCount2 == indexCount)
            {
                var tri2 = new List<(uint, uint, uint)>();
                for (int t = 0; t < indexCount2 / 3; t++)
                    tri2.Add(OrderTriangle(indices2[t * 3], indices2[t * 3 + 1], indices2[t * 3 + 2]));
                tri2.Sort();
                deterministicTriangleSet = sortedTriHash.Count == tri2.Count;
                if (deterministicTriangleSet)
                {
                    for (int i = 0; i < sortedTriHash.Count; i++)
                        if (sortedTriHash[i] != tri2[i]) { deterministicTriangleSet = false; break; }
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("scene=" + ScenePath);
            sb.AppendLine("vertex_slots=" + positions.Length);
            sb.AppendLine("index_count=" + indexCount);
            sb.AppendLine("triangle_count=" + triCount);
            sb.AppendLine("overflow=" + overflow);
            sb.AppendLine("invalid_indices=" + invalidIndices);
            sb.AppendLine("degenerate_index_triangles=" + degenerateIndex);
            sb.AppendLine("degenerate_area_triangles=" + degenerateArea);
            sb.AppendLine("duplicate_triangles=" + duplicateTriangles);
            sb.AppendLine("non_manifold_edges=" + nonManifoldEdges);
            sb.AppendLine("non_manifold_samples=" + string.Join(";", nonManifoldSamples));
            sb.AppendLine("inconsistent_winding_edges=" + inconsistentWindingEdges);
            sb.AppendLine("boundary_edges_total=" + boundaryEdgesTotal);
            sb.AppendLine("boundary_edges_on_domain_box=" + boundaryEdgesOnDomainBox);
            sb.AppendLine("internal_boundary_edges=" + internalBoundaryEdges);
            sb.AppendLine("deterministic_vertices=" + deterministicVertices);
            sb.AppendLine("deterministic_triangle_set=" + deterministicTriangleSet);
            sb.AppendLine("deterministic_index_sequence=" + deterministicIndexSequence);
            sb.AppendLine("field=sphere_r25_plus_fbm_plus_z_tunnel_with_front_mouth_and_side_pocket");
            sb.AppendLine("lod=fine_h0.25_on_x_lt_0_coarse_h0.5_on_x_ge_0_shared_plane_x_eq_0");
            string text = sb.ToString();
            File.WriteAllText(Path.Combine(outDir, "mesh_diagnostics.txt"), text);
            Debug.Log("[VoxelTerrainDelivery] Mesh diagnostics:\n" + text);

            Assert.AreEqual(0, overflow, "Index buffer overflow.");
            Assert.AreEqual(0, invalidIndices, "Invalid indices.");
            Assert.AreEqual(0, degenerateIndex, "Degenerate index triangles.");
            Assert.AreEqual(0, duplicateTriangles, "Duplicate triangles.");
            Assert.AreEqual(0, nonManifoldEdges, "Non-manifold edges.");
            Assert.AreEqual(0, inconsistentWindingEdges, "Inconsistent winding edges.");
            Assert.AreEqual(0, internalBoundaryEdges, "Internal boundary/crack edges.");
            Assert.IsTrue(deterministicVertices, "Vertex output changed on rebuild.");
            Assert.IsTrue(deterministicTriangleSet, "Triangle set changed on rebuild.");
        }

        static (uint, uint, uint) OrderTriangle(uint a, uint b, uint c)
        {
            if (a > b) { uint t = a; a = b; b = t; }
            if (b > c) { uint t = b; b = c; c = t; }
            if (a > b) { uint t = a; a = b; b = t; }
            return (a, b, c);
        }

        static void AddEdge(Dictionary<long, int> d, uint a, uint b)
        {
            if (a > b) { uint t = a; a = b; b = t; }
            long key = (long)a * 10000000L + b;
            d.TryGetValue(key, out int c);
            d[key] = c + 1;
        }

        static void AddDirected(Dictionary<long, int> d, uint a, uint b)
        {
            long key = (long)a * 10000000L + b;
            d.TryGetValue(key, out int c);
            d[key] = c + 1;
        }
    }
}
