using NUnit.Framework;
using UnityEngine;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// The octree depth is not an arbitrary slider: it is derived from the editable voxel
    /// resolution, so the deepest leaf can represent a drill hole of that size. These tests
    /// pin that policy down without touching the GPU.
    /// </summary>
    public sealed class OctreeResolutionTests
    {
        // Root cube of the 50 km demo planet (radius + amplitudes, padded), metres.
        const float DemoRootSize = 123222f;

        [Test]
        public void DerivedDepth_ReachesTheDrillResolution()
        {
            // 0.5 m drill: rootSize / 2^depth must be ~0.5 m.
            int depth = OctreeSettings.DeriveMaxDepth(DemoRootSize, 0.5f, 0);
            Assert.AreEqual(18, depth, "log2(123222 / 0.5) = 17.91, rounded up so the leaf is <= 0.5 m.");

            float leaf = OctreeSettings.LeafSizeFor(DemoRootSize, depth);
            Assert.LessOrEqual(leaf, 0.5f * 2f, "The deepest leaf must be within a factor of two of the drill size.");
            Assert.Greater(leaf, 0.25f);
        }

        [Test]
        public void DerivedDepth_RespectsTheCap()
        {
            Assert.AreEqual(6, OctreeSettings.DeriveMaxDepth(DemoRootSize, 0.5f, 6));
            Assert.AreEqual(18, OctreeSettings.DeriveMaxDepth(DemoRootSize, 0.5f, 0));
            Assert.AreEqual(20, OctreeSettings.DeriveMaxDepth(DemoRootSize, 0.00001f, 0));
        }

        [Test]
        public void DerivedDepth_IsClampedIntoTheSaneRange()
        {
            // Voxel larger than the whole tree, or no voxel size at all.
            Assert.AreEqual(2, OctreeSettings.DeriveMaxDepth(DemoRootSize, 1e9f, 0));
            Assert.AreEqual(8, OctreeSettings.DeriveMaxDepth(DemoRootSize, 0f, 0));
            Assert.AreEqual(8, OctreeSettings.DeriveMaxDepth(0f, 0.5f, 0));
        }

        [Test]
        public void LeafSize_HalvesPerLevel()
        {
            float previous = float.MaxValue;
            for (int depth = 0; depth <= 12; depth++)
            {
                float size = OctreeSettings.LeafSizeFor(DemoRootSize, depth);
                Assert.Less(size, previous, "Each level must halve the leaf size.");
                previous = size;
            }
            Assert.AreEqual(DemoRootSize / 4096f, OctreeSettings.LeafSizeFor(DemoRootSize, 12), 1e-2f);
        }

        [Test]
        public void Settings_ClampKeepsTheResolutionPolicyValid()
        {
            var settings = new OctreeSettings
            {
                MaxDepth = 99,
                VoxelResolution = -5f,
                DetailRadius = -1f,
                CollapseScreenPixels = -1f,
                UpdateMovementThreshold = 0f,
                MaxFramesBetweenUpdates = 0
            };

            settings.Clamp();

            Assert.AreEqual(20, settings.MaxDepth, "The depth cap must stay inside [0, 20].");
            Assert.AreEqual(0f, settings.VoxelResolution);
            Assert.AreEqual(0f, settings.DetailRadius);
            Assert.AreEqual(0f, settings.CollapseScreenPixels);
            Assert.Greater(settings.UpdateMovementThreshold, 0f);
            Assert.GreaterOrEqual(settings.MaxFramesBetweenUpdates, 1);
        }
    }
}
