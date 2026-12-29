using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Mesh;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Stage 3 acceptance tests for the GPU Dual Contouring mesher. Everything is verified on
    /// the buffers the GPU produced: quad/index counts, index range, the QEF placement rule
    /// (a vertex must stay inside its own cell), unit normals and non-degenerate triangles.
    /// </summary>
    public sealed class DualContouringGpuTests
    {
        // A depth cap that does not flatten the whole planet: close to the surface the leaves reach
        // the cap, the far side stays 1-2 levels coarser, which is exactly the Stage 4 seam case.
        const int OctreeCapacity = 65536;
        const int OctreeMaxDepthCap = 6;
        const int MeshMaxLeaves = 8192;
        const int UpdatesToConverge = 6;

        GameObject _planetObject;
        GameObject _cameraObject;
        VoxelPlanetManager _manager;
        OctreeManager _octree;
        OctreeMeshBuilder _builder;
        Camera _camera;

        float Radius => _manager.Planet.Parameters.Radius;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            string error = GPUResourceManager.VerifyEnvironment(out _);
            if (error != null)
            {
                Assert.Ignore("Compute shaders are unavailable on this machine: " + error);
            }

            _planetObject = new GameObject("Voxel Planet (DC test)");
            _manager = _planetObject.AddComponent<VoxelPlanetManager>();
            _manager.Settings.SampleResolution = 8;
            _manager.RequestRegenerate();

            _cameraObject = new GameObject("DC Test Camera");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.fieldOfView = 60f;
            _camera.nearClipPlane = 1f;
            _camera.farClipPlane = 1e7f;

            yield return null;
            yield return null;

            _octree = _planetObject.AddComponent<OctreeManager>();
            _octree.Settings.Capacity = OctreeCapacity;
            _octree.Settings.MaxDepth = OctreeMaxDepthCap;
            _octree.Settings.MaxVisibleLeaves = MeshMaxLeaves;
            _octree.Settings.DetailRadius = 0f;      // pure voxel ladder, capped by MaxDepth
            _octree.Settings.CollapseScreenPixels = 0f;

            _builder = _planetObject.AddComponent<OctreeMeshBuilder>();
            _builder.Settings.MaxLeaves = MeshMaxLeaves;

            Assert.IsTrue(_manager.Planet.IsValid, "Planet generation failed: " + _manager.InitializationError);
            Assert.IsTrue(_octree.EnsureInitialized(), "Octree initialisation failed: " + _octree.Failure);
            Assert.IsTrue(_builder.EnsureInitialized(), "Mesh builder initialisation failed: " + _builder.Failure);

            PlaceCamera(Radius + 2000f);
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (_cameraObject != null)
            {
                UnityEngine.Object.Destroy(_cameraObject);
            }
            if (_planetObject != null)
            {
                UnityEngine.Object.Destroy(_planetObject);
            }
        }

        void PlaceCamera(float distanceFromCenter)
        {
            Vector3 center = PlanetCoordinates.ToVector3(_manager.Planet.Center);
            _camera.transform.position = center + Vector3.up * distanceFromCenter +
                                         Vector3.forward * distanceFromCenter * 0.35f;
            _camera.transform.LookAt(center);
        }

        IEnumerator RunOctreeUpdates(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(_octree.UpdateOctree(_camera), "Octree update failed: " + _octree.Failure);
                yield return null;
            }
        }

        static IEnumerator WaitUntil(Func<bool> condition, string what)
        {
            float start = Time.realtimeSinceStartup;
            while (!condition())
            {
                if (Time.realtimeSinceStartup - start > 120f)
                {
                    Assert.Fail(what + " timed out.");
                }
                yield return null;
            }
        }

        IEnumerator ReadMesh(Action<MeshCounters> counters = null, Action<Vector4[]> vertices = null,
            Action<Vector4[]> normals = null, Action<uint[]> indices = null)
        {
            bool done = false;
            Assert.IsTrue(_builder.RebuildMesh(_camera, true), "Mesh rebuild failed: " + _builder.Failure);
            yield return null;

            if (counters != null)
            {
                MeshCounters value = default;
                bool finished = false;
                Assert.IsTrue(_builder.RequestCountersReadback(c => { value = c; finished = true; }));
                yield return WaitUntil(() => finished, "mesh counter readback");
                counters(value);
                done = true;
            }
            if (vertices != null)
            {
                Vector4[] value = null;
                bool finished = false;
                Assert.IsTrue(_builder.RequestVerticesReadback(v => { value = v; finished = true; }));
                yield return WaitUntil(() => finished, "vertex readback");
                vertices(value);
                done = true;
            }
            if (normals != null)
            {
                Vector4[] value = null;
                bool finished = false;
                Assert.IsTrue(_builder.RequestNormalsReadback(v => { value = v; finished = true; }));
                yield return WaitUntil(() => finished, "normal readback");
                normals(value);
                done = true;
            }
            if (indices != null)
            {
                uint[] value = null;
                bool finished = false;
                Assert.IsTrue(_builder.RequestIndicesReadback(v => { value = v; finished = true; }));
                yield return WaitUntil(() => finished, "index readback");
                indices(value);
                done = true;
            }
            Assert.IsTrue(done, "Nothing was read back.");
        }

        IEnumerator ReadTree(Action<OctreeNodeGPU[]> nodes, Action<uint[]> visibleLeaves)
        {
            OctreeNodeGPU[] nodeData = null;
            uint[] leafData = null;
            bool nodesDone = false;
            bool leavesDone = false;
            Assert.IsTrue(_octree.RequestNodesReadback(n => { nodeData = n; nodesDone = true; }));
            Assert.IsTrue(_octree.RequestVisibleLeafIndicesReadback(v => { leafData = v; leavesDone = true; }));
            yield return WaitUntil(() => nodesDone && leavesDone, "octree readback");
            nodes(nodeData);
            visibleLeaves(leafData);
        }

        static int FindLeafAt(Vector3 p, OctreeNodeGPU[] nodes, uint[] children)
        {
            OctreeNodeGPU root = nodes[0];
            float half = root.Size * 0.5f;
            Vector3 d = p - root.Center;
            if (Mathf.Abs(d.x) > half * 1.001f || Mathf.Abs(d.y) > half * 1.001f || Mathf.Abs(d.z) > half * 1.001f)
            {
                return -1;
            }

            int index = 0;
            OctreeNodeGPU node = root;
            int guard = 0;
            while (!node.IsLeaf && guard < 32)
            {
                int octant = (p.x > node.Center.x ? 1 : 0) |
                             (p.y > node.Center.y ? 2 : 0) |
                             (p.z > node.Center.z ? 4 : 0);
                int slot = node.FirstChildSlot + octant;
                if (slot < 0 || slot >= children.Length)
                {
                    return -1;
                }
                index = (int)children[slot];
                if (index < 0 || index >= nodes.Length)
                {
                    return -1;
                }
                node = nodes[index];
                guard++;
            }
            return node.IsLeaf ? index : -1;
        }

        IEnumerator ReadChildrenIndices(Action<uint[]> sink)
        {
            uint[] value = null;
            bool done = false;
            Assert.IsTrue(_octree.RequestChildrenReadback(v => { value = v; done = true; }));
            yield return WaitUntil(() => done, "child index readback");
            sink(value);
        }

        /// <summary>
        /// <summary>
        /// Stage 4: an LOD seam is closed by a transition band instead of moving vertices. No
        /// vertex leaves its cell any more, and every triangle that mixes two leaves must weld a
        /// leaf to a neighbour exactly one LOD level away, across their shared face.
        /// </summary>
        [UnityTest]
        public IEnumerator Mesh_BuildsTransitionBandAcrossCoarseSeams()
        {
            yield return RunOctreeUpdates(UpdatesToConverge);

            MeshCounters counters = default;
            Vector4[] vertices = null;
            uint[] indices = null;
            yield return ReadMesh(c => counters = c, vertices: v => vertices = v, indices: i => indices = i);

            OctreeNodeGPU[] nodes = null;
            uint[] visibleLeaves = null;
            uint[] children = null;
            yield return ReadTree(n => nodes = n, v => visibleLeaves = v);
            yield return ReadChildrenIndices(c => children = c);

            Assert.IsNotNull(vertices);
            Assert.IsNotNull(indices);
            Assert.IsNotNull(nodes);
            Assert.IsNotNull(visibleLeaves);
            Assert.Greater(counters.Indices, 0);

            const int verticesPerLeaf = OctreeMeshSettings.VerticesPerLeaf;
            int slots = Mathf.Min(visibleLeaves.Length, counters.LeavesMeshed);

            // The mesher welds a seam through the coarse leaf's mesh slot, which compaction
            // publishes in the node itself. A single missing entry would silently drop bands.
            int mapped = 0;
            for (int slot = 0; slot < slots; slot++)
            {
                if (nodes[visibleLeaves[slot]].Requests.Y == slot + 1)
                {
                    mapped++;
                }
            }

            int seamFaces = 0;
            for (int slot = 0; slot < slots; slot++)
            {
                OctreeNodeGPU leaf = nodes[visibleLeaves[slot]];
                if (!leaf.IsLeaf)
                {
                    continue;
                }
                float epsilon = Mathf.Max(leaf.Size * 0.01f, 0.001f);
                for (int f = 0; f < 6; f++)
                {
                    var dir = new Vector3(
                        f == 0 ? 1f : (f == 1 ? -1f : 0f),
                        f == 2 ? 1f : (f == 3 ? -1f : 0f),
                        f == 4 ? 1f : (f == 5 ? -1f : 0f));
                    int neighborIndex = FindLeafAt(leaf.Center + dir * (leaf.Size * 0.5f + epsilon), nodes, children);
                    if (neighborIndex >= 0 && nodes[neighborIndex].IsLeaf &&
                        nodes[neighborIndex].Depth == leaf.Depth - 1)
                    {
                        seamFaces++;
                    }
                }
            }

            Debug.Log($"[VoxelPlanetEngine] DC seams: {mapped}/{slots} leaf slots mapped, " +
                      $"{seamFaces} faces shared with a leaf one level coarser; GPU: " +
                      $"{counters.SeamFaces} seam faces, {counters.SeamEdges} sign-changing seam edges, " +
                      $"{counters.SeamWelds} welds, {counters.SeamPolygons} band polygons, " +
                      $"{counters.SeamSkips} quads skipped, {counters.SeamActiveCells} active first cells, " +
                      $"{counters.Quads} polygons, {counters.Indices} indices.");
            Assert.AreEqual(slots, mapped, "CompactLeaves must publish every visible leaf's slot.");

            int triangles = counters.Indices / 3;
            const int step = 1; // seam polygons are a small share; sample none of them away

            int sampled = 0;
            int welded = 0;

            for (int tri = 0; tri < triangles; tri += step)
            {
                int i0 = tri * 3;
                int slot0 = (int)(indices[i0 + 0] / (uint)verticesPerLeaf);
                int slot1 = (int)(indices[i0 + 1] / (uint)verticesPerLeaf);
                int slot2 = (int)(indices[i0 + 2] / (uint)verticesPerLeaf);

                int other = slot1 != slot0 ? slot1 : slot2;
                sampled++;
                if (other == slot0)
                {
                    continue; // an ordinary quad half inside one leaf
                }

                Assert.Less(Mathf.Max(slot0, other), slots, "An index points past the meshed leaf slots.");

                OctreeNodeGPU a = nodes[visibleLeaves[slot0]];
                OctreeNodeGPU b = nodes[visibleLeaves[other]];
                Assert.IsTrue(a.IsLeaf && b.IsLeaf, "A meshed vertex must belong to a leaf.");

                int difference = a.Depth - b.Depth;
                Assert.AreEqual(1, Mathf.Abs(difference),
                    $"A seam triangle welds leaves {a.Depth} and {b.Depth} deep; a transition is 2:1 only.");

                OctreeNodeGPU fine = difference > 0 ? a : b;
                OctreeNodeGPU coarse = difference > 0 ? b : a;

                Vector3 delta = fine.Center - coarse.Center;
                float halfSum = (fine.Size + coarse.Size) * 0.5f;
                int touching = 0;
                int overlapping = 0;
                for (int axis = 0; axis < 3; axis++)
                {
                    float gap = Mathf.Abs(delta[axis]) - halfSum;
                    if (Mathf.Abs(gap) <= fine.Size * 1e-3f)
                    {
                        touching++;
                    }
                    else if (halfSum - Mathf.Abs(delta[axis]) > fine.Size * 0.5f)
                    {
                        overlapping++;
                    }
                }

                Assert.AreEqual(1, touching,
                    "A seam triangle must weld two leaves across one shared face.");
                Assert.AreEqual(2, overlapping,
                    "The two leaves of a seam must overlap along the other axes.");
                welded++;
            }

            Debug.Log($"[VoxelPlanetEngine] DC seams: {sampled} triangles sampled, {welded} transition-band " +
                      $"triangles welding leaves one LOD level apart.");
            Assert.Greater(welded, 0,
                "No transition band was found - a 2:1 seam should exist near the camera.");
        }

        [UnityTest]
        public IEnumerator Mesh_ProducesQuadsAndIndices()
        {
            yield return RunOctreeUpdates(UpdatesToConverge);

            MeshCounters counters = default;
            yield return ReadMesh(c => counters = c);

            Debug.Log($"[VoxelPlanetEngine] DC mesh: {counters.Quads} quads ({counters.Triangles} triangles) " +
                      $"from {counters.LeavesMeshed} leaves.");

            Assert.Greater(counters.Quads, 0, "The mesher produced no quads: no sign change was found.");
            Assert.Greater(counters.LeavesMeshed, 0, "No visible leaf reached the mesher.");
            // Interiors emit quads (two triangles); a transition-band polygon emits one or two.
            Assert.AreEqual(0, counters.Indices % 3, "An index buffer must hold whole triangles.");
            Assert.GreaterOrEqual(counters.Indices, counters.Quads * 3,
                "Every polygon emits at least one triangle.");
            Assert.LessOrEqual(counters.Indices, counters.Quads * 6,
                "A polygon is a quad or a single triangle.");
            Assert.AreEqual(0, counters.IndexOverflows, "The index budget overflowed; raise MaxQuadsPerLeaf.");
            Assert.LessOrEqual(counters.Indices, _builder.IndexCapacity);
            Assert.LessOrEqual(counters.LeavesMeshed, _builder.MaxLeaves);
        }

        [UnityTest]
        public IEnumerator Mesh_VerticesStayInsideTheirCells()
        {
            yield return RunOctreeUpdates(UpdatesToConverge);

            MeshCounters counters = default;
            Vector4[] vertices = null;
            uint[] indices = null;
            yield return ReadMesh(c => counters = c, vertices: v => vertices = v, indices: i => indices = i);

            OctreeNodeGPU[] nodes = null;
            uint[] visibleLeaves = null;
            yield return ReadTree(n => nodes = n, v => visibleLeaves = v);

            Assert.IsNotNull(vertices);
            Assert.IsNotNull(nodes);
            Assert.IsNotNull(visibleLeaves);
            Assert.Greater(counters.Indices, 0);

            const int verticesPerLeaf = OctreeMeshSettings.VerticesPerLeaf;
            const int cellsPerLeaf = OctreeMeshSettings.CellsPerLeaf;
            int sampled = 0;
            int strictlyInside = 0;
            int seamVertices = 0;

            int step = Mathf.Max(1, counters.Indices / 2000);
            for (int i = 0; i < counters.Indices; i += step)
            {
                uint index = indices[i];
                int slot = (int)(index / (uint)verticesPerLeaf);
                int cell = (int)(index % (uint)verticesPerLeaf);

                Assert.Less(slot, visibleLeaves.Length, "Index points past the visible leaf list.");
                uint nodeIndex = visibleLeaves[slot];
                Assert.Less((int)nodeIndex, nodes.Length, "Visible leaf points outside the node buffer.");

                OctreeNodeGPU node = nodes[nodeIndex];
                Assert.IsTrue(node.IsLeaf, "A meshed node must be a leaf.");

                float cellSize = node.Size / cellsPerLeaf;
                Vector3 origin = node.Center - Vector3.one * (node.Size * 0.5f);
                Vector3Int cellCoordinates = OctreeMeshSettings.CellOfVertexSlot(cell);
                int cx = cellCoordinates.x;
                int cy = cellCoordinates.y;
                int cz = cellCoordinates.z;
                if (cx < 0 || cy < 0 || cz < 0)
                {
                    // Halo cell: it belongs to the neighbouring leaf and its vertex is resolved
                    // against that leaf, so the QEF-in-cell rule does not apply here.
                    seamVertices++;
                    continue;
                }
                Vector3 cellMin = origin + new Vector3(cx, cy, cz) * cellSize;
                Vector3 cellMax = cellMin + Vector3.one * cellSize;

                Vector3 position = vertices[index];
                float tolerance = cellSize * 1e-3f;

                Assert.IsTrue(float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z),
                    $"Vertex {index} is not finite.");

                // Stage 4 no longer moves seam vertices: every cell keeps its own QEF point and a
                // transition band closes the LOD step, so face cells obey the strict rule too.

                Assert.That(position.x, Is.InRange(cellMin.x - tolerance, cellMax.x + tolerance),
                    $"Vertex {index} left its cell in X ({position.x} vs [{cellMin.x}, {cellMax.x}]).");
                Assert.That(position.y, Is.InRange(cellMin.y - tolerance, cellMax.y + tolerance),
                    $"Vertex {index} left its cell in Y ({position.y} vs [{cellMin.y}, {cellMax.y}]).");
                Assert.That(position.z, Is.InRange(cellMin.z - tolerance, cellMax.z + tolerance),
                    $"Vertex {index} left its cell in Z ({position.z} vs [{cellMin.z}, {cellMax.z}]).");

                float inset = cellSize * 0.005f;
                if (position.x > cellMin.x + inset && position.x < cellMax.x - inset &&
                    position.y > cellMin.y + inset && position.y < cellMax.y - inset &&
                    position.z > cellMin.z + inset && position.z < cellMax.z - inset)
                {
                    strictlyInside++;
                }
                sampled++;
            }

            Debug.Log($"[VoxelPlanetEngine] DC placement: {sampled} vertices checked, " +
                      $"{strictlyInside} strictly inside their cell, {seamVertices} halo vertices skipped.");
            Assert.Greater(sampled, 0, "No vertex was sampled.");
            Assert.Greater(strictlyInside, sampled * 9 / 10,
                "Most interior QEF vertices should sit inside the cell instead of on its border.");
        }

        [UnityTest]
        public IEnumerator Mesh_NormalsAreUnitLengthAndFinite()
        {
            yield return RunOctreeUpdates(UpdatesToConverge);

            MeshCounters counters = default;
            Vector4[] normals = null;
            uint[] indices = null;
            yield return ReadMesh(c => counters = c, normals: n => normals = n, indices: i => indices = i);

            Assert.IsNotNull(normals);
            Assert.Greater(counters.Indices, 0);

            int step = Mathf.Max(1, counters.Indices / 1000);
            int checkedCount = 0;
            for (int i = 0; i < counters.Indices; i += step)
            {
                Vector4 n = normals[indices[i]];
                var normal = new Vector3(n.x, n.y, n.z);
                Assert.IsFalse(float.IsNaN(normal.x) || float.IsNaN(normal.y) || float.IsNaN(normal.z),
                    "A vertex normal is NaN.");
                Assert.AreEqual(1f, normal.magnitude, 0.02f,
                    "Stored normals must be normalised (the mesher normalises the edge normals).");
                checkedCount++;
            }

            Assert.Greater(checkedCount, 0);
        }

        [UnityTest]
        public IEnumerator Mesh_IndicesAreInRangeAndTrianglesHaveArea()
        {
            yield return RunOctreeUpdates(UpdatesToConverge);

            MeshCounters counters = default;
            Vector4[] vertices = null;
            uint[] indices = null;
            yield return ReadMesh(c => counters = c, vertices: v => vertices = v, indices: i => indices = i);

            Assert.IsNotNull(vertices);
            Assert.IsNotNull(indices);
            Assert.Greater(counters.Indices, 0);
            Assert.AreEqual(0, counters.Indices % 3, "Triangles need whole index triples.");

            int maxIndex = _builder.MaxLeaves * OctreeMeshSettings.VerticesPerLeaf;
            int triangles = counters.Indices / 3;
            int step = Mathf.Max(1, triangles / 1000);
            int sampled = 0;
            int nonDegenerate = 0;

            for (int tri = 0; tri < triangles; tri += step)
            {
                int i0 = tri * 3;
                uint a = indices[i0 + 0];
                uint b = indices[i0 + 1];
                uint c = indices[i0 + 2];

                Assert.Less((int)a, maxIndex, "Index is outside the vertex budget.");
                Assert.Less((int)b, maxIndex, "Index is outside the vertex budget.");
                Assert.Less((int)c, maxIndex, "Index is outside the vertex budget.");
                Assert.AreNotEqual(a, b, "A triangle references the same vertex twice.");
                Assert.AreNotEqual(b, c, "A triangle references the same vertex twice.");

                Vector3 pa = vertices[a];
                Vector3 pb = vertices[b];
                Vector3 pc = vertices[c];
                float area = 0.5f * Vector3.Cross(pb - pa, pc - pa).magnitude;
                if (area > 1e-6f)
                {
                    nonDegenerate++;
                }
                sampled++;
            }

            // Seam vertices are no longer clustered: a transition band welds them to the coarse
            // cell, so a collapsed triangle can only come from a genuinely flat quad.
            int degenerate = sampled - nonDegenerate;
            Debug.Log($"[VoxelPlanetEngine] DC triangles: {sampled} sampled, {nonDegenerate} with area, " +
                      $"{degenerate} degenerate at seams ({100f * degenerate / Mathf.Max(1, sampled):0.0}%).");
            Assert.Greater(sampled, 0);
            Assert.GreaterOrEqual(nonDegenerate, (int)(sampled * 0.9f),
                "Only seam triangles may collapse; the rest of the surface must keep its area.");
        }
    }
}
