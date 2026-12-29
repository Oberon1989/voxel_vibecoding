using System;
using System.IO;
using UnityEngine;

namespace VoxelV2
{
    public static class V2FrameCapture
    {
        public const int DefaultWidth = 1280;
        public const int DefaultHeight = 720;

        // Matches BASE_LATTICE_SIZE in VoxelDensityMath.hlsl.
        const float BaseLatticeSize = 0.5f;

        public static System.Collections.IEnumerator Capture(string outputDirectory, int width, int height)
        {
            Directory.CreateDirectory(outputDirectory);

            Camera eye = null;
            VoxelGpuHierarchy hierarchy = null;
            VoxelPlanet planet = null;
            for (int i = 0; i < 1800; i++)
            {
                eye = Camera.main;
                hierarchy = UnityEngine.Object.FindAnyObjectByType<VoxelGpuHierarchy>();
                planet = UnityEngine.Object.FindAnyObjectByType<VoxelPlanet>();
                if (eye != null && hierarchy != null && hierarchy.IsInitialized)
                    break;
                yield return null;
            }

            if (eye == null)
            {
                Debug.LogError("[V2Capture] No Camera.main; nothing captured.");
                yield return null;
                yield break;
            }
            if (hierarchy == null || !hierarchy.IsInitialized)
            {
                Debug.LogError("[V2Capture] VoxelGpuHierarchy not initialized; nothing captured.");
                yield return null;
                yield break;
            }

            Debug.Log($"[V2Capture] camera '{eye.name}' at {eye.transform.position}, hierarchy initialized, " +
                      $"radius={hierarchy.PlanetRadius}");

            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "V2Capture" };
            target.Create();
            eye.targetTexture = target;

            float started = Time.realtimeSinceStartup;
            yield return WaitFrames(60);
            float elapsed = Time.realtimeSinceStartup - started;
            Debug.Log($"[V2Capture] frame cost: {elapsed / 60f * 1000f:F1} ms/frame over 60 frames " +
                      $"({60f / Mathf.Max(elapsed, 1e-4f):F1} fps)");

            AnalyzeMesh(hierarchy);

            Vector3 center = hierarchy.PlanetCenter;
            float radius = Mathf.Max(1f, hierarchy.PlanetRadius);
            Vector3 up = (eye.transform.position - center).normalized;
            if (up.sqrMagnitude < 1e-6f) up = Vector3.up;

            yield return Save(target, outputDirectory, "01_spawn_horizon");

            // ground detail: nudge closer to surface
            Vector3 groundPos = center + up * (radius + 30f);
            eye.transform.position = groundPos;
            eye.transform.LookAt(center + up * radius * 0.99f);
            yield return WaitFrames(30);
            yield return Save(target, outputDirectory, "02_ground_detail");

            // LOD rings: stay inside the octree root (half-extent ~root/2), so camera just above surface.
            Vector3 north = Vector3.Cross(up, Vector3.right);
            if (north.sqrMagnitude < 1e-6f) north = Vector3.forward;
            north.Normalize();
            float maxCam = radius + 50f;
            Camera free = BuildFreeCamera(center + up * (radius + 50f),
                center + up * radius * 0.98f + north * (radius * 0.15f), radius * 2f);
            yield return CaptureFrom(free, target, outputDirectory, "03_lod_rings", eye);

            PlaceFreeCamera(free, center + up * maxCam, center, up);
            free.farClipPlane = radius * 2f;
            yield return CaptureFrom(free, target, outputDirectory, "04_low_orbit", eye);

            PlaceFreeCamera(free, center + up * maxCam, center, up);
            free.farClipPlane = radius * 2f;
            yield return CaptureFrom(free, target, outputDirectory, "05_planet_wide", eye);

            free.targetTexture = null;
            UnityEngine.Object.Destroy(free.gameObject);
            eye.enabled = true;
            eye.tag = "MainCamera";

            eye.targetTexture = null;
            UnityEngine.Object.Destroy(target);
            Debug.Log($"[V2Capture] done, frames written to {Path.GetFullPath(outputDirectory)}");
        }

