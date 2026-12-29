using System;
using UnityEngine;

namespace VoxelPlanetEngine.Mesh
{
    /// <summary>
    /// Budget and look of the Stage 3 Dual Contouring mesh. One thread group meshes one
    /// visible leaf (4x4x4 cells), so every capacity below is a function of
    /// <see cref="MaxLeaves"/>.
    /// </summary>
    [Serializable]
    public sealed class OctreeMeshSettings
    {
        [Header("Budget")]
        [Tooltip("Visible leaves meshed per rebuild. One group per leaf: this is the dispatch size.")]
        [Range(256, 65535)]
        public int MaxLeaves = 98304;

        [Tooltip("Upper bound of quads a single leaf may emit; sizes the index buffer. A leaf now also " +
                 "emits the quads on its faces, so the worst case is 3 quads per cell.")]
        [Range(8, 192)]
        public int MaxQuadsPerLeaf = 64;

        [Tooltip("Minimum frames between rebuilds while the octree keeps changing. The mesher samples the " +
                 "density field per leaf, so rebuilding every frame is wasted work while flying.")]
        [Range(0, 120)]
        public int MinFramesBetweenRebuilds = 10;

        [Header("Look")]
        public Vector3 SunDirection = new Vector3(-0.35f, 0.72f, 0.6f);
        public Color SunColor = new Color(1.05f, 1f, 0.92f);
        public Color AmbientTop = new Color(0.30f, 0.38f, 0.50f);
        public Color AmbientBottom = new Color(0.09f, 0.10f, 0.12f);
        public Color GrassColor = new Color(0.22f, 0.28f, 0.17f);
        public Color RockColor = new Color(0.34f, 0.32f, 0.30f);
        public Color SnowColor = new Color(0.84f, 0.87f, 0.92f);

        [Tooltip("Height above the reference radius where snow starts, metres.")]
        [Min(1f)]
        public float SnowLine = 1400f;

        /// <summary>Cells per leaf edge (mirrors CELLS in DualContouring.compute).</summary>
        public const int CellsPerLeaf = 4;

        /// <summary>
        /// Cell slots a leaf meshes: the 4x4x4 owned cells plus the one-cell halo on the negative
        /// sides that the face quads reach into (mirrors CELL_COUNT in DualContouring.compute).
        /// </summary>
        public const int GridCellsPerLeaf = CellsPerLeaf + 1;

        /// <summary>Vertices a leaf can produce (mirrors CELL_COUNT in DualContouring.compute).</summary>
        public const int VerticesPerLeaf = GridCellsPerLeaf * GridCellsPerLeaf * GridCellsPerLeaf;

        public int VertexCapacity => MaxLeaves * VerticesPerLeaf;

        /// <summary>
        /// Vertex slot of a cell inside a leaf. Cell coordinates run -1..CELLS-1 (the -1 layer is the
        /// halo the face quads reach into); slot 0 is the corner cell (-1,-1,-1).
        /// </summary>
        public static int VertexSlotOfCell(int x, int y, int z) =>
            (x + 1) + GridCellsPerLeaf * ((y + 1) + GridCellsPerLeaf * (z + 1));

        /// <summary>Inverse of <see cref="VertexSlotOfCell"/>: cell coordinates of a vertex slot.</summary>
        public static Vector3Int CellOfVertexSlot(int slot)
        {
            int x = slot % GridCellsPerLeaf;
            int y = (slot / GridCellsPerLeaf) % GridCellsPerLeaf;
            int z = slot / (GridCellsPerLeaf * GridCellsPerLeaf);
            return new Vector3Int(x - 1, y - 1, z - 1);
        }

        public int IndexCapacity => MaxLeaves * MaxQuadsPerLeaf * 6;

        public void Clamp()
        {
            MaxLeaves = Mathf.Clamp(MaxLeaves, 256, 262143);
            MaxQuadsPerLeaf = Mathf.Clamp(MaxQuadsPerLeaf, 8, 192);
            MinFramesBetweenRebuilds = Mathf.Clamp(MinFramesBetweenRebuilds, 0, 120);
            SnowLine = Mathf.Max(SnowLine, 1f);
            if (SunDirection.sqrMagnitude < 1e-6f)
            {
                SunDirection = new Vector3(-0.35f, 0.72f, 0.6f);
            }
            SunDirection = SunDirection.normalized;
        }
    }
}
