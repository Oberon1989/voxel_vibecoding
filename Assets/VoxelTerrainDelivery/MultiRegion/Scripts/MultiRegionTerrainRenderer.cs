using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelTerrainDelivery.MultiRegion
{
    public enum MultiRegionRenderMode
    {
        Shaded = 0,
        Wireframe = 1,
        ShadedWireframe = 2,
        Normals = 3,
        LodColors = 4
    }

    /// <summary>
    /// Isolated multi-region renderer. CPU schedules nine regions, assigns LOD
    /// levels, allocates buffers and dispatches MultiRegionTerrainGpu.compute.
    /// All density evaluation, active-cell classification, topology decisions,
    /// vertex/index generation and LOD connectivity happen on the GPU.
    /// This renderer never reads mesh buffers back; diagnostics do that separately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiRegionTerrainRenderer : MonoBehaviour
    {
        public const int Grid = 3;
        public const int RegionCount = 9;
        public const int MaxCellsPerRegion = 32 * 64 * 32; // 65536
        public const int TotalCellSlots = RegionCount * MaxCellsPerRegion; // 589824
        public const int MaxNodesX = 33;
        public const int MaxNodesY = 65;
        public const int MaxNodesZ = 33;
        public const int NodeCount = MaxNodesX * MaxNodesY * MaxNodesZ; // 70785
        public const int MaxEdgeCandidatesPerRegion = 3 * NodeCount; // 212355
        public const int EdgeCandidates = RegionCount * MaxEdgeCandidatesPerRegion; // 1911195
        public const int EdgeBlocks = (EdgeCandidates + 255) / 256; // 7466
        public const int FaceCandidateCount = 6 * TotalCellSlots; // existing +axis faces + appended -axis unequal-step faces
        public const int FaceBlocks = (FaceCandidateCount + 255) / 256; // 13824
        public const int FacePoolFaces = 262144; // checkerboard face vertex pairs
        public const int FaceVertexSlots = FacePoolFaces * 2;
        public const int TotalVertexSlots = TotalCellSlots + FaceVertexSlots;
        public const int MaxIndicesPerEdge = 18; // up to 8-vertex polygon = 6 triangles
        public const int IndexCapacity = EdgeCandidates * MaxIndicesPerEdge; // 34401510
        public const int VertexBlocks = (TotalVertexSlots + 255) / 256; // 4352
        public const int VertexIncidenceCapacity = 524288;
        public const int MaxSplitVertices = 65536;

        // Diagnostic-only buffers (filled only when MultiRegionGeometryDiagnostics asks).
        public const int GeometryDiagnosticMaxTriangles = 65536;
        public const int GeometryDiagnosticStrideFloat4 = 10; // 40 floats per triangle record

        [Header("GPU sources")]
        public ComputeShader computeShader;
        public Shader shadedShader;
        public Shader wireframeShader;
        public Shader depthShader;
        public Shader boundaryShader;

        [Header("View and lighting")]
        public Camera viewCamera;
        public Vector3 sunDirection = new Vector3(0.35f, 0.85f, -0.4f);
        public Color sunColor = new Color(1.0f, 0.96f, 0.88f, 1.0f);
        public Color ambient = new Color(0.24f, 0.28f, 0.34f, 1.0f);

        [Header("Flashlight")]
        public bool flashlightOn = true;
        public Color flashlightColor = new Color(1.0f, 0.93f, 0.78f, 1.0f);
        public float flashlightRange = 18f;
        public float flashlightConeInner = 0.92f;
        public float flashlightConeOuter = 0.78f;
        public float flashlightIntensity = 3.5f;

        [Header("Wireframe")]
        public Color wireframeColor = new Color(0.72f, 0.94f, 1.0f, 0.95f);
        public float wireframeWidth = 1.05f;

        [Header("Region boundary overlay (F3)")]
        public bool showRegionBoundaries = true;
        public Color boundaryColor = new Color(1.0f, 0.90f, 0.20f, 0.92f);

        [Header("Configuration and scenario")]
        public int defaultConfigurationIndex = 3; // D — Mixed LOD cross
        public int scenario = MultiRegionScenarios.DemoComposite;
        [Header("Noise detail preset")]
        [Tooltip("0 = Original (exact previous terrain), 1 = Detailed, 2 = High Detail")]
        public int noisePreset = MultiRegionNoisePresets.Original;

        private int currentConfigurationIndex = 3;
        private int[] regionLods = new int[RegionCount];
        private MultiRegionConfig currentConfig;

        private GraphicsBuffer positions;
        private GraphicsBuffer normals;
        private GraphicsBuffer cellSignMask;
        private GraphicsBuffer faceFlags;
        private GraphicsBuffer faceBase;
        private GraphicsBuffer faceVertexMeta;
        private GraphicsBuffer indices;
        private GraphicsBuffer edgeCounts;
        private GraphicsBuffer edgeTriangles;
        private GraphicsBuffer blockSums;
        private GraphicsBuffer blockOffsets;
        private GraphicsBuffer counters;
        private GraphicsBuffer indirectArgs;
        private GraphicsBuffer regionLodBuffer;
        private GraphicsBuffer geometryDiagnostic;
        private GraphicsBuffer vertexDiagnostic;
        private GraphicsBuffer vertexIncCount;
        private GraphicsBuffer vertexIncOffset;
        private GraphicsBuffer vertexIncCursor;
        private GraphicsBuffer vertexTriIndex;
        private GraphicsBuffer vertexScratchA;
        private GraphicsBuffer vertexScratchB;
        private GraphicsBuffer vertexFanOrdinal;
        private GraphicsBuffer vertexSplitCount;
        private GraphicsBuffer vertexSplitOffset;
        private GraphicsBuffer splitVertexMeta;
        private GraphicsBuffer splitAux;

        private Material shadedMaterial;
        private Material wireframeMaterial;
        private Material depthMaterial;
        private Material boundaryMaterial;
        private MaterialPropertyBlock shadedProps;
        private MaterialPropertyBlock wireProps;
        private MaterialPropertyBlock depthProps;
        private MaterialPropertyBlock boundaryProps;

        private bool built;
        private MultiRegionRenderMode currentMode = MultiRegionRenderMode.Shaded;

        private int kernelCells;
        private int kernelClassifyFaces;
        private int kernelFaceBlockReduce;
        private int kernelFaceScanBlocks;
        private int kernelFaceScatter;
        private int kernelWriteFaceVertices;
        private int kernelEdges;
        private int kernelBlockReduce;
        private int kernelScanBlocks;
        private int kernelScatter;
        private int kernelArgs;
        private int kernelVertexIncClear;
        private int kernelVertexIncCount;
        private int kernelVertexIncReduce;
        private int kernelVertexIncScanBlocks;
        private int kernelVertexIncScatter;
        private int kernelVertexIncFill;
        private int kernelVertexLinkAnalyze;
        private int kernelVertexSplitReduce;
        private int kernelVertexSplitScanBlocks;
        private int kernelVertexSplitScatter;
        private int kernelSplitAssign;
        private int kernelSplitReindex;
        private int kernelDiagnoseGeometry;
        private int kernelDiagnoseVertices;
        private int kernelClearNormalAccum;
        private int kernelAccumulateNormals;
        private int kernelFinalizeNormals;
        private int kernelCornerNormals;
        private GraphicsBuffer normalAccum;
        private GraphicsBuffer cornerNormals;
        public const int NormalAccumMaxTriangles = 262144;
        public const int CornerNormalCapacity = NormalAccumMaxTriangles * 3;

        public bool IsBuilt => built;
        public MultiRegionRenderMode CurrentMode => currentMode;
        public string CurrentModeName => GetModeName(currentMode);
        public int CurrentConfigurationIndex => currentConfigurationIndex;
        public MultiRegionConfig CurrentConfiguration => currentConfig;
        public string CurrentConfigurationName => currentConfig != null ? currentConfig.name : "Unknown";
        public string CurrentConfigurationId => currentConfig != null ? currentConfig.id : "?";
        public int Scenario => scenario;
        public string CurrentScenarioName => MultiRegionScenarios.Get(scenario).name;
        public int NoisePreset => noisePreset;
        public MultiRegionNoisePreset CurrentNoisePreset => MultiRegionNoisePresets.Get(noisePreset);
        public string CurrentNoisePresetName => CurrentNoisePreset.name;
        public int[] RegionLods => regionLods;
        public bool ShowRegionBoundaries => showRegionBoundaries;
        public bool FlashlightOn { get => flashlightOn; set => flashlightOn = value; }

        public GraphicsBuffer PositionBuffer => positions;
        public GraphicsBuffer NormalBuffer => normals;
        public GraphicsBuffer CornerNormalBuffer => cornerNormals;
        public GraphicsBuffer CellSignMaskBuffer => cellSignMask;
        public GraphicsBuffer FaceVertexMetaBuffer => faceVertexMeta;
        public GraphicsBuffer IndexBuffer => indices;
        public GraphicsBuffer CounterBuffer => counters;
        public GraphicsBuffer FaceBaseBuffer => faceBase;
        public GraphicsBuffer GeometryDiagnosticBuffer => geometryDiagnostic;
        public GraphicsBuffer VertexDiagnosticBuffer => vertexDiagnostic;
        public GraphicsBuffer SplitVertexMetaBuffer => splitVertexMeta;
        public GraphicsBuffer SplitAuxBuffer => splitAux;
        public GraphicsBuffer IndirectArgsBuffer => indirectArgs;
        public ComputeShader ComputeShader => computeShader;

        private static readonly int PositionsId = Shader.PropertyToID("_VertexPositions");
        private static readonly int NormalsId = Shader.PropertyToID("_VertexNormals");
        private static readonly int CornerNormalsId = Shader.PropertyToID("_CornerNormals");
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
        private static readonly int ScenarioId = Shader.PropertyToID("_Scenario");

        public static string GetModeName(MultiRegionRenderMode mode)
        {
            switch (mode)
            {
                case MultiRegionRenderMode.Shaded: return "Shaded";
                case MultiRegionRenderMode.Wireframe: return "Wireframe";
                case MultiRegionRenderMode.ShadedWireframe: return "Shaded + Wireframe";
                case MultiRegionRenderMode.Normals: return "Normals";
                case MultiRegionRenderMode.LodColors: return "LOD Colors";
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
            if (computeShader == null) { Debug.LogError("[MultiRegion] ComputeShader is not assigned."); return; }
            if (shadedShader == null) { Debug.LogError("[MultiRegion] Shaded shader is not assigned."); return; }
            if (wireframeShader == null) { Debug.LogError("[MultiRegion] Wireframe shader is not assigned."); return; }
            if (depthShader == null) { Debug.LogError("[MultiRegion] Depth shader is not assigned."); return; }
            if (boundaryShader == null) { Debug.LogError("[MultiRegion] Boundary shader is not assigned."); return; }

            kernelCells = computeShader.FindKernel("CSBuildCells");
            kernelClassifyFaces = computeShader.FindKernel("CSClassifyFaces");
            kernelFaceBlockReduce = computeShader.FindKernel("CSFaceBlockReduce");
            kernelFaceScanBlocks = computeShader.FindKernel("CSFaceScanBlocks");
            kernelFaceScatter = computeShader.FindKernel("CSFaceScatter");
            kernelWriteFaceVertices = computeShader.FindKernel("CSWriteFaceVertices");
            kernelEdges = computeShader.FindKernel("CSBuildEdges");
            kernelBlockReduce = computeShader.FindKernel("CSBlockReduce");
            kernelScanBlocks = computeShader.FindKernel("CSScanBlocks");
            kernelScatter = computeShader.FindKernel("CSScatterEdges");
            kernelArgs = computeShader.FindKernel("CSBuildIndirectArgs");
            kernelVertexIncClear = computeShader.FindKernel("CSVertexIncClear");
            kernelVertexIncCount = computeShader.FindKernel("CSVertexIncCount");
            kernelVertexIncReduce = computeShader.FindKernel("CSVertexIncReduce");
            kernelVertexIncScanBlocks = computeShader.FindKernel("CSVertexIncScanBlocks");
            kernelVertexIncScatter = computeShader.FindKernel("CSVertexIncScatter");
            kernelVertexIncFill = computeShader.FindKernel("CSVertexIncFill");
            kernelVertexLinkAnalyze = computeShader.FindKernel("CSVertexLinkAnalyze");
            kernelVertexSplitReduce = computeShader.FindKernel("CSVertexSplitReduce");
            kernelVertexSplitScanBlocks = computeShader.FindKernel("CSVertexSplitScanBlocks");
            kernelVertexSplitScatter = computeShader.FindKernel("CSVertexSplitScatter");
            kernelSplitAssign = computeShader.FindKernel("CSSplitAssign");
            kernelSplitReindex = computeShader.FindKernel("CSSplitReindex");
            kernelDiagnoseGeometry = computeShader.FindKernel("CSDiagnoseGeometry");
            kernelDiagnoseVertices = computeShader.FindKernel("CSDiagnoseVertices");
            kernelClearNormalAccum = computeShader.FindKernel("CSClearNormalAccum");
            kernelAccumulateNormals = computeShader.FindKernel("CSAccumulateNormals");
            kernelFinalizeNormals = computeShader.FindKernel("CSFinalizeNormals");
            kernelCornerNormals = computeShader.FindKernel("CSCornerNormals");

            positions = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 16);
            normals = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 16);
            cellSignMask = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalCellSlots, 4);
            faceFlags = new GraphicsBuffer(GraphicsBuffer.Target.Structured, FaceCandidateCount, 4);
            faceBase = new GraphicsBuffer(GraphicsBuffer.Target.Structured, FaceCandidateCount, 4);
            faceVertexMeta = new GraphicsBuffer(GraphicsBuffer.Target.Structured, FacePoolFaces, 4);
            indices = new GraphicsBuffer(GraphicsBuffer.Target.Structured, IndexCapacity, 4);
            edgeCounts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeCandidates, 4);
            edgeTriangles = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeCandidates * MaxIndicesPerEdge, 4);
            blockSums = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeBlocks, 4);
            blockOffsets = new GraphicsBuffer(GraphicsBuffer.Target.Structured, EdgeBlocks, 4);
            counters = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 4, 4);
            indirectArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawArgs.size);
            regionLodBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, RegionCount, 4);
            geometryDiagnostic = new GraphicsBuffer(GraphicsBuffer.Target.Structured, GeometryDiagnosticMaxTriangles * GeometryDiagnosticStrideFloat4, 16);
            vertexDiagnostic = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 16);
            normalAccum = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 16);
            cornerNormals = new GraphicsBuffer(GraphicsBuffer.Target.Structured, CornerNormalCapacity, 16);
            vertexIncCount = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 4);
            vertexIncOffset = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 4);
            vertexIncCursor = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 4);
            vertexTriIndex = new GraphicsBuffer(GraphicsBuffer.Target.Structured, VertexIncidenceCapacity, 4);
            vertexScratchA = new GraphicsBuffer(GraphicsBuffer.Target.Structured, VertexIncidenceCapacity, 4);
            vertexScratchB = new GraphicsBuffer(GraphicsBuffer.Target.Structured, VertexIncidenceCapacity, 4);
            vertexFanOrdinal = new GraphicsBuffer(GraphicsBuffer.Target.Structured, VertexIncidenceCapacity, 4);
            vertexSplitCount = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 4);
            vertexSplitOffset = new GraphicsBuffer(GraphicsBuffer.Target.Structured, TotalVertexSlots, 4);
            splitVertexMeta = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxSplitVertices, 4);
            splitAux = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 8, 4);

            shadedMaterial = new Material(shadedShader) { name = "MultiRegion_TerrainShaded", enableInstancing = true };
            wireframeMaterial = new Material(wireframeShader) { name = "MultiRegion_TerrainWireframe", enableInstancing = true };
            depthMaterial = new Material(depthShader) { name = "MultiRegion_TerrainDepth", enableInstancing = true };
            boundaryMaterial = new Material(boundaryShader) { name = "MultiRegion_BoundaryLines", enableInstancing = true };
            shadedMaterial.renderQueue = (int)RenderQueue.Geometry;
            depthMaterial.renderQueue = (int)RenderQueue.Geometry;
            wireframeMaterial.renderQueue = (int)RenderQueue.Transparent;
            boundaryMaterial.renderQueue = (int)RenderQueue.Transparent + 10;

            shadedProps = new MaterialPropertyBlock();
            wireProps = new MaterialPropertyBlock();
            depthProps = new MaterialPropertyBlock();
            boundaryProps = new MaterialPropertyBlock();

            int cfg = Mathf.Clamp(defaultConfigurationIndex, 0, MultiRegionConfigurations.All.Length - 1);
            currentConfigurationIndex = cfg;
            currentConfig = MultiRegionConfigurations.All[cfg];
            regionLods = MultiRegionConfigurations.CloneLods(currentConfig.lods);
            scenario = Mathf.Clamp(scenario, 0, MultiRegionScenarios.All.Length - 1);
            noisePreset = Mathf.Clamp(noisePreset, 0, MultiRegionNoisePresets.Count - 1);
            built = true;

            Rebuild();
        }

        /// <summary>Re-runs the GPU topology kernels for the current configuration and scenario.</summary>
        public void Rebuild()
        {
            if (!built) return;

            counters.SetData(new uint[] { 0u, 0u, 0u, 0u });

            regionLodBuffer.SetData(regionLods);
            computeShader.SetInt("Scenario", scenario);
            computeShader.SetInt("NoisePreset", noisePreset);

            computeShader.SetBuffer(kernelCells, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelCells, "VertexPositions", positions);
            computeShader.SetBuffer(kernelCells, "VertexNormals", normals);
            computeShader.SetBuffer(kernelCells, "CellSignMask", cellSignMask);

            computeShader.SetBuffer(kernelClassifyFaces, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelClassifyFaces, "CellSignMask", cellSignMask);
            computeShader.SetBuffer(kernelClassifyFaces, "FaceFlags", faceFlags);

            computeShader.SetBuffer(kernelFaceBlockReduce, "FaceFlags", faceFlags);
            computeShader.SetBuffer(kernelFaceBlockReduce, "BlockSums", blockSums);

            computeShader.SetBuffer(kernelFaceScanBlocks, "BlockSums", blockSums);
            computeShader.SetBuffer(kernelFaceScanBlocks, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelFaceScanBlocks, "Counters", counters);

            computeShader.SetBuffer(kernelFaceScatter, "FaceFlags", faceFlags);
            computeShader.SetBuffer(kernelFaceScatter, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelFaceScatter, "FaceBase", faceBase);

            computeShader.SetBuffer(kernelWriteFaceVertices, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelWriteFaceVertices, "FaceBase", faceBase);
            computeShader.SetBuffer(kernelWriteFaceVertices, "FaceFlags", faceFlags);
            computeShader.SetBuffer(kernelWriteFaceVertices, "VertexPositions", positions);
            computeShader.SetBuffer(kernelWriteFaceVertices, "VertexNormals", normals);
            computeShader.SetBuffer(kernelWriteFaceVertices, "FaceVertexMeta", faceVertexMeta);

            computeShader.SetBuffer(kernelEdges, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelEdges, "EdgeCounts", edgeCounts);
            computeShader.SetBuffer(kernelEdges, "EdgeTriangles", edgeTriangles);
            computeShader.SetBuffer(kernelEdges, "FaceBase", faceBase);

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
            computeShader.Dispatch(kernelClassifyFaces, (FaceCandidateCount + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelFaceBlockReduce, (FaceBlocks + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelFaceScanBlocks, 1, 1, 1);
            computeShader.Dispatch(kernelFaceScatter, FaceBlocks, 1, 1);
            computeShader.Dispatch(kernelWriteFaceVertices, (FaceCandidateCount + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelEdges, (EdgeCandidates + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelBlockReduce, (EdgeBlocks + 63) / 64, 1, 1);
            computeShader.Dispatch(kernelScanBlocks, 1, 1, 1);
            computeShader.Dispatch(kernelScatter, EdgeBlocks, 1, 1);
            computeShader.Dispatch(kernelArgs, 1, 1, 1);

            // Phase B: deterministic GPU bowtie vertex-link repair.
            computeShader.SetBuffer(kernelVertexIncClear, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelVertexIncClear, "VertexSplitCount", vertexSplitCount);
            computeShader.SetBuffer(kernelVertexIncClear, "SplitVertexMeta", splitVertexMeta);
            computeShader.SetBuffer(kernelVertexIncClear, "SplitAux", splitAux);
            computeShader.SetBuffer(kernelVertexIncClear, "Counters", counters);
            computeShader.Dispatch(kernelVertexIncClear, (TotalVertexSlots + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexIncCount, "Counters", counters);
            computeShader.SetBuffer(kernelVertexIncCount, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelVertexIncCount, "VertexIncCount", vertexIncCount);
            computeShader.Dispatch(kernelVertexIncCount, (NormalAccumMaxTriangles + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexIncReduce, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelVertexIncReduce, "BlockSums", blockSums);
            computeShader.Dispatch(kernelVertexIncReduce, (VertexBlocks + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexIncScanBlocks, "BlockSums", blockSums);
            computeShader.SetBuffer(kernelVertexIncScanBlocks, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelVertexIncScanBlocks, "SplitAux", splitAux);
            computeShader.Dispatch(kernelVertexIncScanBlocks, 1, 1, 1);

            computeShader.SetBuffer(kernelVertexIncScatter, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelVertexIncScatter, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelVertexIncScatter, "VertexIncOffset", vertexIncOffset);
            computeShader.SetBuffer(kernelVertexIncScatter, "VertexIncCursor", vertexIncCursor);
            computeShader.Dispatch(kernelVertexIncScatter, VertexBlocks, 1, 1);

            computeShader.SetBuffer(kernelVertexIncFill, "Counters", counters);
            computeShader.SetBuffer(kernelVertexIncFill, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelVertexIncFill, "VertexIncCursor", vertexIncCursor);
            computeShader.SetBuffer(kernelVertexIncFill, "VertexTriIndex", vertexTriIndex);
            computeShader.SetBuffer(kernelVertexIncFill, "SplitAux", splitAux);
            computeShader.Dispatch(kernelVertexIncFill, (NormalAccumMaxTriangles + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexLinkAnalyze, "Counters", counters);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexIncCursor", vertexIncCursor);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexTriIndex", vertexTriIndex);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexScratchA", vertexScratchA);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexFanOrdinal", vertexFanOrdinal);
            computeShader.SetBuffer(kernelVertexLinkAnalyze, "VertexSplitCount", vertexSplitCount);
            computeShader.Dispatch(kernelVertexLinkAnalyze, (TotalVertexSlots + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexSplitReduce, "VertexSplitCount", vertexSplitCount);
            computeShader.SetBuffer(kernelVertexSplitReduce, "BlockSums", blockSums);
            computeShader.Dispatch(kernelVertexSplitReduce, (VertexBlocks + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelVertexSplitScanBlocks, "BlockSums", blockSums);
            computeShader.SetBuffer(kernelVertexSplitScanBlocks, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelVertexSplitScanBlocks, "SplitAux", splitAux);
            computeShader.SetBuffer(kernelVertexSplitScanBlocks, "Counters", counters);
            computeShader.Dispatch(kernelVertexSplitScanBlocks, 1, 1, 1);

            computeShader.SetBuffer(kernelVertexSplitScatter, "VertexSplitCount", vertexSplitCount);
            computeShader.SetBuffer(kernelVertexSplitScatter, "BlockOffsets", blockOffsets);
            computeShader.SetBuffer(kernelVertexSplitScatter, "VertexSplitOffset", vertexSplitOffset);
            computeShader.Dispatch(kernelVertexSplitScatter, VertexBlocks, 1, 1);

            computeShader.SetBuffer(kernelSplitAssign, "Counters", counters);
            computeShader.SetBuffer(kernelSplitAssign, "VertexPositions", positions);
            computeShader.SetBuffer(kernelSplitAssign, "VertexNormals", normals);
            computeShader.SetBuffer(kernelSplitAssign, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelSplitAssign, "VertexIncCursor", vertexIncCursor);
            computeShader.SetBuffer(kernelSplitAssign, "VertexFanOrdinal", vertexFanOrdinal);
            computeShader.SetBuffer(kernelSplitAssign, "VertexSplitOffset", vertexSplitOffset);
            computeShader.SetBuffer(kernelSplitAssign, "SplitVertexMeta", splitVertexMeta);
            computeShader.Dispatch(kernelSplitAssign, (TotalVertexSlots + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelSplitReindex, "Counters", counters);
            computeShader.SetBuffer(kernelSplitReindex, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelSplitReindex, "VertexSplitCount", vertexSplitCount);
            computeShader.SetBuffer(kernelSplitReindex, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelSplitReindex, "VertexIncOffset", vertexIncOffset);
            computeShader.SetBuffer(kernelSplitReindex, "VertexTriIndex", vertexTriIndex);
            computeShader.SetBuffer(kernelSplitReindex, "VertexFanOrdinal", vertexFanOrdinal);
            computeShader.SetBuffer(kernelSplitReindex, "VertexSplitOffset", vertexSplitOffset);
            computeShader.Dispatch(kernelSplitReindex, (NormalAccumMaxTriangles + 63) / 64, 1, 1);

            // Deterministic mesh-consistent shading normals from the final indices.
            computeShader.SetBuffer(kernelClearNormalAccum, "NormalAccum", normalAccum);
            computeShader.Dispatch(kernelClearNormalAccum, (TotalVertexSlots + 63) / 64, 1, 1);
            computeShader.SetBuffer(kernelAccumulateNormals, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelAccumulateNormals, "VertexPositions", positions);
            computeShader.SetBuffer(kernelAccumulateNormals, "Counters", counters);
            computeShader.SetBuffer(kernelAccumulateNormals, "NormalAccum", normalAccum);
            computeShader.Dispatch(kernelAccumulateNormals, (NormalAccumMaxTriangles + 63) / 64, 1, 1);
            computeShader.SetBuffer(kernelFinalizeNormals, "VertexPositions", positions);
            computeShader.SetBuffer(kernelFinalizeNormals, "VertexNormals", normals);
            computeShader.SetBuffer(kernelFinalizeNormals, "NormalAccum", normalAccum);
            computeShader.Dispatch(kernelFinalizeNormals, (TotalVertexSlots + 63) / 64, 1, 1);

            // Phase C: deterministic per-corner (crease-aware) shading normals.
            computeShader.SetBuffer(kernelCornerNormals, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelCornerNormals, "VertexPositions", positions);
            computeShader.SetBuffer(kernelCornerNormals, "VertexIncCount", vertexIncCount);
            computeShader.SetBuffer(kernelCornerNormals, "VertexIncOffset", vertexIncOffset);
            computeShader.SetBuffer(kernelCornerNormals, "VertexTriIndex", vertexTriIndex);
            computeShader.SetBuffer(kernelCornerNormals, "SplitVertexMeta", splitVertexMeta);
            computeShader.SetBuffer(kernelCornerNormals, "CornerNormals", cornerNormals);
            computeShader.SetBuffer(kernelCornerNormals, "Counters", counters);
            computeShader.Dispatch(kernelCornerNormals, (NormalAccumMaxTriangles + 63) / 64, 1, 1);
        }

        /// <summary>
        /// Diagnostic-only dispatch: measures triangle orientation, averaged vertex
        /// (shading) normals and expected outward density gradients on the GPU into
        /// GeometryDiagnostic / VertexDiagnostic buffers. Never called by the draw path.
        /// </summary>
        public void DispatchGeometryDiagnostics()
        {
            if (!built) return;
            computeShader.SetInt("Scenario", scenario);
            computeShader.SetInt("NoisePreset", noisePreset);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "FaceVertexMeta", faceVertexMeta);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "SplitVertexMeta", splitVertexMeta);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "VertexPositions", positions);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "VertexNormals", normals);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "IndexBuffer", indices);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "Counters", counters);
            computeShader.SetBuffer(kernelDiagnoseGeometry, "GeometryDiagnostic", geometryDiagnostic);
            computeShader.Dispatch(kernelDiagnoseGeometry, (GeometryDiagnosticMaxTriangles + 63) / 64, 1, 1);

            computeShader.SetBuffer(kernelDiagnoseVertices, "RegionLods", regionLodBuffer);
            computeShader.SetBuffer(kernelDiagnoseVertices, "FaceVertexMeta", faceVertexMeta);
            computeShader.SetBuffer(kernelDiagnoseVertices, "SplitVertexMeta", splitVertexMeta);
            computeShader.SetBuffer(kernelDiagnoseVertices, "VertexPositions", positions);
            computeShader.SetBuffer(kernelDiagnoseVertices, "VertexNormals", normals);
            computeShader.SetBuffer(kernelDiagnoseVertices, "Counters", counters);
            computeShader.SetBuffer(kernelDiagnoseVertices, "VertexDiagnostic", vertexDiagnostic);
            computeShader.Dispatch(kernelDiagnoseVertices, (TotalVertexSlots + 63) / 64, 1, 1);
        }

        /// <summary>Selects configuration A-E by index. Unsupported configurations are rejected before dispatch.</summary>
        public bool SetConfiguration(int index)
        {
            if (index < 0 || index >= MultiRegionConfigurations.All.Length)
            {
                Debug.LogWarning("[MultiRegion] Configuration index out of range: " + index);
                return false;
            }
            return SetConfiguration(MultiRegionConfigurations.All[index], index);
        }

        public bool SetConfiguration(MultiRegionConfig config, int index = -1)
        {
            if (config == null) return false;
            string reason = null;
            if (!config.supported || !MultiRegionConfigurations.Validate(config.lods, out reason))
            {
                Debug.LogWarning("[MultiRegion] Rejected configuration '" + config.id + "': " + (config.rejectionReason ?? reason));
                return false;
            }
            currentConfig = config;
            currentConfigurationIndex = index >= 0 ? index : System.Array.IndexOf(MultiRegionConfigurations.All, config);
            regionLods = MultiRegionConfigurations.CloneLods(config.lods);
            if (built) Rebuild();
            return true;
        }

        public int CycleConfiguration()
        {
            int next = (currentConfigurationIndex + 1) % MultiRegionConfigurations.All.Length;
            SetConfiguration(next);
            return currentConfigurationIndex;
        }

        public void SetScenario(int scenarioId)
        {
            int clamped = Mathf.Clamp(scenarioId, 0, MultiRegionScenarios.All.Length - 1);
            if (clamped == scenario) return;
            scenario = clamped;
            if (built) Rebuild();
        }

        /// <summary>Selects a fixed noise detail preset (0 Original, 1 Detailed, 2 High Detail).</summary>
        public bool SetNoisePreset(int presetId)
        {
            if (presetId < 0 || presetId >= MultiRegionNoisePresets.Count)
            {
                Debug.LogWarning("[MultiRegion] Noise preset index out of range: " + presetId);
                return false;
            }
            if (noisePreset == presetId) return true;
            noisePreset = presetId;
            if (built) Rebuild();
            return true;
        }

        public int CycleNoisePreset()
        {
            noisePreset = (noisePreset + 1) % MultiRegionNoisePresets.Count;
            if (built) Rebuild();
            return noisePreset;
        }

        /// <summary>Sets scenario and configuration together and rebuilds once.</summary>
        public bool SetScenarioAndConfiguration(int scenarioId, int configIndex)
        {
            if (configIndex < 0 || configIndex >= MultiRegionConfigurations.All.Length) return false;
            MultiRegionConfig config = MultiRegionConfigurations.All[configIndex];
            string reason = null;
            if (!config.supported || !MultiRegionConfigurations.Validate(config.lods, out reason))
            {
                Debug.LogWarning("[MultiRegion] Rejected configuration '" + config.id + "': " + (config.rejectionReason ?? reason));
                return false;
            }
            scenario = Mathf.Clamp(scenarioId, 0, MultiRegionScenarios.All.Length - 1);
            currentConfig = config;
            currentConfigurationIndex = configIndex;
            regionLods = MultiRegionConfigurations.CloneLods(config.lods);
            if (built) Rebuild();
            return true;
        }

        public void SetRenderMode(MultiRegionRenderMode mode)
        {
            currentMode = mode;
        }

        public MultiRegionRenderMode CycleRenderMode()
        {
            currentMode = (MultiRegionRenderMode)(((int)currentMode + 1) % 5);
            return currentMode;
        }

        public void ToggleRegionBoundaries()
        {
            showRegionBoundaries = !showRegionBoundaries;
        }

        public void SetRegionBoundaries(bool visible)
        {
            showRegionBoundaries = visible;
        }

        public float GetRegionStep(int region)
        {
            return MultiRegionConfigurations.LodStep(regionLods[Mathf.Clamp(region, 0, RegionCount - 1)]);
        }

        public Vector3 GetRegionOrigin(int region)
        {
            int r = Mathf.Clamp(region, 0, RegionCount - 1);
            int rx = MultiRegionConfigurations.RegionRx(r);
            int rz = MultiRegionConfigurations.RegionRz(r);
            return new Vector3(-12f + rx * 8f, 14f, -12f + rz * 8f);
        }

        public void GetRegionCellCounts(int region, out int nx, out int ny, out int nz)
        {
            int lod = regionLods[Mathf.Clamp(region, 0, RegionCount - 1)];
            nx = 32 >> lod;
            ny = 64 >> lod;
            nz = 32 >> lod;
        }

        public int GetRegionIndexAt(Vector3 worldPosition)
        {
            int rx = Mathf.Clamp(Mathf.FloorToInt((worldPosition.x + 12f) / 8f), 0, Grid - 1);
            int rz = Mathf.Clamp(Mathf.FloorToInt((worldPosition.z + 12f) / 8f), 0, Grid - 1);
            return rx + Grid * rz;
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
            shadedProps.SetBuffer(CornerNormalsId, cornerNormals);
            shadedProps.SetBuffer(IndicesId, indices);
            shadedProps.SetVector(SunDirectionId, sunDirection.normalized);
            shadedProps.SetColor(SunColorId, sunColor);
            shadedProps.SetColor(AmbientId, ambient);
            float shaderMode = 0f;
            if (currentMode == MultiRegionRenderMode.Normals) shaderMode = 3f;
            else if (currentMode == MultiRegionRenderMode.LodColors) shaderMode = 4f;
            shadedProps.SetFloat(RenderModeId, shaderMode);
            shadedProps.SetFloat(FlashlightOnId, flashlightOn ? 1f : 0f);
            shadedProps.SetVector(FlashlightPositionId, new Vector4(flashPos.x, flashPos.y, flashPos.z, 1f));
            shadedProps.SetVector(FlashlightDirectionId, new Vector4(flashDir.x, flashDir.y, flashDir.z, 0f));
            shadedProps.SetColor(FlashlightColorId, flashlightColor);
            shadedProps.SetFloat(FlashlightRangeId, flashlightRange);
            shadedProps.SetFloat(FlashlightConeInnerId, flashlightConeInner);
            shadedProps.SetFloat(FlashlightConeOuterId, flashlightConeOuter);
            shadedProps.SetFloat(FlashlightIntensityId, flashlightIntensity);
            shadedProps.SetFloat(ScenarioId, scenario);

            wireProps.Clear();
            wireProps.SetBuffer(PositionsId, positions);
            wireProps.SetBuffer(IndicesId, indices);
            wireProps.SetColor(LineColorId, wireframeColor);
            wireProps.SetFloat(EdgeWidthId, wireframeWidth);

            depthProps.Clear();
            depthProps.SetBuffer(PositionsId, positions);
            depthProps.SetBuffer(IndicesId, indices);

            boundaryProps.Clear();
            boundaryProps.SetColor(LineColorId, boundaryColor);

            Bounds bounds = new Bounds(new Vector3(0f, 22f, 0f), new Vector3(28f, 20f, 28f));

            if (currentMode == MultiRegionRenderMode.Wireframe)
            {
                DrawIndirect(depthMaterial, depthProps, bounds);
                DrawIndirect(wireframeMaterial, wireProps, bounds);
            }
            else if (currentMode == MultiRegionRenderMode.ShadedWireframe)
            {
                DrawIndirect(shadedMaterial, shadedProps, bounds);
                DrawIndirect(wireframeMaterial, wireProps, bounds);
            }
            else
            {
                DrawIndirect(shadedMaterial, shadedProps, bounds);
            }

            if (showRegionBoundaries)
            {
                var rp = new RenderParams(boundaryMaterial)
                {
                    worldBounds = bounds,
                    matProps = boundaryProps,
                    layer = gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false
                };
                Graphics.RenderPrimitives(rp, MeshTopology.Lines, 24, 1);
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
            if (cellSignMask != null) { cellSignMask.Release(); cellSignMask = null; }
            if (faceFlags != null) { faceFlags.Release(); faceFlags = null; }
            if (faceBase != null) { faceBase.Release(); faceBase = null; }
            if (faceVertexMeta != null) { faceVertexMeta.Release(); faceVertexMeta = null; }
            if (indices != null) { indices.Release(); indices = null; }
            if (edgeCounts != null) { edgeCounts.Release(); edgeCounts = null; }
            if (edgeTriangles != null) { edgeTriangles.Release(); edgeTriangles = null; }
            if (blockSums != null) { blockSums.Release(); blockSums = null; }
            if (blockOffsets != null) { blockOffsets.Release(); blockOffsets = null; }
            if (counters != null) { counters.Release(); counters = null; }
            if (indirectArgs != null) { indirectArgs.Release(); indirectArgs = null; }
            if (regionLodBuffer != null) { regionLodBuffer.Release(); regionLodBuffer = null; }
            if (geometryDiagnostic != null) { geometryDiagnostic.Release(); geometryDiagnostic = null; }
            if (normalAccum != null) { normalAccum.Release(); normalAccum = null; }
            if (cornerNormals != null) { cornerNormals.Release(); cornerNormals = null; }
            if (vertexDiagnostic != null) { vertexDiagnostic.Release(); vertexDiagnostic = null; }
            if (vertexIncCount != null) { vertexIncCount.Release(); vertexIncCount = null; }
            if (vertexIncOffset != null) { vertexIncOffset.Release(); vertexIncOffset = null; }
            if (vertexIncCursor != null) { vertexIncCursor.Release(); vertexIncCursor = null; }
            if (vertexTriIndex != null) { vertexTriIndex.Release(); vertexTriIndex = null; }
            if (vertexScratchA != null) { vertexScratchA.Release(); vertexScratchA = null; }
            if (vertexScratchB != null) { vertexScratchB.Release(); vertexScratchB = null; }
            if (vertexFanOrdinal != null) { vertexFanOrdinal.Release(); vertexFanOrdinal = null; }
            if (vertexSplitCount != null) { vertexSplitCount.Release(); vertexSplitCount = null; }
            if (vertexSplitOffset != null) { vertexSplitOffset.Release(); vertexSplitOffset = null; }
            if (splitVertexMeta != null) { splitVertexMeta.Release(); splitVertexMeta = null; }
            if (splitAux != null) { splitAux.Release(); splitAux = null; }
            if (shadedMaterial != null) { DestroyMaterial(shadedMaterial); shadedMaterial = null; }
            if (wireframeMaterial != null) { DestroyMaterial(wireframeMaterial); wireframeMaterial = null; }
            if (depthMaterial != null) { DestroyMaterial(depthMaterial); depthMaterial = null; }
            if (boundaryMaterial != null) { DestroyMaterial(boundaryMaterial); boundaryMaterial = null; }
            shadedProps = null;
            wireProps = null;
            depthProps = null;
            boundaryProps = null;
        }

        private static void DestroyMaterial(Material material)
        {
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
