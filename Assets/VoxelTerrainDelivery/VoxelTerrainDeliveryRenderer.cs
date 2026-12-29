using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelTerrainDelivery
{
    /// <summary>
    /// Dispatches the GPU terrain build once and renders the resulting indirect mesh.
    /// CPU work is limited to resource setup, dispatch scheduling, and issuing the draw.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VoxelTerrainDeliveryRenderer : MonoBehaviour
    {
        public const int TotalCellSlots = 110592; // 98304 fine + 12288 coarse
        public const int FineEdgeCandidates = 3 * 33 * 49 * 65;
        public const int CoarseEdgeCandidates = 3 * 17 * 25 * 33;
        public const int EdgeCandidates = FineEdgeCandidates + CoarseEdgeCandidates;
        public const int EdgeBlocks = (EdgeCandidates + 255) / 256;
        public const int IndexCapacity = EdgeCandidates * 6;

        [Header("GPU sources")]
        public ComputeShader computeShader;
        public Shader renderShader;

        [Header("Lighting")]
        public Vector3 sunDirection = new Vector3(0.35f, 0.85f, -0.4f);
        public Color sunColor = new Color(1.0f, 0.96f, 0.88f, 1.0f);
        public Color ambient = new Color(0.20f, 0.24f, 0.30f, 1.0f);
        [Range(0f, 1f)] public float lodTint = 0f;

        private GraphicsBuffer positions;
        private GraphicsBuffer normals;
        private GraphicsBuffer indices;
        private GraphicsBuffer edgeCounts;
        private GraphicsBuffer edgeTriangles;
        private GraphicsBuffer blockSums;
        private GraphicsBuffer blockOffsets;
        private GraphicsBuffer counters;
        private GraphicsBuffer indirectArgs;
        private Material material;
        private MaterialPropertyBlock properties;
        private bool built;
        private int kernelCells;
        private int kernelFine;
        private int kernelCoarse;
        private int kernelBlockReduce;
        private int kernelScanBlocks;
        private int kernelScatter;
        private int kernelArgs;

        public bool IsBuilt => built;
        public GraphicsBuffer PositionBuffer => positions;
        public GraphicsBuffer NormalBuffer => normals;
        public GraphicsBuffer IndexBuffer => indices;
        public GraphicsBuffer CounterBuffer => counters;
        public GraphicsBuffer IndirectArgsBuffer => indirectArgs;
        public ComputeShader ComputeShader => computeShader;

        private static readonly int PositionsId = Shader.PropertyToID("_VertexPositions");
        private static readonly int NormalsId = Shader.PropertyToID("_VertexNormals");
        private static readonly int IndicesId = Shader.PropertyToID("_Indices");
        private static readonly int SunDirectionId = Shader.PropertyToID("_SunDirection");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int AmbientId = Shader.PropertyToID("_Ambient");
        private static readonly int LodTintId = Shader.PropertyToID("_LodTint");

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnEnable()
        {
            if (!built) EnsureBuilt();
        }

        private void OnDisable()
        {
            ReleaseResources();
        }

        private void OnDestroy()
        {
            ReleaseResources();
        }

        private void LateUpdate()
        {
            DrawTerrain();
        }

        public void EnsureBuilt()
        {
            if (built) return;
            if (computeShader == null)
            {
                Debug.LogError("[VoxelTerrainDelivery] ComputeShader is not assigned.");
                return;
            }
            if (renderShader == null)
            {
                Debug.LogError("[VoxelTerrainDelivery] Render shader is not assigned.");
                return;
            }

            kernelCells = computeShader.FindKernel("CSBuildCells");
            kernelFine = computeShader.FindKernel("CSBuildFineEdges");
            kernelCoarse = computeShader.FindKernel("CSBuildCoarseEdges");
            kernelBlockReduce = computeShader.FindKernel("CSBlockReduce");
            kernelScanBlocks = computeShader.FindKernel("CSScanBlocks");
            kernelScatter = computeShader.FindKernel("CSScatterEdges");
            kernelArgs = computeShader.FindKernel("CSBuildIndirectArgs");

            positions = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalCellSlots, 16);
            normals = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalCellSlots, 16);
            indices = new GraphicsBuffer(GraphicsBuffer.Target.Structured, IndexCapacity, 4);
            edgeCounts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeCandidates, 4);
            edgeTriangles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeCandidates * 6, 4);
            blockSums = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeBlocks, 4);
            blockOffsets = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeBlocks, 4);
            counters = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 2, 4);
            indirectArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawArgs.size);

            material = new Material(renderShader) { name = "VoxelTerrainDelivery_GpuMaterial", enableInstancing = true };
            properties = new MaterialPropertyBlock();
            built = true;

            Rebuild();
        }

        /// <summary>Re-runs the complete GPU topology build. CPU never reads or builds topology here.</summary>
        public void Rebuild()
        {
            if (!built) return;

            counters.SetData(new uint[] { 0u, 0u });

            computeShader.SetBuffer(kernelCells, "VertexPositions", positions);
            computeShader.SetBuffer(kernelCells, "VertexNormals", normals);
            computeShader.SetBuffer(kernelFine, "EdgeCounts", edgeCounts);
            computeShader.SetBuffer(kernelFine, "EdgeTriangles", edgeTriangles);
            computeShader.SetBuffer(kernelCoarse, "EdgeCounts", edgeCounts);
            computeShader.SetBuffer(kernelCoarse, "EdgeTriangles", edgeTriangles);
            computeShader.SetBuffer(kernelBlockReduce, "EdgeCounts", edgeCounts);
            computeShader.SetBuffer(kernelBlockReduce, "BlockSums", blockSums);
            computeShader.SetBuffer(kernelScanBlocks, "BlockSums", blockSums);
            computeShader.SetBuffer(kernelScanBlocks, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelScanBlocks, "Counters", counters);
            computeShader.SetBuffer(kernelScatter, "EdgeCounts", edgeCounts);
            computeShader.SetBuffer(kernelScatter, "EdgeTriangles", edgeTriangles);
            computeShader.SetBuffer(kernelScatter, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelScatter, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelArgs, "Counters", counters);
            computeShader.SetBuffer(kernelArgs, "IndirectArgs", indirectArgs);

            computeShader.Dispatch(kernelCells, (TotalCellSlots + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelFine, (FineEdgeCandidates + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelCoarse, (CoarseEdgeCandidates + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelBlockReduce, (EdgeBlocks + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelScanBlocks, 1, 1, 1);
            computeShader.Dispatch(kernelScatter, EdgeBlocks, 1, 1);
            computeShader.Dispatch(kernelArgs, 1, 1, 1);
        }

        public void DrawTerrain()
        {
            if (!built || material == null) return;

            properties.Clear();
            properties.SetBuffer(PositionsId, positions);
            properties.SetBuffer(NormalsId, normals);
            properties.SetBuffer(IndicesId, indices);
            properties.SetVector(SunDirectionId, sunDirection.normalized);
            properties.SetColor(SunColorId, sunColor);
            properties.SetColor(AmbientId, ambient);
            properties.SetFloat(LodTintId, lodTint);

            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(new Vector3(0f, 25f, 0f), new Vector3(24f, 16f, 20f)),
                matProps = properties,
                layer = gameObject.layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };
            Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, indirectArgs, 1, 0);
        }

        private void ReleaseResources()
        {
            built = false;
            if (positions != null) { positions.Release(); positions = null; }
            if (normals != null) { normals.Release(); normals = null; }
            if (indices != null) { indices.Release(); indices = null; }
            if (edgeCounts != null) { edgeCounts.Release(); edgeCounts = null; }
            if (edgeTriangles != null) { edgeTriangles.Release(); edgeTriangles = null; }
            if (blockSums != null) { blockSums.Release(); blockSums = null; }
            if (blockOffsets != null) { blockOffsets.Release(); blockOffsets = null; }
            if (counters != null) { counters.Release(); counters = null; }
            if (indirectArgs != null) { indirectArgs.Release(); indirectArgs = null; }
            if (material != null)
            {
                if (Application.isPlaying) Destroy(material);
                else DestroyImmediate(material);
                material = null;
            }
            properties = null;
        }
    }
}