        static System.Collections.IEnumerator CaptureFrom(Camera camera, RenderTexture target, string directory, string fileName, Camera eye)
        {
            if (camera == null) { Debug.LogWarning($"[V2Capture] {fileName}: no free camera."); yield break; }
            eye.enabled = false;
            eye.tag = "Untagged";
            camera.tag = "MainCamera";
            camera.targetTexture = target;
            yield return WaitFrames(60);
            yield return Save(target, directory, fileName);
        }

        static Camera BuildFreeCamera(Vector3 position, Vector3 lookAt, float farClip)
        {
            var go = new GameObject("V2 Capture Free Camera");
            var c = go.AddComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
            c.nearClipPlane = 0.1f;
            c.farClipPlane = farClip;
            c.fieldOfView = 60f;
            c.tag = "Untagged";
            PlaceFreeCamera(c, position, lookAt, Vector3.up);
            return c;
        }

        static void PlaceFreeCamera(Camera camera, Vector3 position, Vector3 lookAt, Vector3 radialUp)
        {
            camera.transform.position = position;
            Vector3 forward = lookAt - position;
            if (forward.sqrMagnitude < 1e-6f) forward = -radialUp;
            forward.Normalize();
            Vector3 hint = Mathf.Abs(Vector3.Dot(forward, radialUp)) > 0.95f
                ? (Mathf.Abs(Vector3.Dot(forward, Vector3.forward)) > 0.95f ? Vector3.right : Vector3.forward)
                : radialUp;
            camera.transform.rotation = Quaternion.LookRotation(forward, hint);
        }

