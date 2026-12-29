using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelTerrainDelivery.PlayableDemo
{
    public enum DemoRenderMode
    {
        Shaded = 0,
        Wireframe = 1,
        ShadedWireframe = 2,
        Normals = 3,
        LodColors = 4
    }

    /// <summary>
    /// Isolated playable-demo renderer. It dispatches the existing, unmodified
    /// VoxelTerrainGpu.compute topology kernels and adds runtime rendering modes
    /// (shaded, wireframe, shaded+wireframe, normals, LOD colors) plus a
    /// camera-attached flashlight for cave exploration.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayableDemoTerrainRenderer : MonoBehaviour
    {
        public const int TotalCellSlots = 110592;
        public const int FineEdgeCandidates = 3 * 33 * 49 * 65;
        public const int CoarseEdgeCandidates = 3 * 17 * 25 * 33;
        public const int EdgeCandidates = FineEdgeCandidates + CoarseEdgeCandidates;
        public const int EdgeBlocks = (EdgeCandidates + 255) / 256;
        public const int IndexCapacity = EdgeCandidates * 6;

        [Header("Existing GPU sources")]
        public ComputeShader computeShader;
        public Shader shadedShader;
        public Shader wireframeShader;
        public Shader depthShader;

        [Header("View and lighting")]
        public Camera viewCamera;
        public Vector3 sunDirection = new Vector3(0.35f, 0.85f, -0.4f);
        public Color sunColor = new Color(1.0f, 0.96f, 0.88f, 1.0f);
        public Color ambient = new Color(0.24f, 0.28f, 0.34f, 1.0f);

        [Header("Flashlight")]
        public bool flashlightOn = true;
        public Color flashlightColor = new Color(1.0f, 0.93f, 0.78f, 1.0f);
        public float flashlightRange = 16f;
        public float flashlightConeInner = 0.92f;
        public float flashlightConeOuter = 0.78f;
        public float flashlightIntensity = 4.0f;

        [Header("Wireframe")]
        public Color wireframeColor = new Color(0.72f, 0.94f, 1.0f, 0.95f);
        public float wireframeWidth = 1.05f;

        private GraphicsBuffer positions;
        private GraphicsBuffer normals;
        private GraphicsBuffer indices;
        private GraphicsBuffer edgeCounts;
        private GraphicsBuffer edgeTriangles;
        private GraphicsBuffer blockSums;
        private GraphicsBuffer blockOffsets;
        private GraphicsBuffer counters;
        private GraphicsBuffer indirectArgs;

        private Material shadedMaterial;
        private Material wireframeMaterial;
        private Material depthMaterial;
        private MaterialPropertyBlock shadedProps;
        private MaterialPropertyBlock wireProps;
        private MaterialPropertyBlock depthProps;

        private bool built;
        private DemoRenderMode currentMode = DemoRenderMode.Shaded;

        private int kernelCells;
        private int kernelFine;
        private int kernelCoarse;
        private int kernelBlockReduce;
        private int kernelScanBlocks;
        private int kernelScatter;
        private int kernelArgs;

        public bool IsBuilt => built;
        public DemoRenderMode CurrentMode => currentMode;
        public string CurrentModeName => GetModeName(currentMode);
        public bool FlashlightOn { get => flashlightOn; set => flashlightOn = value; }
        public GraphicsBuffer IndexBuffer => indices;
        public GraphicsBuffer CounterBuffer => counters;

        private static readonly int PositionsId = Shader.PropertyToID("_VertexPositions");
        private static readonly int NormalsId = Shader.PropertyToID("_VertexNormals");
        private static readonly int IndicesId = Shader.PropertyToID("_Indices");
        private static readonly int SunDirectionId = Shader.PropertyToID("_SunDirection");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int AmbientId = Shader.PropertyToID("_Ambient");
        private static readonly int RenderModeId = Shader.PropertyToID("_RenderMode");
        private static readonly int LineColorId = Shader.PropertyToID("_LineColor");
        private static readonly int EdgeWidthId = Shader.PropertyToID("_EdgeWidth");
        private static readonly int FlashlightOnId = Shader.PropertyToID("_FlashlightOn");
        private static readonly int FlashlightPositionId = Shader.PropertyToID("_FlashlightPosition");
        private static readonly int FlashlightDirectionId = Shader.PropertyToID("_FlashlightDirection");
        private static readonly int FlashlightColorId = Shader.PropertyToID("_FlashlightColor");
        private static readonly int FlashlightRangeId = Shader.PropertyToID("_FlashlightRange");
        private static readonly int FlashlightConeInnerId = Shader.PropertyToID("_FlashlightConeInner");
        private static readonly int FlashlightConeOuterId = Shader.PropertyToID("_FlashlightConeOuter");
        private static readonly int FlashlightIntensityId = Shader.PropertyToID("_FlashlightIntensity");

        public static string GetModeName(DemoRenderMode mode)
        {
            switch (mode)
            {
                case DemoRenderMode.Shaded: return "Shaded";
                case DemoRenderMode.Wireframe: return "Wireframe";
                case DemoRenderMode.ShadedWireframe: return "Shaded + Wireframe";
                case DemoRenderMode.Normals: return "Normals";
                case DemoRenderMode.LodColors: return "LOD Colors";
                default: return mode.ToString();
            }
        }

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
            if (computeShader == null) { Debug.LogError("[PlayableDemo] ComputeShader is not assigned."); return; }
            if (shadedShader == null) { Debug.LogError("[PlayableDemo] Shaded shader is not assigned."); return; }
            if (wireframeShader == null) { Debug.LogError("[PlayableDemo] Wireframe shader is not assigned."); return; }
            if (depthShader == null) { Debug.LogError("[PlayableDemo] Depth shader is not assigned."); return; }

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

            shadedMaterial = new Material(shadedShader) { name = "PlayableDemo_TerrainShaded", enableInstancing = true };
            wireframeMaterial = new Material(wireframeShader) { name = "PlayableDemo_TerrainWireframe", enableInstancing = true };
            depthMaterial = new Material(depthShader) { name = "PlayableDemo_TerrainDepth", enableInstancing = true };
            shadedMaterial.renderQueue = (int)RenderQueue.Geometry;
            depthMaterial.renderQueue = (int)RenderQueue.Geometry;
            wireframeMaterial.renderQueue = (int)RenderQueue.Transparent;

            shadedProps = new MaterialPropertyBlock();
            wireProps = new MaterialPropertyBlock();
            depthProps = new MaterialPropertyBlock();
            built = true;

            Rebuild();
        }

        /// <summary>Re-runs the unmodified GPU topology kernels. CPU never builds or reads topology here.</summary>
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

        public void SetRenderMode(DemoRenderMode mode)
        {
            currentMode = mode;
        }

        public DemoRenderMode CycleRenderMode()
        {
            int next = ((int)currentMode + 1) % 5;
            currentMode = (DemoRenderMode)next;
            return currentMode;
        }

        public void DrawTerrain()
        {
            if (!built || shadedMaterial == null) return;

            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            Vector3 flashPos = cam != null ? cam.transform.position : Vector3.zero;
            Vector3 flashDir = cam != null ? cam.transform.forward : Vector3.forward;

            shadedProps.Clear();
            shadedProps.SetBuffer(PositionsId, positions);
            shadedProps.SetBuffer(NormalsId, normals);
            shadedProps.SetBuffer(IndicesId, indices);
            shadedProps.SetVector(SunDirectionId, sunDirection.normalized);
            shadedProps.SetColor(SunColorId, sunColor);
            shadedProps.SetColor(AmbientId, ambient);
            float shaderMode = 0f;
            if (currentMode == DemoRenderMode.Normals) shaderMode = 3f;
            else if (currentMode == DemoRenderMode.LodColors) shaderMode = 4f;
            shadedProps.SetFloat(RenderModeId, shaderMode);
            shadedProps.SetFloat(FlashlightOnId, flashlightOn ? 1f : 0f);
            shadedProps.SetVector(FlashlightPositionId, new Vector4(flashPos.x, flashPos.y, flashPos.z, 1f));
            shadedProps.SetVector(FlashlightDirectionId, new Vector4(flashDir.x, flashDir.y, flashDir.z, 0f));
            shadedProps.SetColor(FlashlightColorId, flashlightColor);
            shadedProps.SetFloat(FlashlightRangeId, flashlightRange);
            shadedProps.SetFloat(FlashlightConeInnerId, flashlightConeInner);
            shadedProps.SetFloat(FlashlightConeOuterId, flashlightConeOuter);
            shadedProps.SetFloat(FlashlightIntensityId, flashlightIntensity);

            wireProps.Clear();
            wireProps.SetBuffer(PositionsId, positions);
            wireProps.SetBuffer(IndicesId, indices);
            wireProps.SetColor(LineColorId, wireframeColor);
            wireProps.SetFloat(EdgeWidthId, wireframeWidth);

            depthProps.Clear();
            depthProps.SetBuffer(PositionsId, positions);
            depthProps.SetBuffer(IndicesId, indices);

            Bounds bounds = new Bounds(new Vector3(0f, 25f, 0f), new Vector3(24f, 16f, 20f));

            if (currentMode == DemoRenderMode.Wireframe)
            {
                DrawIndirect(depthMaterial, depthProps, bounds);
                DrawIndirect(wireframeMaterial, wireProps, bounds);
            }
            else if (currentMode == DemoRenderMode.ShadedWireframe)
            {
                DrawIndirect(shadedMaterial, shadedProps, bounds);
                DrawIndirect(wireframeMaterial, wireProps, bounds);
            }
            else
            {
                DrawIndirect(shadedMaterial, shadedProps, bounds);
            }
        }

        private void DrawIndirect(Material material, MaterialPropertyBlock propertyBlock, Bounds bounds)
        {
            var rp = new RenderParams(material)
            {
                worldBounds = bounds,
                matProps = propertyBlock,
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
            if (shadedMaterial != null) { DestroyMaterial(shadedMaterial); shadedMaterial = null; }
            if (wireframeMaterial != null) { DestroyMaterial(wireframeMaterial); wireframeMaterial = null; }
            if (depthMaterial != null) { DestroyMaterial(depthMaterial); depthMaterial = null; }
            shadedProps = null;
            wireProps = null;
            depthProps = null;
        }

        private static void DestroyMaterial(Material material)
        {
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
