using System;
using UnityEngine;

namespace VoxelPlanetEngine.Octree
{
    /// <summary>
    /// Settings of the GPU sparse octree. All limits are enforced at initialisation, so
    /// the GPU never receives a capacity it cannot host or a depth it cannot represent.
    /// </summary>
    [Serializable]
    public sealed class OctreeSettings
    {
        [Header("Storage")]
        [Tooltip("Node slots in the linear GPU buffer. Each node costs 64 bytes plus 32 bytes of child indices. " +
                 "A 50 km planet whose surface is refined to the editable voxel size needs hundreds of " +
                 "thousands of nodes; the pool is sized so the surface never runs out (which shows up as holes).")]
        [Range(512, 4194304)]
        public int Capacity = 524288;

        [Tooltip("Hard cap on subdivision depth. 0 = derive the depth from VoxelResolution " +
                 "(depth = log2(rootSize / voxelResolution)).")]
        [Range(0, 20)]
        public int MaxDepth;

        [Header("Resolution policy")]
        [Tooltip("Finest leaf edge that must stay editable, metres. A drill that carves 0.5 m holes " +
                 "needs 0.5 here; 0 = use the planet VoxelSize.")]
        [Min(0f)]
        public float VoxelResolution = 0.5f;

        [Tooltip("Interaction radius around the camera, metres: inside it the cell is exactly the editable " +
                 "voxel size (drill reach), and every doubling of the distance doubles the cell. " +
                 "Large values cost memory quadratically (one detail ring per level).")]
        [Min(0f)]
        public float DetailRadius = 6f;

        [Tooltip("When the planet's projected radius falls below this many pixels the whole planet " +
                 "collapses to a single leaf (one coarse LOD, no subdivision).")]
        [Range(0f, 2000f)]
        public float CollapseScreenPixels = 40f;

        [Header("Meshing budget")]
        [Tooltip("Visible leaves that are compacted for the mesher per rebuild. One thread group meshes " +
                 "one leaf, so this is also the dispatch size (max 65535). Slots are filled finest " +
                 "first, so the budget always covers the near surface before the far shell.")]
        [Range(256, 65535)]
        public int MaxVisibleLeaves = 98304;

        [Header("LOD")]
        [Tooltip("Screen-space error budget in pixels: a node is subdivided while its projected size exceeds this.")]
        [Range(0.5f, 64f)]
        public float ScreenSpaceErrorPixels = 6f;

        [Tooltip("Extra levels of dead band so the tree does not flip between two LODs at the threshold.")]
        [Range(0, 2)]
        public int HysteresisLevels = 1;

        [Tooltip("Refinement/balance iterations per update. Each iteration adds at most one level; the tree converges over updates.")]
        [Range(1, 8)]
        public int BalanceIterations = 4;

        [Tooltip("Stage 4: enforce true 2:1 balance over face neighbours, so a seam never has to bridge " +
                 "more than one LOD level. Cheap: only the real neighbour shell gets refined.")]
        public bool EnforceTwoToOne = true;

        [Tooltip("Legacy restricted sibling-subtree balance. Off: it over-refines whole subtrees next to a " +
                 "deep region (huge memory cost) and is superseded by the face-neighbour 2:1 above.")]
        public bool EnforceRestrictedBalance;

        [Header("Planet shell")]
        [Tooltip("Extra margin beyond the highest possible elevation, metres.")]
        [Min(0f)]
        public float ShellMargin = 1500f;

        [Tooltip("Depth below sea level that still has to be refined (caves, overhangs), metres.")]
        [Min(0f)]
        public float ShellDepth = 2000f;

        [Tooltip("Root cube padding around the planet, as a multiplier of the outer radius.")]
        [Range(1f, 2f)]
        public float RootPadding = 1.12f;

        [Header("Update policy")]
        [Tooltip("Camera movement (as a fraction of the root size) that triggers a tree update.")]
        [Range(0.00001f, 0.05f)]
        public float UpdateMovementThreshold = 0.0002f;

        [Tooltip("Camera rotation in degrees that triggers a tree update.")]
        [Range(0.1f, 45f)]
        public float UpdateRotationThreshold = 2f;

        [Tooltip("Forces an update at least this often, even for a static camera (lets the balance converge).")]
        [Range(1, 300)]
        public int MaxFramesBetweenUpdates = 4;

        [Tooltip("Subdivision levels an ordinary update walks when the tree is already converged. " +
                 "A full root-to-leaf walk runs only after a reset; the rest of the detail arrives over " +
                 "the next updates, which is far cheaper than one update per frame doing all levels.")]
        [Range(1, 24)]
        public int SteadyStateIterations = 4;