        static System.Collections.IEnumerator Save(RenderTexture source, string directory, string fileName)
        {
            yield return null;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            string path = Path.Combine(directory, fileName + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            Debug.Log($"[V2Capture] wrote {Path.GetFullPath(path)}");
        }

        public struct MeshAnalysis
        {
            public int VertexCount;
            public int TriangleCount;
            public int BoundaryEdgeCount;
            public int FlippedTriangleCount;
            public int DegenerateBoundaryEdges;
            public int DuplicateIndexBoundaryEdges;
            public int RealGapBoundaryEdges;

            public int DegenerateTriangleCount;
            public int DuplicateTriangleCount;
            public int InvalidIndexCount;
            public int BoundaryEdgeTotal;
            public int NonManifoldEdgeCount;
            public int InconsistentWindingEdgeCount;
        }

        static (int, int, int, int, int, int) PositionEdgeKey(Vector3 a, Vector3 b)
        {
            var ka = (BitConverter.SingleToInt32Bits(a.x), BitConverter.SingleToInt32Bits(a.y), BitConverter.SingleToInt32Bits(a.z));
            var kb = (BitConverter.SingleToInt32Bits(b.x), BitConverter.SingleToInt32Bits(b.y), BitConverter.SingleToInt32Bits(b.z));
            return ka.CompareTo(kb) <= 0
                ? (ka.Item1, ka.Item2, ka.Item3, kb.Item1, kb.Item2, kb.Item3)
                : (kb.Item1, kb.Item2, kb.Item3, ka.Item1, ka.Item2, ka.Item3);
        }

        public static MeshAnalysis AnalyzeMesh(VoxelGpuHierarchy hierarchy)
        {
            if (hierarchy == null || hierarchy.IndexCountBuffer == null || hierarchy.VertexBuffer == null)
                return new MeshAnalysis();

            uint[] idxCountBuf = new uint[1];
            hierarchy.IndexCountBuffer.GetData(idxCountBuf, 0, 0, 1);
            uint[] vtxCountBuf = new uint[1];
            if (hierarchy.VertexCountBuffer != null)
                hierarchy.VertexCountBuffer.GetData(vtxCountBuf, 0, 0, 1);

            int indexCount = (int)idxCountBuf[0];
            int vertexCount = (int)vtxCountBuf[0];
            if (indexCount <= 0 || vertexCount <= 0)
            {
                Debug.Log("[V2Capture] AnalyzeMesh: no mesh yet.");
                return new MeshAnalysis();
            }

            uint[] indices = new uint[indexCount];
            hierarchy.IndexBuffer.GetData(indices, 0, 0, indexCount);

            // Vertex indices point into reserved per-leaf arena ranges, so the
            // highest used index can sit past the total used-vertex count.
            int vertexLimit = hierarchy.VertexBuffer.count;
            int highestIndex = 0;
            for (int i = 0; i < indexCount; i++)
            {
                if ((int)indices[i] > highestIndex)
                    highestIndex = (int)indices[i];
            }

            int vertexReadCount = Mathf.Clamp(highestIndex + 1, 1, vertexLimit);
            Vector3[] verts = new Vector3[vertexReadCount];
            hierarchy.VertexBuffer.GetData(verts, 0, 0, vertexReadCount);

            Vector3 planetCenter = hierarchy.PlanetCenter;

            // Boundary edges: edges shared by exactly one triangle.
            var edgeCounts = new System.Collections.Generic.Dictionary<long, int>();
            var directedEdgeCounts = new System.Collections.Generic.Dictionary<long, int>();
            var triangleKeys = new System.Collections.Generic.HashSet<(int, int, int)>();
            int triCount = indexCount / 3;
            int flipped = 0;
            int degenerateTriangles = 0;
            int degenerateCoincident = 0;
            int degenerateCollinear = 0;
            int flippedSliver = 0;
            int flippedMedium = 0;
            var flippedSamples = new System.Collections.Generic.List<(int, int, int)>();
            int duplicateTriangles = 0;
            int invalidIndices = 0;
            for (int t = 0; t < triCount; t++)
            {
                int i0 = (int)indices[t * 3 + 0];
                int i1 = (int)indices[t * 3 + 1];
                int i2 = (int)indices[t * 3 + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 ||
                    i0 >= vertexReadCount || i1 >= vertexReadCount || i2 >= vertexReadCount)
                {
                    invalidIndices++;
                    continue;
                }

                if (i0 == i1 || i1 == i2 || i0 == i2)
                {
                    degenerateTriangles++;
                    continue;
                }

                Vector3 v0 = verts[i0];
                Vector3 v1 = verts[i1];
                Vector3 v2 = verts[i2];
                Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                float longestEdge = Mathf.Max(
                    Mathf.Max((v1 - v0).sqrMagnitude, (v2 - v1).sqrMagnitude),
                    (v0 - v2).sqrMagnitude);
                float n2 = n.sqrMagnitude;
                if (n2 <= 1e-12f * longestEdge * longestEdge)
                {
                    degenerateTriangles++;
                    if ((v0 - v1).sqrMagnitude == 0f ||
                        (v1 - v2).sqrMagnitude == 0f ||
                        (v0 - v2).sqrMagnitude == 0f)
                        degenerateCoincident++;
                    else
                        degenerateCollinear++;
                }

                Vector3 dir = (v0 + v1 + v2) * (1.0f / 3.0f) - planetCenter;
                if (dir.sqrMagnitude > 1e-6f && n2 > 1e-12f)
                {
                    if (Vector3.Dot(n, dir) < 0f)
                    {
                        flipped++;
                        if (n2 <= 1e-12f * longestEdge * longestEdge)
                            flippedSliver++;
                        else if (n2 <= 1e-8f * longestEdge * longestEdge)
                            flippedMedium++;

                        if (flippedSamples.Count < 5)
                            flippedSamples.Add((i0, i1, i2));

                        if (flipped <= 5)
                        {
                            int sibling = (t % 2 == 0 && t + 1 < triCount) ? t + 1 : -1;
                            float siblingDot = 0f;

                            if (sibling >= 0)
                            {
                                int s0 = (int)indices[sibling * 3 + 0];
                                int s1 = (int)indices[sibling * 3 + 1];
                                int s2 = (int)indices[sibling * 3 + 2];

                                if (s0 < vertexReadCount && s1 < vertexReadCount && s2 < vertexReadCount)
                                {
                                    Vector3 sv0 = verts[s0];
                                    Vector3 sv1 = verts[s1];
                                    Vector3 sv2 = verts[s2];
                                    Vector3 sn = Vector3.Cross(sv1 - sv0, sv2 - sv0);
                                    Vector3 sdir = (sv0 + sv1 + sv2) * (1.0f / 3.0f) - planetCenter;
                                    siblingDot = Vector3.Dot(sn, sdir);
                                }
                            }

                            Debug.Log($"[V2Capture] flipped tri={t} sibling={sibling} " +
                                      $"siblingDot={siblingDot:F4} ids=({i0},{i1},{i2}) " +
                                      $"e=({(v1 - v0).magnitude:F3},{(v2 - v1).magnitude:F3},{(v0 - v2).magnitude:F3}) " +
                                      $"r=({(v0 - planetCenter).magnitude:F1},{(v1 - planetCenter).magnitude:F1},{(v2 - planetCenter).magnitude:F1}) " +
                                      $"p0={v0} p1={v1} p2={v2}");
                        }
                    }
                }

                if (n2 <= 1e-12f * longestEdge * longestEdge && degenerateTriangles <= 3)
                {
                    Debug.Log($"[V2Capture] degenerate tri={t} ids=({i0},{i1},{i2}) " +
                              $"e=({(v1 - v0).magnitude:F6},{(v2 - v1).magnitude:F6},{(v0 - v2).magnitude:F6}) " +
                              $"p0={v0} p1={v1} p2={v2}");
                }

                if (!triangleKeys.Add(OrderTriangle(i0, i1, i2)))
                    duplicateTriangles++;

                // edges
                AddEdge(edgeCounts, i0, i1);
                AddEdge(edgeCounts, i1, i2);
                AddEdge(edgeCounts, i2, i0);
                AddDirectedEdge(directedEdgeCounts, i0, i1);
                AddDirectedEdge(directedEdgeCounts, i1, i2);
                AddDirectedEdge(directedEdgeCounts, i2, i0);
            }

            // Closed manifold check: every undirected edge has exactly two
            // incident triangles, and the two directed copies run opposite.
            int nonManifoldEdges = 0;
            int inconsistentWindingEdges = 0;
            foreach (var kv in edgeCounts)
            {
                if (kv.Value == 1)
                    continue;

                if (kv.Value != 2)
                {
                    nonManifoldEdges++;
                    continue;
                }

                int a = (int)(kv.Key / 10000000L);
                int b = (int)(kv.Key % 10000000L);

                directedEdgeCounts.TryGetValue((long)a * 10000000L + b, out int forward);
                directedEdgeCounts.TryGetValue((long)b * 10000000L + a, out int backward);

                if (forward != 1 || backward != 1)
                    inconsistentWindingEdges++;
            }

            Debug.Log($"[V2Capture] Manifold: degenerateTris={degenerateTriangles} " +
                      $"coincident={degenerateCoincident} collinear={degenerateCollinear} " +
                      $"duplicateTris={duplicateTriangles} invalidIndices={invalidIndices} " +
                      $"nonManifoldEdges={nonManifoldEdges} inconsistentWindingEdges={inconsistentWindingEdges} " +
                      $"flippedSliver={flippedSliver} flippedMedium={flippedMedium}");
            // Collect boundary-edge midpoints for spatial analysis.
            var boundaryMids = new System.Collections.Generic.List<Vector3>();
            int boundaryEdges = 0;
            foreach (var kv in edgeCounts)
            {
                if (kv.Value != 1) continue;
                boundaryEdges++;
                long key = kv.Key;
                int a = (int)(key / 10000000L);
                int b = (int)(key % 10000000L);
                boundaryMids.Add((verts[a] + verts[b]) * 0.5f);
            }


            // Face-neighbour LOD delta histogram (positive faces only, so each
            // leaf pair is counted once).
            try
            {
                int leafCap = hierarchy.ActiveLeafBuffer.count;
                uint[] leafRaw = new uint[leafCap * 6];
                hierarchy.ActiveLeafBuffer.GetData(leafRaw, 0, 0, leafRaw.Length);
                int nodeCap = hierarchy.ActiveLeafMeshSlotBuffer.count;
                uint[] slotMap = new uint[nodeCap];
                hierarchy.ActiveLeafMeshSlotBuffer.GetData(slotMap, 0, 0, nodeCap);

                uint activeLeafCount = 0u;
                uint[] activeRaw = new uint[1];
                hierarchy.ActiveLeafCountBuffer.GetData(activeRaw, 0, 0, 1);
                activeLeafCount = activeRaw[0] < (uint)leafCap ? activeRaw[0] : (uint)leafCap;

                int[] deltas = new int[7];
                int sameLodAligned = 0;
                int duplicateSlot = 0;
                int topoCount = hierarchy.ActiveLeafNeighborTopologyBuffer.count * 24;
                uint[] topo = new uint[topoCount];
                hierarchy.ActiveLeafNeighborTopologyBuffer.GetData(topo, 0, 0, topoCount);
                for (int s = 0; s < (int)activeLeafCount; s++)
                {
                    uint node = leafRaw[s * 6 + 0];
                    if (node == 0xFFFFFFFFu || node >= (uint)nodeCap) continue;
                    int lod = (int)leafRaw[s * 6 + 1];
                    int topoBase = (int)node * 24;
                    for (int face = 1; face < 6; face += 2)
                    {
                        for (int q = 0; q < 4; q++)
                        {
                            uint neighborNode = topo[topoBase + face * 4 + q];
                            if (neighborNode == 0xFFFFFFFFu || neighborNode >= (uint)nodeCap) continue;
                            uint neighborSlot = slotMap[neighborNode];
                            if (neighborSlot >= (uint)leafCap) continue;
                            if (neighborSlot == (uint)s) continue;
                            if (leafRaw[neighborSlot * 6 + 0] != neighborNode) continue;
                            int delta = lod - (int)leafRaw[neighborSlot * 6 + 1];
                            deltas[Mathf.Clamp(delta + 3, 0, 6)]++;
                            if (delta == 0)
                            {
                                // Check that the neighbour really sits across this face.
                                Vector3 o = new Vector3(
                                    (int)leafRaw[s * 6 + 2] * BaseLatticeSize,
                                    (int)leafRaw[s * 6 + 3] * BaseLatticeSize,
                                    (int)leafRaw[s * 6 + 4] * BaseLatticeSize);
                                Vector3 n = new Vector3(
                                    (int)leafRaw[neighborSlot * 6 + 2] * BaseLatticeSize,
                                    (int)leafRaw[neighborSlot * 6 + 3] * BaseLatticeSize,
                                    (int)leafRaw[neighborSlot * 6 + 4] * BaseLatticeSize);
                                Vector3 expected = o;
                                int axis = face >> 1;
                                float leafExtent = 32f * BaseLatticeSize * Mathf.Pow(2f, lod);
                                if (axis == 0) expected.x += (face == 1) ? leafExtent : -leafExtent;
                                else if (axis == 1) expected.y += (face == 3) ? leafExtent : -leafExtent;
                                else expected.z += (face == 5) ? leafExtent : -leafExtent;
                                if ((n - expected).sqrMagnitude < 1e-3f)
                                    sameLodAligned++;
                            }
                        }
                    }
                }
                Debug.Log($"[V2Capture] Face LOD deltas: <=-3:{deltas[0]} -2:{deltas[1]} -1:{deltas[2]} " +
                          $"0:{deltas[3]} +1:{deltas[4]} +2:{deltas[5]} >=+3:{deltas[6]} " +
                          $"sameLodAligned={sameLodAligned} duplicateSlot={duplicateSlot}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[V2Capture] delta diag failed: {e.Message}");
            }

            // Boundary edges: a geometric edge that exists twice with different index
            // pairs is an index mismatch at a seam; one that exists once is a real gap.
            var positionEdges = new System.Collections.Generic.Dictionary<(int, int, int, int, int, int), int>();
            for (int t = 0; t < triCount; t++)
            {
                int i0 = (int)indices[t * 3 + 0];
                int i1 = (int)indices[t * 3 + 1];
                int i2 = (int)indices[t * 3 + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0 ||
                    i0 >= vertexReadCount || i1 >= vertexReadCount || i2 >= vertexReadCount)
                    continue;
                AddPositionEdge(positionEdges, verts[i0], verts[i1]);
                AddPositionEdge(positionEdges, verts[i1], verts[i2]);
                AddPositionEdge(positionEdges, verts[i2], verts[i0]);
            }

            int degenerateBoundary = 0;
            int duplicateIndexBoundary = 0;
            int realGapBoundary = 0;
            var edgeSamples = new System.Collections.Generic.List<string>();
            var gapSamples = new System.Collections.Generic.List<(int, int)>();
            foreach (var kv in edgeCounts)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key / 10000000L);
                int b = (int)(kv.Key % 10000000L);
                Vector3 va = verts[a];
                Vector3 vb = verts[b];
                positionEdges.TryGetValue(PositionEdgeKey(va, vb), out int copies);
                if (va == vb) degenerateBoundary++;
                else if (copies >= 2) duplicateIndexBoundary++;
                else
                {
                    realGapBoundary++;
                    if (gapSamples.Count < 5)
                        gapSamples.Add((a, b));
                }
                if (edgeSamples.Count < 15)
                    edgeSamples.Add($"v0={a} {va}  v1={b} {vb}  posCopies={copies}");
            }
            uint[] flagRaw = new uint[1];
            hierarchy.MeshOverflowFlagsBuffer.GetData(flagRaw, 0, 0, 1);
            Debug.Log($"[V2Capture] Boundary split: degenerate={degenerateBoundary} " +
                      $"duplicateIndex={duplicateIndexBoundary} realGap={realGapBoundary} " +
                      $"flags=0x{flagRaw[0] & 0xFFFFu:X4}");
            foreach (var s in edgeSamples)
                Debug.Log($"[V2Capture]   boundary {s}");

