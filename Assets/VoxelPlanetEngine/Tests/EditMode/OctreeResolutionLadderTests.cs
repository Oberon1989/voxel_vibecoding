using NUnit.Framework;
using UnityEngine;
using VoxelPlanetEngine.Octree;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Resolution must follow distance: the editable voxel size next to the player (so a 0.5 m drill
    /// hole is representable), then one octree level coarser per doubling of the distance, down to a
    /// single coarse leaf far away.
    /// </summary>
    public sealed class OctreeResolutionLadderTests
    {
        const float RootSize = 123222f;   // 50 km demo planet root cube
        const float Voxel = 0.5f;         // drill hole size
        const float DetailRadius = 24f;   // interaction radius

        int Cap => OctreeSettings.DeriveMaxDepth(RootSize, Voxel, 0);   // 18

        [Test]
        public void DerivedDepth_MakesTheLeafNoLargerThanTheDrill()
        {
            int cap = Cap;
            Assert.AreEqual(18, cap);
            float leaf = OctreeSettings.LeafSizeFor(RootSize, cap);
            Assert.LessOrEqual(leaf, Voxel, "The finest leaf must not exceed the drill hole size.");
            Assert.Greater(leaf, Voxel * 0.25f, "The finest leaf must not be needlessly smaller either.");
        }

        [Test]
        public void NearThePlayer_TheCellIsTheDrillVoxel()
        {
            float near = OctreeSettings.CellSizeForDistance(RootSize, 5f, Voxel, DetailRadius, 0);
            float inRange = OctreeSettings.CellSizeForDistance(RootSize, DetailRadius, Voxel, DetailRadius, 0);
            Assert.AreEqual(OctreeSettings.LeafSizeFor(RootSize, Cap), near, 1e-3f);
            Assert.LessOrEqual(near, Voxel);
            Assert.AreEqual(near, inRange, 1e-3f, "Inside the interaction radius the cell must stay fine.");
        }

        [Test]
        public void EveryDoublingOfDistance_DoublesTheCell()
        {
            float distance = DetailRadius;
            float previous = OctreeSettings.CellSizeForDistance(RootSize, distance, Voxel, DetailRadius, 0);
            float[] expected = { 1f, 2f, 4f, 8f };
            for (int i = 0; i < expected.Length; i++)
            {
                distance *= 2f;
                float cell = OctreeSettings.CellSizeForDistance(RootSize, distance, Voxel, DetailRadius, 0);
                Assert.AreEqual(previous * 2f, cell, previous * 1e-3f,
                    $"At {distance:F0} m the cell must double from {previous:F2} m.");
                previous = cell;
            }
        }

        [Test]
        public void DepthFallsByOnePerDoubling_UntilTheRoot()
        {
            Assert.AreEqual(Cap, OctreeSettings.DepthForDistance(RootSize, DetailRadius, Voxel, DetailRadius, 0));
            Assert.AreEqual(Cap - 1, OctreeSettings.DepthForDistance(RootSize, DetailRadius * 2f, Voxel, DetailRadius, 0));
            Assert.AreEqual(Cap - 2, OctreeSettings.DepthForDistance(RootSize, DetailRadius * 4f, Voxel, DetailRadius, 0));
            Assert.AreEqual(0, OctreeSettings.DepthForDistance(RootSize, 1e9f, Voxel, DetailRadius, 0),
                "Far beyond the planet the whole planet is a single leaf.");
        }

        [Test]
        public void LadderIsMonotonic_DetailNeverIncreasesWithDistance()
        {
            int previous = Cap + 1;
            for (float distance = 1f; distance < 5e7f; distance *= 1.35f)
            {
                int depth = OctreeSettings.DepthForDistance(RootSize, distance, Voxel, DetailRadius, 0);
                Assert.LessOrEqual(depth, previous, $"Detail grew with distance at {distance:F0} m.");
                previous = depth;
            }
            Assert.AreEqual(0, previous);
        }

        [Test]
        public void MemoryCapLowersDetailWithoutBreakingTheLadder()
        {
            // A depth cap is the memory lever: the finest levels are dropped, but the ladder keeps
            // stepping down with distance (it is physical, not relative to the cap).
            Assert.AreEqual(8, OctreeSettings.DepthForDistance(RootSize, 10f, Voxel, DetailRadius, 8));
            Assert.AreEqual(8, OctreeSettings.DepthForDistance(RootSize, 1e3f, Voxel, DetailRadius, 8));
            int far = OctreeSettings.DepthForDistance(RootSize, DetailRadius * 2048f, Voxel, DetailRadius, 8);
            Assert.Less(far, 8, "Beyond the capped cell size the ladder must coarsen again.");
            // The root is reached at detailRadius * 2^finestDepth (24 m * 2^18 = 6300 km), i.e. far
            // beyond the planet itself.
            Assert.AreEqual(0, OctreeSettings.DepthForDistance(RootSize, 1e8f, Voxel, DetailRadius, 8));
        }
    }
}
