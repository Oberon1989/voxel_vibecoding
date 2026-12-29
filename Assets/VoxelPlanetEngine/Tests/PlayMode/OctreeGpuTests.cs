using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Stage 2 acceptance tests for the GPU sparse octree. Every structural property is
    /// verified against the buffers the GPU actually produced: node sizes match their
    /// depth, parent/child links are symmetric, no slot is leaked or reused twice, the
    /// restricted 2:1 balance holds, LOD follows the camera and frustum culling works.
    /// </summary>
    public sealed class OctreeGpuTests
    {
        const int Capacity = 262144;
        // The CPU tests pin the resolution ladder itself; here the depth cap keeps the tree
        // inside the 262144-slot pool while still exercising every LOD boundary.
        const int MaxDepth = 5;
        const int UpdatesToConverge = 10;

        GameObject _planetObject;
        GameObject _cameraObject;
        VoxelPlanetManager _manager;
        OctreeManager _octree;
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

            _planetObject = new GameObject("Voxel Planet (octree test)");
            _manager = _planetObject.AddComponent<VoxelPlanetManager>();
            _manager.Settings.SampleResolution = 8;
            _manager.RequestRegenerate();

            _cameraObject = new GameObject("Octree Test Camera");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.fieldOfView = 60f;
            _camera.nearClipPlane = 1f;

            yield return null;
            yield return null;

            _octree = _planetObject.AddComponent<OctreeManager>();
            _octree.Settings.Capacity = Capacity;
            _octree.Settings.MaxDepth = MaxDepth;
            _octree.Settings.ScreenSpaceErrorPixels = 6f;
            _octree.Settings.BalanceIterations = 4;
            _octree.Settings.HysteresisLevels = 1;

            Assert.IsTrue(_manager.Planet.IsValid, "Planet generation failed: " + _manager.InitializationError);
            Assert.IsTrue(_octree.EnsureInitialized(), "Octree initialisation failed: " + _octree.Failure);

            _camera.farClipPlane = Mathf.Max(10000f, Radius * 20f);
            PlaceCamera(Radius * 5f);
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
            _camera.farClipPlane = Mathf.Max(10000f, distanceFromCenter * 4f);
        }

        void LookAway()
        {
            Vector3 center = PlanetCoordinates.ToVector3(_manager.Planet.Center);
            Vector3 away = (_camera.transform.position - center).normalized;
            _camera.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }

        IEnumerator RunUpdates(int count)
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

        IEnumerator ReadNodes(Action<OctreeNodeGPU[]> sink)
        {
            OctreeNodeGPU[] result = null;
            bool done = false;
            Assert.IsTrue(_octree.RequestNodesReadback(nodes =>
            {
                result = nodes;
                done = true;
            }), "Node readback could not be started.");
            yield return WaitUntil(() => done, "node readback");
            sink(result);
        }

        IEnumerator ReadChildren(Action<uint[]> sink)
        {
            uint[] result = null;
            bool done = false;
            Assert.IsTrue(_octree.RequestChildrenReadback(children =>
            {
                result = children;
                done = true;
            }), "Child readback could not be started.");
            yield return WaitUntil(() => done, "child readback");
            sink(result);
        }

        IEnumerator ReadCounters(Action<OctreeCounters> sink)
        {
            OctreeCounters result = default;
            bool done = false;
            Assert.IsTrue(_octree.RequestCountersReadback(counters =>
            {
                result = counters;
                done = true;
            }), "Counter readback could not be started.");
            yield return WaitUntil(() => done, "counter readback");
            sink(result);
        }

        struct Traversal
        {
            public int Nodes;
            public int Leaves;
            public int Internal;
            public int MaxLeafDepth;
            public int MinLeafDepth;
        }

        /// <summary>
        /// Walks the tree from the root through the child index buffer, asserting every
        /// invariant that does not need neighbour queries.
        /// </summary>
        Traversal Walk(OctreeNodeGPU[] nodes, uint[] children)
        {
            var traversal = new Traversal { MinLeafDepth = int.MaxValue };
            var visited = new bool[nodes.Length];
            var stack = new Stack<int>(256);
            stack.Push(0);
            visited[0] = true;

            while (stack.Count > 0)
            {
                int index = stack.Pop();
                OctreeNodeGPU node = nodes[index];
                traversal.Nodes++;

                float expectedSize = _octree.RootSize / (1 << node.Depth);
                Assert.AreEqual(expectedSize, node.Size, expectedSize * 1e-3f,
                    $"Node {index} at depth {node.Depth} has size {node.Size}, expected {expectedSize}.");

                if (node.IsLeaf)
                {
                    traversal.Leaves++;
                    traversal.MaxLeafDepth = Mathf.Max(traversal.MaxLeafDepth, node.Depth);
                    traversal.MinLeafDepth = Mathf.Min(traversal.MinLeafDepth, node.Depth);
                    continue;
                }

                traversal.Internal++;
                Assert.GreaterOrEqual(node.FirstChildSlot, 0, $"Internal node {index} has no child slot.");
                Assert.LessOrEqual(node.FirstChildSlot + 7, children.Length - 1,
                    $"Internal node {index} points outside the child index buffer.");

                for (int k = 0; k < 8; k++)
                {
                    int child = (int)children[node.FirstChildSlot + k];
                    Assert.Greater(child, 0, $"Node {index} child {k} points at the root.");
                    Assert.Less(child, nodes.Length, $"Node {index} child {k} is out of range.");
                    Assert.IsFalse(visited[child], $"Node {child} is reached twice: cycle or duplicate child.");
                    visited[child] = true;

                    OctreeNodeGPU childNode = nodes[child];
                    Assert.AreEqual(index, childNode.Meta.X, $"Child {child} does not point back at {index}.");
                    Assert.AreEqual(node.Depth + 1, childNode.Depth, $"Child {child} has the wrong depth.");
                    Assert.AreEqual(node.Size * 0.5f, childNode.Size, node.Size * 1e-3f,
                        $"Child {child} is not half the parent size.");
                    Assert.GreaterOrEqual(childNode.SubtreeMaxDepth, childNode.Depth,
                        $"Child {child} reports a subtree shallower than itself.");

                    stack.Push(child);
                }
            }

            return traversal;
        }

        [UnityTest]
        public IEnumerator Octree_StartsWithSingleRootAndFullFreeList()
        {
            OctreeCounters counters = default;
            yield return ReadCounters(c => counters = c);
            Assert.AreEqual(1, counters.AllocatedNodes, "A fresh octree must contain only the root.");
            Assert.AreEqual(Capacity - 1, counters.FreeNodes, "Every other slot must be free.");
            Assert.AreEqual(0, counters.AllocationFailures);

            OctreeNodeGPU[] nodes = null;
            yield return ReadNodes(n => nodes = n);
            Assert.AreEqual(Capacity, nodes.Length);
            Assert.IsTrue(nodes[0].IsLeaf, "The root must be a leaf before refinement.");
            Assert.AreEqual(0, nodes[0].Depth);
            Assert.AreEqual(_octree.RootSize, nodes[0].Size, 1f);
            Assert.AreEqual(-1, nodes[0].Meta.X, "The root must have no parent.");
        }

        [UnityTest]
        public IEnumerator Octree_BuildsConsistentTreeWithoutLeaks()
        {
            PlaceCamera(Radius * 5f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeNodeGPU[] nodes = null;
            uint[] children = null;
            yield return ReadNodes(n => nodes = n);
            yield return ReadChildren(c => children = c);

            Traversal traversal = Walk(nodes, children);

            OctreeCounters counters = default;
            yield return ReadCounters(c => counters = c);

            Assert.Greater(traversal.Leaves, 1, "The tree never subdivided.");
            Assert.Greater(traversal.Internal, 0, "Expected internal nodes after refinement.");
            Assert.AreEqual(counters.AllocatedNodes, traversal.Nodes,
                "Allocated slots and reachable nodes differ: a subtree was lost or a slot leaked.");
            Assert.AreEqual(0, counters.AllocationFailures, "The GPU ran out of node slots.");
            Assert.AreEqual(Capacity, counters.FreeNodes + traversal.Nodes, "Free list accounting is broken.");

            Debug.Log($"[VoxelPlanetEngine] Octree: {traversal.Nodes} nodes ({traversal.Internal} internal, " +
                      $"{traversal.Leaves} leaves), depth {traversal.MinLeafDepth}..{traversal.MaxLeafDepth}.");
        }

        [UnityTest]
        public IEnumerator Octree_ReleasesNodesWhenTheCameraLeaves()
        {
            PlaceCamera(Radius * 1.2f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeCounters near = default;
            yield return ReadCounters(c => near = c);

            PlaceCamera(Radius * 5f);
            yield return RunUpdates(UpdatesToConverge + 4);

            OctreeCounters far = default;
            yield return ReadCounters(c => far = c);

            OctreeNodeGPU[] nodes = null;
            uint[] children = null;
            yield return ReadNodes(n => nodes = n);
            yield return ReadChildren(c => children = c);
            Traversal traversal = Walk(nodes, children);

            Debug.Log($"[VoxelPlanetEngine] Octree deallocation: {near.AllocatedNodes} nodes near the surface, " +
                      $"{far.AllocatedNodes} after flying away ({far.FreeNodes} free slots).");

            Assert.Greater(far.AllocatedNodes, 1, "The tree must keep its root.");
            Assert.Less(far.AllocatedNodes, near.AllocatedNodes,
                "Leaving the planet must merge the tree and give nodes back to the free list.");
            Assert.AreEqual(far.AllocatedNodes, traversal.Nodes, "Free list accounting broke after merging.");
            Assert.AreEqual(0, far.AllocationFailures);
        }

        [UnityTest]
        public IEnumerator Octree_RefinesTowardsTheCamera()
        {
            PlaceCamera(Radius * 6f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeNodeGPU[] nodesFar = null;
            uint[] childrenFar = null;
            yield return ReadNodes(n => nodesFar = n);
            yield return ReadChildren(c => childrenFar = c);
            Traversal far = Walk(nodesFar, childrenFar);

            PlaceCamera(Radius * 1.2f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeNodeGPU[] nodesNear = null;
            uint[] childrenNear = null;
            yield return ReadNodes(n => nodesNear = n);
            yield return ReadChildren(c => childrenNear = c);
            Traversal near = Walk(nodesNear, childrenNear);

            Debug.Log($"[VoxelPlanetEngine] Octree LOD: far {far.Nodes} nodes (max leaf depth {far.MaxLeafDepth}), " +
                      $"near {near.Nodes} nodes (max leaf depth {near.MaxLeafDepth}).");

            Assert.Greater(near.Nodes, far.Nodes,
                "Approaching the planet must refine the tree, not coarsen it.");
            Assert.GreaterOrEqual(near.MaxLeafDepth, far.MaxLeafDepth,
                "The camera close to the surface must reach at least the far LOD depth.");
            Assert.LessOrEqual(near.MaxLeafDepth, MaxDepth, "The tree exceeded the configured max depth.");
            Assert.AreEqual(MaxDepth, near.MaxLeafDepth,
                "Close to the surface the tree must reach the finest (voxel) resolution.");
            Assert.AreEqual(OctreeSettings.LeafSizeFor(_octree.RootSize, MaxDepth), _octree.LeafSize, 1e-2f,
                "The reported leaf size must match the derived depth.");
        }

        static int FindLeafAt(Vector3 p, OctreeNodeGPU[] nodes, uint[] children)
        {
            OctreeNodeGPU root = nodes[0];
            float half = root.Size * 0.5f;
            Vector3 d = p - root.Center;
            if (Mathf.Abs(d.x) > half * 1.001f || Mathf.Abs(d.y) > half * 1.001f || Mathf.Abs(d.z) > half * 1.001f)
            {
                return -1; // outside the tree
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

        [UnityTest]
        public IEnumerator Octree_EnforcesTrueTwoToOneBalance()
        {
            PlaceCamera(Radius * 1.2f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeNodeGPU[] nodes = null;
            uint[] children = null;
            yield return ReadNodes(n => nodes = n);
            yield return ReadChildren(c => children = c);

            int checkedFaces = 0;
            int violations = 0;
            int worstDifference = 0;
            int pendingRequirements = 0;
            int pendingDeeper = 0;

            for (int i = 0; i < nodes.Length; i++)
            {
                OctreeNodeGPU leaf = nodes[i];
                if (!leaf.IsLeaf || !leaf.IsAllocated || leaf.Depth == 0)
                {
                    continue;
                }

                if (leaf.BalanceRequirement > leaf.Depth)
                {
                    pendingRequirements++;
                    if (leaf.BalanceRequirement > leaf.Depth + 1)
                    {
                        pendingDeeper++;
                    }
                }

                float epsilon = Mathf.Max(leaf.Size * 0.01f, 0.001f);
                for (int f = 0; f < 6; f++)
                {
                    var dir = new Vector3(
                        f == 0 ? 1f : (f == 1 ? -1f : 0f),
                        f == 2 ? 1f : (f == 3 ? -1f : 0f),
                        f == 4 ? 1f : (f == 5 ? -1f : 0f));
                    Vector3 probe = leaf.Center + dir * (leaf.Size * 0.5f + epsilon);

                    int neighborIndex = FindLeafAt(probe, nodes, children);
                    if (neighborIndex < 0 || neighborIndex == i)
                    {
                        continue;
                    }

                    OctreeNodeGPU neighbor = nodes[neighborIndex];
                    if (!neighbor.IsLeaf)
                    {
                        continue;
                    }

                    int difference = Mathf.Abs(neighbor.Depth - leaf.Depth);
                    worstDifference = Mathf.Max(worstDifference, difference);
                    if (difference > 1)
                    {
                        violations++;
                    }
                    checkedFaces++;
                }
            }

            Debug.Log($"[VoxelPlanetEngine] 2:1 balance: {checkedFaces} faces checked, " +
                      $"worst level difference {worstDifference}, violations {violations}, " +
                      $"pending requirements {pendingRequirements} ({pendingDeeper} deeper than one level).");

            Assert.Greater(checkedFaces, 100, "Too few neighbouring faces were checked.");
            Assert.AreEqual(0, violations,
                "Face-adjacent leaves must never differ by more than one LOD level (2:1).");
        }

        [UnityTest]
        public IEnumerator Octree_CollapsesToASingleLeafWhenThePlanetIsTiny()
        {
            PlaceCamera(Radius * 1.2f);
            yield return RunUpdates(UpdatesToConverge);

            OctreeCounters near = default;
            yield return ReadCounters(c => near = c);
            Assert.Greater(near.AllocatedNodes, 1, "The tree never refined near the surface.");

            // Far beyond the collapse distance: the planet is a few dozen pixels wide, so one
            // coarse leaf is all it should cost.
            PlaceCamera(Radius * 200f);
            yield return RunUpdates(4);

            OctreeCounters far = default;
            yield return ReadCounters(c => far = c);

            Debug.Log($"[VoxelPlanetEngine] Octree collapse: {near.AllocatedNodes} nodes near the surface, " +
                      $"{far.AllocatedNodes} node(s) with the planet far away.");

            Assert.AreEqual(1, far.AllocatedNodes,
                "A distant planet must collapse to the single root leaf, no subdivision at all.");
            Assert.AreEqual(1, far.VisibleLeaves, "The collapsed planet must still be drawn as one leaf.");
        }

        [UnityTest]
        public IEnumerator Octree_CullsLeavesOutsideTheFrustum()
        {
            PlaceCamera(Radius * 1.5f);
            yield return RunUpdates(6);

            OctreeCounters looking = default;
            yield return ReadCounters(c => looking = c);
            Assert.Greater(looking.VisibleLeaves, 0, "The planet was in view but no leaf survived culling.");

            LookAway();
            yield return RunUpdates(2);

            OctreeCounters away = default;
            yield return ReadCounters(c => away = c);

            // Not zero: at altitude the leaf budget coarsens the tree and a coarse leaf can
            // straddle a frustum plane, which keeps it visible on purpose (culling a box the
            // frustum cuts would punch a hole into it). Almost everything must still go.
            Assert.Less(away.VisibleLeaves, Mathf.Max(4, looking.VisibleLeaves / 5),
                "Leaves behind the camera were not culled (frustum planes are wrong in planet space).");

            Debug.Log($"[VoxelPlanetEngine] Octree culling: {looking.VisibleLeaves} leaves in view, " +
                      $"{away.VisibleLeaves} when looking away.");
        }
    }
}