            // Which leaves own the endpoints of the first few real gaps.
            try
            {
                int leafCap2 = hierarchy.ActiveLeafBuffer.count;
                uint[] leafRaw2 = new uint[leafCap2 * 6];
                hierarchy.ActiveLeafBuffer.GetData(leafRaw2, 0, 0, leafRaw2.Length);
                uint[] infoRaw2 = new uint[leafCap2 * 7];
                hierarchy.ActiveLeafMeshInfoBuffer.GetData(infoRaw2, 0, 0, infoRaw2.Length);

                var ranges = new System.Collections.Generic.List<LeafRange>();
                for (int s = 0; s < leafCap2; s++)
                {
                    if (infoRaw2[s * 7 + 0] == 0xFFFFFFFFu) continue;
                    uint vertexBase = infoRaw2[s * 7 + 1];
                    uint vertexCapacity = infoRaw2[s * 7 + 2];
                    if (vertexCapacity == 0u) continue;
                    int leafLod = (int)leafRaw2[s * 6 + 1];
                    ranges.Add(new LeafRange
                    {
                        slot = s,
                        start = vertexBase,
                        end = vertexBase + vertexCapacity,
                        lod = leafLod,
                        origin = new Vector3(
                            (int)leafRaw2[s * 6 + 2] * BaseLatticeSize,
                            (int)leafRaw2[s * 6 + 3] * BaseLatticeSize,
                            (int)leafRaw2[s * 6 + 4] * BaseLatticeSize),
                        step = BaseLatticeSize * Mathf.Pow(2f, leafLod),
                    });
                }
                ranges.Sort((x, y) => x.start.CompareTo(y.start));

                foreach (var s in flippedSamples)
                {
                    Debug.Log($"[V2Capture] flipped sample ids=({s.Item1},{s.Item2},{s.Item3}) " +
                              $"leaves=({DescribeLeaf(ranges, FindLeaf(ranges, s.Item1))}," +
                              $"{DescribeLeaf(ranges, FindLeaf(ranges, s.Item2))}," +
                              $"{DescribeLeaf(ranges, FindLeaf(ranges, s.Item3))})");
                }

                foreach (var pair in gapSamples)
                {
                    Debug.Log($"[V2Capture]   gap {DescribeVertex(ranges, verts, pair.Item1)} | " +
                              $"{DescribeVertex(ranges, verts, pair.Item2)}");
                }


                // Index range of each leaf: the arena that received a triangle
                // tells which writer produced it.
                var idxRanges = new System.Collections.Generic.List<(uint start, uint end, int slot)>();
                for (int s = 0; s < leafCap2; s++)
                {
                    if (infoRaw2[s * 7 + 0] == 0xFFFFFFFFu) continue;
                    uint indexBaseR = infoRaw2[s * 7 + 4];
                    uint indexCapacityR = infoRaw2[s * 7 + 5];
                    if (indexCapacityR == 0u) continue;
                    idxRanges.Add((indexBaseR, indexBaseR + indexCapacityR, s));
                }

                // Triangles that use the endpoints of the first gaps: this
                // shows which polygon around the vertex is missing.
                var wantedVertices = new System.Collections.Generic.HashSet<int>();
                foreach (var pair in gapSamples)
                {
                    wantedVertices.Add(pair.Item1);
                    wantedVertices.Add(pair.Item2);
                }
                var triSeen = new System.Collections.Generic.Dictionary<int, int>();
                for (int t = 0; t < triCount; t++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int v = (int)indices[t * 3 + k];
                        if (!wantedVertices.Contains(v)) continue;
                        triSeen.TryGetValue(v, out int seenTri);
                        if (seenTri >= 10) continue;
                        triSeen[v] = seenTri + 1;
                        int na = (int)indices[t * 3 + (k + 1) % 3];
                        int nb = (int)indices[t * 3 + (k + 2) % 3];
                        uint firstIndex = indices[t * 3];
                        int arenaSlot = -1;
                        for (int r = 0; r < idxRanges.Count; r++)
                        {
                            if (firstIndex >= idxRanges[r].start && firstIndex < idxRanges[r].end)
                            {
                                arenaSlot = idxRanges[r].slot;
                                break;
                            }
                        }
                        string arenaText = arenaSlot < 0
                            ? "arena=?"
                            : $"arena=slot{arenaSlot} lod{(int)leafRaw2[arenaSlot * 6 + 1]} origin=({(int)leafRaw2[arenaSlot * 6 + 2]},{(int)leafRaw2[arenaSlot * 6 + 3]},{(int)leafRaw2[arenaSlot * 6 + 4]})";
                        Debug.Log($"[V2Capture]   tri v={v} of tri={t} {arenaText} -> a={DescribeVertex(ranges, verts, na)} b={DescribeVertex(ranges, verts, nb)}");
                    }
                }