        public void Clamp()
        {
            Capacity = Mathf.Clamp(Capacity, 512, 4194304);
            MaxDepth = Mathf.Clamp(MaxDepth, 0, 20);
            VoxelResolution = Mathf.Max(VoxelResolution, 0f);
            DetailRadius = Mathf.Max(DetailRadius, 0f);
            CollapseScreenPixels = Mathf.Max(CollapseScreenPixels, 0f);
            MaxVisibleLeaves = Mathf.Clamp(MaxVisibleLeaves, 256, 262143);
            ScreenSpaceErrorPixels = Mathf.Clamp(ScreenSpaceErrorPixels, 0.5f, 64f);
            HysteresisLevels = Mathf.Clamp(HysteresisLevels, 0, 2);
            BalanceIterations = Mathf.Clamp(BalanceIterations, 1, 8);
            ShellMargin = Mathf.Max(ShellMargin, 0f);
            ShellDepth = Mathf.Max(ShellDepth, 0f);
            RootPadding = Mathf.Clamp(RootPadding, 1f, 2f);
            UpdateMovementThreshold = Mathf.Clamp(UpdateMovementThreshold, 0.00001f, 0.05f);
            UpdateRotationThreshold = Mathf.Clamp(UpdateRotationThreshold, 0.1f, 45f);
            MaxFramesBetweenUpdates = Mathf.Clamp(MaxFramesBetweenUpdates, 1, 300);
            SteadyStateIterations = Mathf.Clamp(SteadyStateIterations, 1, 24);
        }

        /// <summary>Deepest leaf size in metres for a given root size and depth.</summary>
        public static float LeafSizeFor(float rootSize, int depth) => rootSize / (1 << Mathf.Max(depth, 0));

        /// <summary>
        /// The resolution ladder used by the GPU LOD kernel (mirrored in Octree.compute):
        /// within <paramref name="detailRadius"/> of the camera the cell is the editable voxel size,
        /// then every doubling of the distance doubles the cell (0.5 -> 1 -> 2 -> 4 -> 8 ... m).
        /// Non power-of-two steps (5 m, 50 m) are not representable: an octree level is a halving,
        /// so a 5 m base would be needed to get 5 -> 10 -> 20.
        /// </summary>
        /// <summary>Ladder step: 0 next to the player, +1 per doubling of the distance.</summary>
        public static int LadderLevels(float distance, float detailRadius)
        {
            if (detailRadius <= 0f)
            {
                return 0;
            }
            float levels = Mathf.Floor(Mathf.Log(Mathf.Max(distance, 1f) / detailRadius, 2f));
            return Mathf.Max(Mathf.RoundToInt(levels), 0);
        }

        /// <summary>
        /// Octree depth for a distance: the depth that gives the editable voxel size at the player,
        /// minus one per ladder step. Mirrors the GPU LOD kernel exactly.
        /// </summary>
        public static int DepthForDistance(float rootSize, float distance, float voxelResolution,
            float detailRadius, int maxDepth)
        {
            // The ladder is physical (voxel size doubling with distance); the memory cap only trims
            // the finest levels, so a capped tree keeps its distance falloff.
            int finest = DeriveMaxDepth(rootSize, voxelResolution, 0);
            int cap = maxDepth > 0 ? Mathf.Clamp(maxDepth, 0, 20) : finest;
            int depth = Mathf.Clamp(finest - LadderLevels(distance, detailRadius), 0, finest);
            return Mathf.Min(depth, cap);
        }

        /// <summary>Leaf edge in metres the ladder asks for at that distance.</summary>
        public static float CellSizeForDistance(float rootSize, float distance, float voxelResolution,
            float detailRadius, int maxDepth)
        {
            int depth = DepthForDistance(rootSize, distance, voxelResolution, detailRadius, maxDepth);
            return LeafSizeFor(rootSize, depth);
        }

        /// <summary>
        /// Derives the tree depth from the editable resolution: a leaf must be able to represent a
        /// drill hole of <paramref name="voxelSize"/> metres, so the deepest level is the one whose
        /// leaf edge is that size. <paramref name="cap"/> limits the depth for memory reasons
        /// (0 = no cap beyond the [2, 20] clamp).
        /// </summary>
        public static int DeriveMaxDepth(float rootSize, float voxelSize, int cap)
        {
            int depth;
            if (voxelSize <= 0f || rootSize <= 0f)
            {
                depth = 8;
            }
            else
            {
                // ceil: the deepest leaf must be no larger than the drill size (0.5 m holes need <= 0.5 m).
                depth = Mathf.CeilToInt(Mathf.Log(rootSize / voxelSize, 2f));
            }
            if (cap > 0)
            {
                depth = Mathf.Min(depth, cap);
            }
            return Mathf.Clamp(depth, 2, 20);
        }
    }
}