                // Neighbour LOD per face and quadrant of the leaves around the gaps.
                var slotMapG = new uint[hierarchy.ActiveLeafMeshSlotBuffer.count];
                hierarchy.ActiveLeafMeshSlotBuffer.GetData(slotMapG, 0, 0, slotMapG.Length);
                int topoCountG = hierarchy.ActiveLeafNeighborTopologyBuffer.count * 24;
                var topoG = new uint[topoCountG];
                hierarchy.ActiveLeafNeighborTopologyBuffer.GetData(topoG, 0, 0, topoCountG);
                var gapLeaves = new System.Collections.Generic.HashSet<int>();
                foreach (var pair in gapSamples)
                {
                    int l0 = FindLeaf(ranges, pair.Item1);
                    int l1 = FindLeaf(ranges, pair.Item2);
                    if (l0 >= 0) gapLeaves.Add(ranges[l0].slot);
                    if (l1 >= 0) gapLeaves.Add(ranges[l1].slot);
                }
                foreach (int slot in gapLeaves)
                {
                    uint node = leafRaw2[slot * 6 + 0];
                    if (node == 0xFFFFFFFFu || node >= (uint)slotMapG.Length) continue;
                    int topoBaseG = (int)node * 24;
                    var text = new System.Text.StringBuilder();
                    for (int f = 0; f < 6; f++)
                    {
                        text.Append($" f{f}[");
                        for (int q = 0; q < 4; q++)
                        {
                            uint nn = topoG[topoBaseG + f * 4 + q];
                            if (nn == 0xFFFFFFFFu) { text.Append("-,"); continue; }
                            uint ns = slotMapG[nn];
                            if (ns >= (uint)leafCap2) { text.Append("?,"); continue; }
                            text.Append($"{(int)leafRaw2[ns * 6 + 1]},");
                        }
                        text.Append(']');
                    }
                    Debug.Log($"[V2Capture]   topo slot={slot} node={node} lod={(int)leafRaw2[slot * 6 + 1]} " +
                              $"origin=({(int)leafRaw2[slot * 6 + 2]},{(int)leafRaw2[slot * 6 + 3]},{(int)leafRaw2[slot * 6 + 4]})*{BaseLatticeSize}{text}");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[V2Capture] gap diag failed: {e.Message}");
            }

            // Radial distribution of hole midpoints.
            float rMin = float.MaxValue, rMax = 0f, rSum = 0f;
            int[] latBuckets = new int[8]; // latitude bands from south to north pole
            foreach (var m in boundaryMids)
            {
                float r = Vector3.Distance(m, planetCenter);
                if (r < rMin) rMin = r;
                if (r > rMax) rMax = r;
                rSum += r;
                Vector3 dir = (m - planetCenter);
                if (dir.sqrMagnitude > 1e-6f)
                {
                    dir.Normalize();
                    float lat = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)); // -pi/2..pi/2
                    int band = Mathf.Clamp((int)((lat + Mathf.PI * 0.5f) / (Mathf.PI / 8f)), 0, 7);
                    latBuckets[band]++;
                }
            }
            float rMean = boundaryMids.Count > 0 ? rSum / boundaryMids.Count : 0f;

            Debug.Log($"[V2Capture] Mesh analysis: verts={vertexCount} tris={triCount} " +
                      $"boundaryEdges={boundaryEdges} (holes) flippedTris={flipped}");
            Debug.Log($"[V2Capture] Hole radial: min={rMin:F1} max={rMax:F1} mean={rMean:F1} (planetRadius={hierarchy.PlanetRadius})");
            Debug.Log($"[V2Capture] Hole latitude bands (S->N): {string.Join(",", latBuckets)}");

            return new MeshAnalysis
            {
                VertexCount = vertexCount,
                TriangleCount = triCount,
                BoundaryEdgeCount = boundaryEdges,
                FlippedTriangleCount = flipped,
                DegenerateBoundaryEdges = degenerateBoundary,
                DuplicateIndexBoundaryEdges = duplicateIndexBoundary,
                RealGapBoundaryEdges = realGapBoundary,
                DegenerateTriangleCount = degenerateTriangles,
                DuplicateTriangleCount = duplicateTriangles,
                InvalidIndexCount = invalidIndices,
                BoundaryEdgeTotal = boundaryEdges,
                NonManifoldEdgeCount = nonManifoldEdges,
                InconsistentWindingEdgeCount = inconsistentWindingEdges,
            };
        }

        struct LeafRange
        {
            public int slot;
            public uint start;
            public uint end;
            public int lod;
            public Vector3 origin;
            public float step;
        }

        static string DescribeLeaf(System.Collections.Generic.List<LeafRange> ranges, int index)
        {
            if (index < 0) return "?";
            LeafRange r = ranges[index];
            return $"slot{r.slot}/lod{r.lod}";
        }

        static int FindLeaf(System.Collections.Generic.List<LeafRange> ranges, int vertex)
        {
            int lo = 0;
            int hi = ranges.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (vertex < ranges[mid].start) hi = mid - 1;
                else if (vertex >= ranges[mid].end) lo = mid + 1;
                else return mid;
            }
            return -1;
        }

        static string DescribeVertex(
            System.Collections.Generic.List<LeafRange> ranges,
            Vector3[] verts,
            int index)
        {
            int leaf = FindLeaf(ranges, index);
            if (leaf < 0)
                return $"v={index} {verts[index]} leaf=?";

            LeafRange r = ranges[leaf];
            Vector3 c = (verts[index] - r.origin) / r.step;
            return $"v={index} {verts[index]} lod={r.lod} " +
                   $"cell=({Mathf.FloorToInt(c.x)},{Mathf.FloorToInt(c.y)},{Mathf.FloorToInt(c.z)}) " +
                   $"origin={r.origin}";
        }

        static void AddPositionEdge(
            System.Collections.Generic.Dictionary<(int, int, int, int, int, int), int> d,
            Vector3 a,
            Vector3 b)
        {
            var key = PositionEdgeKey(a, b);
            d.TryGetValue(key, out int c);
            d[key] = c + 1;
        }

        static (int, int, int) OrderTriangle(int a, int b, int c)
        {
            if (a > b) { int t = a; a = b; b = t; }
            if (b > c) { int t = b; b = c; c = t; }
            if (a > b) { int t = a; a = b; b = t; }
            return (a, b, c);
        }

        static void AddDirectedEdge(System.Collections.Generic.Dictionary<long, int> d, int a, int b)
        {
            long key = (long)a * 10000000L + b;
            if (d.TryGetValue(key, out int c)) d[key] = c + 1;
            else d[key] = 1;
        }

        static void AddEdge(System.Collections.Generic.Dictionary<long, int> d, int a, int b)
        {
            if (a > b) { int t = a; a = b; b = t; }
            long key = (long)a * 10000000L + b;
            if (d.TryGetValue(key, out int c)) d[key] = c + 1;
            else d[key] = 1;
        }

        static System.Collections.IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }
    }
}