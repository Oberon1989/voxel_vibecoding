using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public partial class VoxelGpuHierarchy : MonoBehaviour
{
    [Header("Compute")]
    [SerializeField] private ComputeShader voxelDensityShader;

    [Header("Hierarchy")]
    [SerializeField] private int rootLod = 12;
    [SerializeField] private int minLod = 0;
    [SerializeField] private int maxLod = 20;
    [SerializeField] private int maxOctreeNodes = 262144;
    [SerializeField] private int maxActiveLeaves = 65536;

    [Header("LOD Distances")]
    [SerializeField] private float lodSplitDistanceMultiplier = 1.5f;
    [SerializeField] private float lodMergeDistanceMultiplier = 2.5f;
    [SerializeField, Min(0.01f)] private float lodUpdateMovementThreshold = 0.25f;

    [Header("Leaf Mesh Arena")]
    [SerializeField] private int meshVertexArenaCapacity = 1048576;
    [SerializeField] private int meshIndexArenaCapacity = 8388608;
    [SerializeField] private int meshVertexHashCapacity = 2097152;

    [Header("Runtime Density Editing")]
    [SerializeField, Min(0.05f)] private float densityMeshRebuildDelay = 0.35f;

    [Header("Debug")]
    [SerializeField] private bool debugReadback = true;
    [SerializeField] private int debugFrameInterval = 30;
    [SerializeField] private bool debugLeafTopology;

    private const int NODE_STRIDE = 48;
    private const int ACTIVE_LEAF_STRIDE = 24;
    private const int ACTIVE_LEAF_NEIGHBOR_TOPOLOGY_STRIDE = 96;
    private const int ACTIVE_LEAF_TRANSITION_TOPOLOGY_STRIDE = 24;
    private const int ACTIVE_LEAF_MESH_SLOT_STRIDE = 4;
    private const int ACTIVE_LEAF_MESH_INFO_STRIDE = 28;
    private const int UINT_STRIDE = 4;
    private const int CanonicalRecordCapacity = 1 << 20;
    private const int CanonicalRecordWords = 16;
    private const int CanonicalAuditCounters = 16;
    private const int DENSITY_EDIT_CAPACITY = 512;
    private const int DENSITY_EDIT_STRIDE = 32;
    private const float MIN_DENSITY_BRUSH_RADIUS = 0.5f;

    private const int LEAF_SLOT_GROUPS_X = 32768;

    private const int THREADS = 64;
    private const int DEFAULT_CHUNK_RESOLUTION = 32;
    private const float BASE_LATTICE_SIZE = 0.5f;

    private const uint TRANSITION_NONE = 0u;
    private const uint TRANSITION_COARSE_TO_FINE = 1u;
    private const uint TRANSITION_FINE_TO_COARSE = 2u;
    private const uint TRANSITION_MIXED = 3u;

    private GraphicsBuffer octreeNodeBuffer;
    private GraphicsBuffer activeLeafBuffer;
    private GraphicsBuffer activeLeafNeighborTopologyBuffer;
    private GraphicsBuffer activeLeafTransitionTopologyBuffer;
    private GraphicsBuffer activeLeafMeshSlotBuffer;

    private GraphicsBuffer activeLeafMeshInfoBuffer;
    private GraphicsBuffer activeLeafMeshVertexCounterBuffer;
    private GraphicsBuffer activeLeafMeshIndexCounterBuffer;
    private GraphicsBuffer activeLeafMeshVertexHashKeyBuffer;
    private GraphicsBuffer activeLeafMeshVertexHashValueBuffer;
    private GraphicsBuffer meshOverflowFlagsBuffer;

    private GraphicsBuffer octreeFreeNodeStack;
    private GraphicsBuffer octreeFreeNodeCountBuffer;
    private GraphicsBuffer activeLeafCountBuffer;
    private GraphicsBuffer hierarchyChangedCountBuffer;
    private GraphicsBuffer activeLeafMinLodBuffer;
    private GraphicsBuffer activeLeafMaxLodBuffer;

    private GraphicsBuffer vertexBuffer;
    private GraphicsBuffer normalBuffer;
    private GraphicsBuffer vertexValidBuffer;
    private GraphicsBuffer vertexCountBuffer;
    private GraphicsBuffer indexBuffer;
    private GraphicsBuffer indexCountBuffer;

    private GraphicsBuffer canonicalDecisionBuffer;
    private GraphicsBuffer canonicalAuditBuffer;

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct DensityEditGpu
    {
        public Vector4 centerRadius;
        public Vector4 parameters;
    }

    private GraphicsBuffer densityEditBuffer;
    private readonly DensityEditGpu[] densityEditUpload =
        new DensityEditGpu[DENSITY_EDIT_CAPACITY];

    private int initializeOctreeKernel;
    private int selectLodKernel;
    private int balanceOctree2To1Kernel;
    private int applyLodRequestsKernel;
    private int applyMergeRequestsKernel;

    private int buildNeighborLodKernel;
    private int buildNeighborTopologyKernel;
    private int buildTransitionTopologyKernel;

    private int resetActiveLeavesKernel;
    private int rebuildActiveLeavesKernel;

    private int resetLeafMeshKernel;
    private int countLeafMeshVerticesKernel;
    private int scanLeafMeshVertexOffsetsKernel;
    private int buildVerticesKernel;

    private int countLeafMeshIndicesKernel;
    private int scanLeafMeshIndexOffsetsKernel;

    private int buildXFacesKernel;
    private int buildYFacesKernel;
    private int buildZFacesKernel;
    private int buildLeafBoundaryFacesKernel;

    private int resetCanonicalBoundaryKernel;
    private int buildCanonicalDecisionsKernel;
    private int countCanonicalIndicesKernel;
    private int buildCanonicalFacesKernel;

    private int finalizeLeafMeshKernel;

    private int resetLodStatsKernel;
    private int calculateLodStatsKernel;

    private bool initialized;
    private int frameCounter;

    private Vector3 lodTargetPosition;
    private Vector3 lastProcessedLodTargetPosition;
    private bool hasProcessedLodTargetPosition;
    private int lodRefinementPassesRemaining;
    private Vector3Int rootCanonicalOrigin;
    private int effectiveRootLod;
    private Vector3 activePlanetCenter;
    private float activePlanetRadius;
    private float activeNoiseHeight;
    private int activeNoiseSeed;
    private float activeNoiseFrequency;
    private int densityEditCount;
    private Vector3 densityEditBoundsMin;
    private Vector3 densityEditBoundsMax;
    private bool densityMeshRebuildRequested;
    private float densityMeshRebuildTime;
    private bool warnedDensityEditCapacity;
    private int meshRevision;

    private readonly uint[] oneUint = new uint[1];
    private readonly uint[] rootReadback = new uint[12];

    private readonly uint[] activeLeafReadback =
        new uint[65536 * 6];

    private readonly uint[] activeLeafTopologyReadback =
        new uint[24];

    private bool hasLoggedLodState;

    private uint lastActiveLeafCount;
    private uint lastHierarchyChangedCount;
    private uint lastMinLod;
    private uint lastMaxLod;
    private uint lastMeshVertexCount;
    private uint lastMeshIndexCount;
    private uint lastMeshOverflowFlags;

    public bool IsInitialized =>
        initialized;

    public GraphicsBuffer VertexBuffer =>
        vertexBuffer;

    public GraphicsBuffer NormalBuffer =>
        normalBuffer;

    public GraphicsBuffer IndexBuffer =>
        indexBuffer;

    public GraphicsBuffer IndexCountBuffer =>
        indexCountBuffer;

    public GraphicsBuffer VertexCountBuffer =>
        vertexCountBuffer;

    public GraphicsBuffer MeshOverflowFlagsBuffer =>
        meshOverflowFlagsBuffer;


    public GraphicsBuffer ActiveLeafBuffer =>
        activeLeafBuffer;

    public GraphicsBuffer ActiveLeafMeshInfoBuffer =>
        activeLeafMeshInfoBuffer;

    public GraphicsBuffer ActiveLeafMeshSlotBuffer =>
        activeLeafMeshSlotBuffer;

    public GraphicsBuffer ActiveLeafNeighborTopologyBuffer =>
        activeLeafNeighborTopologyBuffer;

    public GraphicsBuffer ActiveLeafCountBuffer =>
        activeLeafCountBuffer;

    public GraphicsBuffer ActiveLeafMinLodBuffer =>
        activeLeafMinLodBuffer;

    public GraphicsBuffer ActiveLeafMaxLodBuffer =>
        activeLeafMaxLodBuffer;

    public int MeshVertexArenaCapacity =>
        meshVertexArenaCapacity;

    public int MeshIndexArenaCapacity =>
        meshIndexArenaCapacity;

    public Vector3Int RootCanonicalOrigin =>
        rootCanonicalOrigin;

    public Vector3 PlanetCenter =>
        activePlanetCenter;

    public float PlanetRadius =>
        activePlanetRadius;

    public float PlanetNoiseHeight =>
        activeNoiseHeight;

    public int MeshRevision =>
        meshRevision;

    private void OnDisable()
    {
        Shutdown();
    }

    private void OnDestroy()
    {
        Shutdown();
    }

    public bool Initialize(
        Vector3 densityPlanetCenter,
        float densityPlanetRadius,
        int densityNoiseSeed,
        float densityNoiseFrequency,
        float densityNoiseHeight,
        Vector3 initialLodTargetPosition
    )
    {
        if (initialized)
            return true;

        if (voxelDensityShader == null)
        {
            LogError("ComputeShader is not assigned.");
            return false;
        }

        if (densityPlanetRadius < 0.0f)
        {
            LogError(
                $"PlanetRadius={densityPlanetRadius} is invalid."
            );
            return false;
        }

        if (maxOctreeNodes < 9)
        {
            LogError(
                $"MaxOctreeNodes={maxOctreeNodes} is too small."
            );
            return false;
        }

        if (maxActiveLeaves < 1)
        {
            LogError(
                $"MaxActiveLeaves={maxActiveLeaves} is invalid."
            );
            return false;
        }

        if (maxActiveLeaves > 65536)
        {
            LogError(
                $"MaxActiveLeaves={maxActiveLeaves} exceeds the current " +
                "leaf-slot encoding limit of 65536."
            );
            return false;
        }

        if (meshVertexArenaCapacity < 1)
        {
            LogError(
                $"MeshVertexArenaCapacity={meshVertexArenaCapacity} is invalid."
            );
            return false;
        }

        if (meshIndexArenaCapacity < 6)
        {
            LogError(
                $"MeshIndexArenaCapacity={meshIndexArenaCapacity} is invalid."
            );
            return false;
        }

        if (meshVertexHashCapacity < 1024)
        {
            LogError(
                $"MeshVertexHashCapacity={meshVertexHashCapacity} is too small."
            );
            return false;
        }

        lodTargetPosition =
            initialLodTargetPosition;

        ClearRuntimeDensityEdits();

        activePlanetCenter = densityPlanetCenter;
        activePlanetRadius = densityPlanetRadius;
        activeNoiseHeight = densityNoiseHeight;

        if (!CalculateRoot(
            densityPlanetCenter,
            densityPlanetRadius,
            densityNoiseHeight
        ))
        {
            return false;
        }

        FindKernels();
        AllocateBuffers();

        SetShaderParameters(
            densityPlanetCenter,
            densityPlanetRadius,
            densityNoiseSeed,
            densityNoiseFrequency,
            densityNoiseHeight
        );

        voxelDensityShader.SetVector(
            "LodTargetPosition",
            lodTargetPosition
        );

        BindAllBuffers();

        DispatchInitializeOctree();
        DispatchBuildNeighborLod();

        DispatchResetActiveLeaves();
        DispatchRebuildActiveLeaves();

        DispatchBuildNeighborTopology();
        DispatchBuildTransitionTopology();

        DispatchBuildLeafMesh();

        DispatchResetLodStats();
        DispatchCalculateLodStats();

        // Initialize builds a coarse root mesh. Continue refining the octree
        // over subsequent frames even when the target is stationary; otherwise
        // the movement gate would leave only that root-level approximation.
        lastProcessedLodTargetPosition = lodTargetPosition;
        hasProcessedLodTargetPosition = true;
        lodRefinementPassesRemaining =
            Mathf.Max(0, effectiveRootLod - minLod);
        initialized = true;

        LogDebug(
            $"Initialized " +
            $"PlanetCenter={densityPlanetCenter} " +
            $"PlanetRadius={densityPlanetRadius} " +
            $"RootLod={effectiveRootLod} " +
            $"MinLod={minLod} " +
            $"MaxLod={maxLod} " +
            $"MaxNodes={maxOctreeNodes} " +
            $"MaxLeaves={maxActiveLeaves}"
        );

        LogDebug(
            $"Root Origin={rootCanonicalOrigin} " +
            $"WorldSize={GetRootWorldSize():F0}"
        );

        LogDebug(
            $"MeshArena " +
            $"Vertices={meshVertexArenaCapacity} " +
            $"Indices={meshIndexArenaCapacity} " +
            $"Hash={meshVertexHashCapacity}"
        );

        LogDebug(
            $"LogFile={VoxelDebugLogger.GetLogFilePath()}"
        );

        if (debugReadback)
        {
            ReadDebugRoot();
            ReadDebugState();
        }

        return true;
    }

    public void SetLodTargetPosition(
        Vector3 position
    )
    {
        lodTargetPosition = position;

        if (!initialized ||
            voxelDensityShader == null)
        {
            return;
        }

        voxelDensityShader.SetVector(
            "LodTargetPosition",
            lodTargetPosition
        );
    }

    public bool AddDensityBrush(
        Vector3 worldCenter,
        float radius,
        float densityDelta
    )
    {
        if (!initialized || densityEditBuffer == null ||
            !IsFinite(worldCenter) ||
            float.IsNaN(radius) || float.IsInfinity(radius) ||
            float.IsNaN(densityDelta) || float.IsInfinity(densityDelta) ||
            Mathf.Abs(densityDelta) <= 0.0001f)
        {
            return false;
        }

        radius = Mathf.Max(MIN_DENSITY_BRUSH_RADIUS, radius);

        for (int i = 0; i < densityEditCount; i++)
        {
            DensityEditGpu edit = densityEditUpload[i];
            Vector3 existingCenter = new Vector3(
                edit.centerRadius.x,
                edit.centerRadius.y,
                edit.centerRadius.z
            );
            bool sameBrush =
                (existingCenter - worldCenter).sqrMagnitude <= 0.0001f &&
                Mathf.Abs(edit.centerRadius.w - radius) <= 0.01f;

            if (!sameBrush)
                continue;

            edit.parameters.x += densityDelta;
            densityEditUpload[i] = edit;
            ExpandDensityEditBounds(worldCenter, radius);
            UploadDensityEdits();
            RequestDensityMeshRebuild();
            return true;
        }

        if (densityEditCount >= DENSITY_EDIT_CAPACITY)
        {
            if (!warnedDensityEditCapacity)
            {
                warnedDensityEditCapacity = true;
                LogWarning(
                    $"Runtime density edit capacity " +
                    $"({DENSITY_EDIT_CAPACITY} brush stamps) has been reached. " +
                    "Restarting the planet clears these temporary edits."
                );
            }

            return false;
        }

        densityEditUpload[densityEditCount] = new DensityEditGpu
        {
            centerRadius = new Vector4(
                worldCenter.x,
                worldCenter.y,
                worldCenter.z,
                radius
            ),
            parameters = new Vector4(densityDelta, 0.0f, 0.0f, 0.0f)
        };

        densityEditCount++;
        ExpandDensityEditBounds(worldCenter, radius);
        UploadDensityEdits();
        RequestDensityMeshRebuild();
        return true;
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
               !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
               !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private void ExpandDensityEditBounds(Vector3 center, float radius)
    {
        Vector3 extent = Vector3.one * radius;
        Vector3 brushMin = center - extent;
        Vector3 brushMax = center + extent;

        if (densityEditCount == 0)
        {
            densityEditBoundsMin = brushMin;
            densityEditBoundsMax = brushMax;
        }
        else
        {
            densityEditBoundsMin = Vector3.Min(densityEditBoundsMin, brushMin);
            densityEditBoundsMax = Vector3.Max(densityEditBoundsMax, brushMax);
        }
    }

    private void UploadDensityEdits()
    {
        densityEditBuffer.SetData(
            densityEditUpload,
            0,
            0,
            densityEditCount
        );

        voxelDensityShader.SetInt(
            "DensityEditCount",
            densityEditCount
        );

        voxelDensityShader.SetVector(
            "DensityEditBoundsMin",
            densityEditBoundsMin
        );

        voxelDensityShader.SetVector(
            "DensityEditBoundsMax",
            densityEditBoundsMax
        );
    }

    private void RequestDensityMeshRebuild()
    {
        if (densityMeshRebuildRequested)
            return;

        densityMeshRebuildRequested = true;
        densityMeshRebuildTime =
            Time.unscaledTime + Mathf.Max(0.05f, densityMeshRebuildDelay);
    }

    private void ClearRuntimeDensityEdits()
    {
        Array.Clear(densityEditUpload, 0, densityEditUpload.Length);
        densityEditCount = 0;
        densityEditBoundsMin = Vector3.zero;
        densityEditBoundsMax = Vector3.zero;
        densityMeshRebuildRequested = false;
        densityMeshRebuildTime = 0.0f;
        warnedDensityEditCapacity = false;

        if (voxelDensityShader != null)
            voxelDensityShader.SetInt("DensityEditCount", 0);
    }

    public void Tick()
    {
        if (!initialized)
            return;

        // Diagnostic snapshot capture needs one frozen topology.
        if (captureLock)
            return;

        bool targetMoved = false;
        float movementThreshold =
            Mathf.Max(0.01f, lodUpdateMovementThreshold);
        float movementThresholdSqr =
            movementThreshold * movementThreshold;

        if (!hasProcessedLodTargetPosition ||
            (lodTargetPosition - lastProcessedLodTargetPosition).sqrMagnitude >=
            movementThresholdSqr)
        {
            targetMoved = true;
            lastProcessedLodTargetPosition = lodTargetPosition;
            hasProcessedLodTargetPosition = true;
            lodRefinementPassesRemaining = Mathf.Max(
                lodRefinementPassesRemaining,
                Mathf.Max(0, effectiveRootLod - minLod)
            );
        }

        // When the target is still, avoid repeating the full mesh build. A
        // pending refinement batch continues until its bounded octree passes
        // finish, then the leaf list and mesh are rebuilt once.
        if (!targetMoved && lodRefinementPassesRemaining <= 0)
        {
            if (!densityMeshRebuildRequested ||
                Time.unscaledTime < densityMeshRebuildTime)
            {
                return;
            }

            // The octree is unchanged by a local brush. Rebuild its current
            // active surface only, batching strokes behind a short delay.
            DispatchBuildLeafMesh();
            densityMeshRebuildRequested = false;
            ReportMeshRebuildToDebug();
            return;
        }

        voxelDensityShader.SetVector(
            "LodTargetPosition",
            lodTargetPosition
        );

        DispatchLodSelection();
        DispatchBalance2To1();
        DispatchLodRequests();
        DispatchMergeRequests();
        DispatchBuildNeighborLod();

        if (lodRefinementPassesRemaining > 0)
            lodRefinementPassesRemaining--;

        if (lodRefinementPassesRemaining > 0)
            return;

        DispatchResetActiveLeaves();
        DispatchRebuildActiveLeaves();

        DispatchBuildNeighborTopology();
        DispatchBuildTransitionTopology();

        DispatchBuildLeafMesh();
        densityMeshRebuildRequested = false;

        DispatchResetLodStats();
        DispatchCalculateLodStats();

        ReportMeshRebuildToDebug();
    }

    private void ReportMeshRebuildToDebug()
    {
        frameCounter++;

        if (debugReadback &&
            debugFrameInterval > 0 &&
            frameCounter % debugFrameInterval == 0)
        {
            ReadDebugState();
        }
    }

    public void Shutdown()
    {
        ReleaseBuffers();
        ClearRuntimeDensityEdits();

        initialized = false;
        frameCounter = 0;
        hasLoggedLodState = false;
        hasProcessedLodTargetPosition = false;
        lodRefinementPassesRemaining = 0;
        activePlanetCenter = Vector3.zero;
        activePlanetRadius = 0.0f;
        activeNoiseHeight = 0.0f;
    }

    private void FindKernels()
    {
        initializeOctreeKernel =
            voxelDensityShader.FindKernel(
                "CSInitializeOctree"
            );

        selectLodKernel =
            voxelDensityShader.FindKernel(
                "CSSelectLOD"
            );

        balanceOctree2To1Kernel =
            voxelDensityShader.FindKernel(
                "CSBalanceOctree2To1"
            );

        applyLodRequestsKernel =
            voxelDensityShader.FindKernel(
                "CSApplyLODRequests"
            );

        applyMergeRequestsKernel =
            voxelDensityShader.FindKernel(
                "CSApplyMergeRequests"
            );

        buildNeighborLodKernel =
            voxelDensityShader.FindKernel(
                "CSBuildNeighborLOD"
            );

        buildNeighborTopologyKernel =
            voxelDensityShader.FindKernel(
                "CSBuildNeighborTopology"
            );

        buildTransitionTopologyKernel =
            voxelDensityShader.FindKernel(
                "CSBuildTransitionTopology"
            );

        resetActiveLeavesKernel =
            voxelDensityShader.FindKernel(
                "CSResetActiveLeaves"
            );

        rebuildActiveLeavesKernel =
            voxelDensityShader.FindKernel(
                "CSRebuildActiveLeaves"
            );

        resetLeafMeshKernel =
            voxelDensityShader.FindKernel(
                "CSResetLeafMesh"
            );

        countLeafMeshVerticesKernel =
            voxelDensityShader.FindKernel(
                "CSCountLeafMeshVertices"
            );

        scanLeafMeshVertexOffsetsKernel =
            voxelDensityShader.FindKernel(
                "CSScanLeafMeshVertexOffsets"
            );

        buildVerticesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildVertices"
            );

        countLeafMeshIndicesKernel =
            voxelDensityShader.FindKernel(
                "CSCountLeafMeshIndices"
            );

        scanLeafMeshIndexOffsetsKernel =
            voxelDensityShader.FindKernel(
                "CSScanLeafMeshIndexOffsets"
            );

        buildXFacesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildXFaces"
            );

        buildYFacesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildYFaces"
            );

        buildZFacesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildZFaces"
            );

        buildLeafBoundaryFacesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildLeafBoundaryFaces"
            );

        resetCanonicalBoundaryKernel =
            voxelDensityShader.FindKernel(
                "CSResetCanonicalBoundary"
            );

        buildCanonicalDecisionsKernel =
            voxelDensityShader.FindKernel(
                "CSBuildCanonicalBoundaryDecisions"
            );

        countCanonicalIndicesKernel =
            voxelDensityShader.FindKernel(
                "CSCountCanonicalBoundaryIndices"
            );

        buildCanonicalFacesKernel =
            voxelDensityShader.FindKernel(
                "CSBuildCanonicalBoundaryFaces"
            );

        finalizeLeafMeshKernel =
            voxelDensityShader.FindKernel(
                "CSFinalizeLeafMesh"
            );

        resetLodStatsKernel =
            voxelDensityShader.FindKernel(
                "CSResetLodStats"
            );

        calculateLodStatsKernel =
            voxelDensityShader.FindKernel(
                "CSCalculateLodStats"
            );
    }

    private void AllocateBuffers()
    {
        ReleaseBuffers();

        octreeNodeBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxOctreeNodes,
            NODE_STRIDE
        );

        activeLeafBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxActiveLeaves,
            ACTIVE_LEAF_STRIDE
        );

        activeLeafNeighborTopologyBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxOctreeNodes,
            ACTIVE_LEAF_NEIGHBOR_TOPOLOGY_STRIDE
        );

        activeLeafTransitionTopologyBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxOctreeNodes,
            ACTIVE_LEAF_TRANSITION_TOPOLOGY_STRIDE
        );

        activeLeafMeshSlotBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxOctreeNodes,
            ACTIVE_LEAF_MESH_SLOT_STRIDE
        );

        activeLeafMeshInfoBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxActiveLeaves,
            ACTIVE_LEAF_MESH_INFO_STRIDE
        );

        activeLeafMeshVertexCounterBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxActiveLeaves,
            UINT_STRIDE
        );

        activeLeafMeshIndexCounterBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxActiveLeaves,
            UINT_STRIDE
        );

        activeLeafMeshVertexHashKeyBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshVertexHashCapacity,
            UINT_STRIDE
        );

        activeLeafMeshVertexHashValueBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshVertexHashCapacity,
            UINT_STRIDE
        );

        meshOverflowFlagsBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        octreeFreeNodeStack = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            maxOctreeNodes,
            UINT_STRIDE
        );

        octreeFreeNodeCountBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        activeLeafCountBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        hierarchyChangedCountBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        activeLeafMinLodBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        activeLeafMaxLodBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        vertexBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshVertexArenaCapacity,
            sizeof(float) * 3
        );

        normalBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshVertexArenaCapacity,
            sizeof(float) * 3
        );

        vertexValidBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshVertexArenaCapacity,
            UINT_STRIDE
        );

        vertexCountBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        indexBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            meshIndexArenaCapacity,
            UINT_STRIDE
        );

        indexCountBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            1,
            UINT_STRIDE
        );

        canonicalDecisionBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            CanonicalRecordCapacity * CanonicalRecordWords,
            UINT_STRIDE
        );

        canonicalAuditBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            CanonicalAuditCounters,
            UINT_STRIDE
        );

        densityEditBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            DENSITY_EDIT_CAPACITY,
            DENSITY_EDIT_STRIDE
        );

        voxelDensityShader.SetInt(
            "CanonicalDecisionCapacity",
            CanonicalRecordCapacity
        );
    }

    private void SetShaderParameters(
        Vector3 densityPlanetCenter,
        float densityPlanetRadius,
        int densityNoiseSeed,
        float densityNoiseFrequency,
        float densityNoiseHeight
    )
    {
        voxelDensityShader.SetInt(
            "CellCount",
            DEFAULT_CHUNK_RESOLUTION
        );

        voxelDensityShader.SetVector(
            "Origin",
            densityPlanetCenter
        );

        voxelDensityShader.SetFloat(
            "Step",
            BASE_LATTICE_SIZE
        );

        voxelDensityShader.SetVector(
            "PlanetCenter",
            densityPlanetCenter
        );

        voxelDensityShader.SetFloat(
            "PlanetRadius",
            densityPlanetRadius
        );

        voxelDensityShader.SetInt(
            "NoiseSeed",
            densityNoiseSeed
        );

        voxelDensityShader.SetFloat(
            "NoiseFrequency",
            densityNoiseFrequency
        );

        voxelDensityShader.SetFloat(
            "NoiseHeight",
            densityNoiseHeight
        );

        activeNoiseSeed = densityNoiseSeed;
        activeNoiseFrequency = densityNoiseFrequency;

        voxelDensityShader.SetInt(
            "RootLod",
            effectiveRootLod
        );

        voxelDensityShader.SetInt(
            "MinLod",
            minLod
        );

        voxelDensityShader.SetInt(
            "MaxLod",
            maxLod
        );

        voxelDensityShader.SetInt(
            "MaxOctreeNodes",
            maxOctreeNodes
        );

        voxelDensityShader.SetInt(
            "MaxActiveLeaves",
            maxActiveLeaves
        );

        voxelDensityShader.SetInts(
            "RootCanonicalOrigin",
            rootCanonicalOrigin.x,
            rootCanonicalOrigin.y,
            rootCanonicalOrigin.z
        );

        voxelDensityShader.SetVector(
            "LodTargetPosition",
            lodTargetPosition
        );

        voxelDensityShader.SetFloat(
            "LodSplitDistanceMultiplier",
            lodSplitDistanceMultiplier
        );

        voxelDensityShader.SetFloat(
            "LodMergeDistanceMultiplier",
            lodMergeDistanceMultiplier
        );

        voxelDensityShader.SetInt(
            "MeshVertexArenaCapacity",
            meshVertexArenaCapacity
        );

        voxelDensityShader.SetInt(
            "MeshIndexArenaCapacity",
            meshIndexArenaCapacity
        );

        voxelDensityShader.SetInt(
            "MeshVertexHashCapacity",
            meshVertexHashCapacity
        );
    }

    private void BindAllBuffers()
    {
        voxelDensityShader.SetInt(
            "CanonicalDecisionCapacity",
            CanonicalRecordCapacity
        );

        BindCommonBuffers(initializeOctreeKernel);
        BindCommonBuffers(selectLodKernel);
        BindCommonBuffers(balanceOctree2To1Kernel);
        BindCommonBuffers(applyLodRequestsKernel);
        BindCommonBuffers(applyMergeRequestsKernel);

        BindCommonBuffers(buildNeighborLodKernel);
        BindCommonBuffers(buildNeighborTopologyKernel);
        BindCommonBuffers(buildTransitionTopologyKernel);

        BindCommonBuffers(resetActiveLeavesKernel);
        BindCommonBuffers(rebuildActiveLeavesKernel);

        BindCommonBuffers(resetLeafMeshKernel);
        BindCommonBuffers(countLeafMeshVerticesKernel);
        BindCommonBuffers(scanLeafMeshVertexOffsetsKernel);
        BindCommonBuffers(buildVerticesKernel);

        BindCommonBuffers(countLeafMeshIndicesKernel);
        BindCommonBuffers(scanLeafMeshIndexOffsetsKernel);

        BindCommonBuffers(buildXFacesKernel);
        BindCommonBuffers(buildYFacesKernel);
        BindCommonBuffers(buildZFacesKernel);

        BindCommonBuffers(buildLeafBoundaryFacesKernel);

        BindCommonBuffers(finalizeLeafMeshKernel);

        BindCommonBuffers(resetCanonicalBoundaryKernel);
        BindCommonBuffers(buildCanonicalDecisionsKernel);
        BindCommonBuffers(countCanonicalIndicesKernel);
        BindCommonBuffers(buildCanonicalFacesKernel);

        BindCommonBuffers(resetLodStatsKernel);
        BindCommonBuffers(calculateLodStatsKernel);

        BindLeafMeshBuffers(resetLeafMeshKernel);
        BindLeafMeshBuffers(countLeafMeshVerticesKernel);
        BindLeafMeshBuffers(scanLeafMeshVertexOffsetsKernel);
        BindLeafMeshBuffers(buildVerticesKernel);

        BindLeafMeshBuffers(countLeafMeshIndicesKernel);
        BindLeafMeshBuffers(scanLeafMeshIndexOffsetsKernel);

        BindLeafMeshBuffers(buildXFacesKernel);
        BindLeafMeshBuffers(buildYFacesKernel);
        BindLeafMeshBuffers(buildZFacesKernel);

        BindLeafMeshBuffers(buildLeafBoundaryFacesKernel);

        BindLeafMeshBuffers(finalizeLeafMeshKernel);

        BindLeafMeshBuffers(buildCanonicalDecisionsKernel);
        BindLeafMeshBuffers(countCanonicalIndicesKernel);
        BindLeafMeshBuffers(buildCanonicalFacesKernel);

        BindMeshReadOnlyBuffers(
            countLeafMeshVerticesKernel,
            false,
            false,
            false
        );
        BindMeshReadOnlyBuffers(
            scanLeafMeshVertexOffsetsKernel,
            false,
            false,
            false
        );
        BindMeshReadOnlyBuffers(
            scanLeafMeshIndexOffsetsKernel,
            false,
            false,
            false
        );
        BindMeshReadOnlyBuffers(
            buildVerticesKernel,
            true,
            false,
            false
        );
        BindMeshReadOnlyBuffers(
            countLeafMeshIndicesKernel,
            true,
            true,
            true
        );
        BindMeshReadOnlyBuffers(
            buildXFacesKernel,
            true,
            true,
            false
        );
        BindMeshReadOnlyBuffers(
            buildYFacesKernel,
            true,
            true,
            false
        );
        BindMeshReadOnlyBuffers(
            buildZFacesKernel,
            true,
            true,
            false
        );
        BindMeshReadOnlyBuffers(
            buildLeafBoundaryFacesKernel,
            true,
            true,
            true
        );
        BindMeshReadOnlyBuffers(
            finalizeLeafMeshKernel,
            false,
            false,
            false
        );

        voxelDensityShader.SetBuffer(
            countLeafMeshIndicesKernel,
            "ActiveLeafMeshSlotReadBuffer",
            activeLeafMeshSlotBuffer
        );
        voxelDensityShader.SetBuffer(
            buildXFacesKernel,
            "ActiveLeafMeshSlotReadBuffer",
            activeLeafMeshSlotBuffer
        );
        voxelDensityShader.SetBuffer(
            buildYFacesKernel,
            "ActiveLeafMeshSlotReadBuffer",
            activeLeafMeshSlotBuffer
        );
        voxelDensityShader.SetBuffer(
            buildZFacesKernel,
            "ActiveLeafMeshSlotReadBuffer",
            activeLeafMeshSlotBuffer
        );

        voxelDensityShader.SetBuffer(
            buildNeighborTopologyKernel,
            "ActiveLeafNeighborTopologyBuffer",
            activeLeafNeighborTopologyBuffer
        );

        voxelDensityShader.SetBuffer(
            buildTransitionTopologyKernel,
            "ActiveLeafNeighborTopologyBuffer",
            activeLeafNeighborTopologyBuffer
        );

        voxelDensityShader.SetBuffer(
            buildTransitionTopologyKernel,
            "ActiveLeafTransitionTopologyBuffer",
            activeLeafTransitionTopologyBuffer
        );

        voxelDensityShader.SetBuffer(
            rebuildActiveLeavesKernel,
            "ActiveLeafMeshSlotBuffer",
            activeLeafMeshSlotBuffer
        );

        voxelDensityShader.SetBuffer(
            countLeafMeshIndicesKernel,
            "ActiveLeafMeshSlotBuffer",
            activeLeafMeshSlotBuffer
        );

        voxelDensityShader.SetBuffer(
            countLeafMeshIndicesKernel,
            "ActiveLeafNeighborTopologyBuffer",
            activeLeafNeighborTopologyBuffer
        );

        voxelDensityShader.SetBuffer(
            buildLeafBoundaryFacesKernel,
            "ActiveLeafMeshSlotBuffer",
            activeLeafMeshSlotBuffer
        );

        voxelDensityShader.SetBuffer(
            buildLeafBoundaryFacesKernel,
            "ActiveLeafNeighborTopologyBuffer",
            activeLeafNeighborTopologyBuffer
        );

        BindMeshReadOnlyBuffers(
            buildCanonicalDecisionsKernel,
            true,
            true,
            true
        );
        BindMeshReadOnlyBuffers(
            buildCanonicalFacesKernel,
            true,
            false,
            false
        );

        voxelDensityShader.SetBuffer(
            resetCanonicalBoundaryKernel,
            "CanonicalAuditBuffer",
            canonicalAuditBuffer
        );

        voxelDensityShader.SetBuffer(
            buildCanonicalDecisionsKernel,
            "CanonicalDecisionBuffer",
            canonicalDecisionBuffer
        );
        voxelDensityShader.SetBuffer(
            buildCanonicalDecisionsKernel,
            "CanonicalAuditBuffer",
            canonicalAuditBuffer
        );
        voxelDensityShader.SetBuffer(
            buildCanonicalDecisionsKernel,
            "ActiveLeafMeshSlotReadBuffer",
            activeLeafMeshSlotBuffer
        );

        voxelDensityShader.SetBuffer(
            countCanonicalIndicesKernel,
            "CanonicalDecisionBuffer",
            canonicalDecisionBuffer
        );
        voxelDensityShader.SetBuffer(
            countCanonicalIndicesKernel,
            "CanonicalAuditBuffer",
            canonicalAuditBuffer
        );

        voxelDensityShader.SetBuffer(
            buildCanonicalFacesKernel,
            "CanonicalDecisionBuffer",
            canonicalDecisionBuffer
        );
        voxelDensityShader.SetBuffer(
            buildCanonicalFacesKernel,
            "CanonicalAuditBuffer",
            canonicalAuditBuffer
        );

        BindDensityEditBuffer(buildCanonicalDecisionsKernel);
        BindDensityEditBuffer(buildCanonicalFacesKernel);
        BindDensityEditBuffer(countCanonicalIndicesKernel);

        BindDensityEditBuffer(countLeafMeshVerticesKernel);
        BindDensityEditBuffer(buildVerticesKernel);
        BindDensityEditBuffer(countLeafMeshIndicesKernel);
        BindDensityEditBuffer(buildXFacesKernel);
        BindDensityEditBuffer(buildYFacesKernel);
        BindDensityEditBuffer(buildZFacesKernel);
        BindDensityEditBuffer(buildLeafBoundaryFacesKernel);
    }

    private void BindDensityEditBuffer(int kernel)
    {
        voxelDensityShader.SetBuffer(
            kernel,
            "DensityEditBuffer",
            densityEditBuffer
        );
    }

    private void BindLeafMeshBuffers(
        int kernel
    )
    {
        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMeshInfoBuffer",
            activeLeafMeshInfoBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMeshVertexCounterBuffer",
            activeLeafMeshVertexCounterBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMeshIndexCounterBuffer",
            activeLeafMeshIndexCounterBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMeshVertexHashKeyBuffer",
            activeLeafMeshVertexHashKeyBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMeshVertexHashValueBuffer",
            activeLeafMeshVertexHashValueBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "MeshOverflowFlagsBuffer",
            meshOverflowFlagsBuffer
        );
    }

    private void BindMeshReadOnlyBuffers(
        int kernel,
        bool bindMeshInfo,
        bool bindVertexHash,
        bool bindBoundaryTopology
    )
    {
        voxelDensityShader.SetBuffer(
            kernel,
            "OctreeNodeReadBuffer",
            octreeNodeBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafReadBuffer",
            activeLeafBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafCountReadBuffer",
            activeLeafCountBuffer
        );

        if (bindMeshInfo)
        {
            voxelDensityShader.SetBuffer(
                kernel,
                "ActiveLeafMeshInfoReadBuffer",
                activeLeafMeshInfoBuffer
            );
        }

        if (bindVertexHash)
        {
            voxelDensityShader.SetBuffer(
                kernel,
                "ActiveLeafMeshVertexHashKeyReadBuffer",
                activeLeafMeshVertexHashKeyBuffer
            );

            voxelDensityShader.SetBuffer(
                kernel,
                "ActiveLeafMeshVertexHashValueReadBuffer",
                activeLeafMeshVertexHashValueBuffer
            );
        }

        if (bindBoundaryTopology)
        {
            voxelDensityShader.SetBuffer(
                kernel,
                "ActiveLeafMeshSlotReadBuffer",
                activeLeafMeshSlotBuffer
            );

            voxelDensityShader.SetBuffer(
                kernel,
                "ActiveLeafNeighborTopologyReadBuffer",
                activeLeafNeighborTopologyBuffer
            );
        }
    }

    private void BindCommonBuffers(
        int kernel
    )
    {

        voxelDensityShader.SetBuffer(
            kernel,
            "OctreeNodeBuffer",
            octreeNodeBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafBuffer",
            activeLeafBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "OctreeFreeNodeStack",
            octreeFreeNodeStack
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "OctreeFreeNodeCountBuffer",
            octreeFreeNodeCountBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafCountBuffer",
            activeLeafCountBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "HierarchyChangedCountBuffer",
            hierarchyChangedCountBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMinLodBuffer",
            activeLeafMinLodBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "ActiveLeafMaxLodBuffer",
            activeLeafMaxLodBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "VertexBuffer",
            vertexBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "NormalBuffer",
            normalBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "VertexValid",
            vertexValidBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "VertexCountBuffer",
            vertexCountBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "IndexBuffer",
            indexBuffer
        );

        voxelDensityShader.SetBuffer(
            kernel,
            "IndexCountBuffer",
            indexCountBuffer
        );
    }

    private void DispatchInitializeOctree()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            initializeOctreeKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchLodSelection()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            selectLodKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchBalance2To1()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            balanceOctree2To1Kernel,
            groups,
            1,
            1
        );
    }

    private void DispatchLodRequests()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            applyLodRequestsKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchMergeRequests()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            applyMergeRequestsKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchBuildNeighborLod()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            buildNeighborLodKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchBuildNeighborTopology()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            buildNeighborTopologyKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchBuildTransitionTopology()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            buildTransitionTopologyKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchResetActiveLeaves()
    {
        voxelDensityShader.Dispatch(
            resetActiveLeavesKernel,
            1,
            1,
            1
        );
    }

    private void DispatchRebuildActiveLeaves()
    {
        if (captureLock)
            return;

        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxOctreeNodes /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            rebuildActiveLeavesKernel,
            groups,
            1,
            1
        );

        BumpTopologyGeneration();
    }

#if UNITY_EDITOR
    // Stage 0C diagnostic: exhaustive canonical-segment audit.
    //
    // Diagnostic only. Reads production buffers and writes nothing that the
    // meshing path reads.
    public void DiagValidateQuadrants()
    {
        const int QA_COUNTERS = 64;
        const int QA_REC_W = 4;
        const int QA_MAX_RECORDS = 1048576;
        const int QA_TRACE_W = 16;
        const int QA_MAX_TRACES = 32768;

        const int IDX_RECORDS = 33;
        const int IDX_RECORD_OVERFLOW = 34;
        const int IDX_TRACES = 35;
        const int IDX_TRACE_OVERFLOW = 36;

        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
            "Assets/VoxelV2/ComputeShaders/V/VoxelQuadrantAudit.compute");

        if (shader == null)
        {
            LogDebug("[QuadAudit] shader not found");
            return;
        }

        int kernel = shader.FindKernel("CSValidateQuadrants");

        uint[] cnt = new uint[1];
        activeLeafCountBuffer.GetData(cnt, 0, 0, 1);
        int activeCount = Mathf.Min((int) cnt[0], maxActiveLeaves);

        uint[] leafData = new uint[Mathf.Max(1, activeCount * 6)];
        if (activeCount > 0)
            activeLeafBuffer.GetData(leafData, 0, 0, activeCount * 6);

        uint hash = 2166136261u;
        for (int i = 0; i < activeCount * 6; i++)
        {
            hash ^= leafData[i];
            hash *= 16777619u;
        }

        int rootSpan = DEFAULT_CHUNK_RESOLUTION << Mathf.Clamp(effectiveRootLod, 0, 20);

        LogDebug($"[QuadAudit] stage=0C snapshot leaves={activeCount} hash=0x{hash:X8}");
        LogDebug($"[QuadAudit] domain origin=({rootCanonicalOrigin.x},{rootCanonicalOrigin.y},{rootCanonicalOrigin.z}) " +
            $"span={rootSpan} rootLod={effectiveRootLod} cellCount={DEFAULT_CHUNK_RESOLUTION} " +
            $"base={BASE_LATTICE_SIZE} densityEdits={densityEditCount}");

        var audit = new GraphicsBuffer(GraphicsBuffer.Target.Structured, QA_COUNTERS, UINT_STRIDE);
        var records = new GraphicsBuffer(GraphicsBuffer.Target.Structured, QA_MAX_RECORDS * QA_REC_W, UINT_STRIDE);
        var traces = new GraphicsBuffer(GraphicsBuffer.Target.Structured, QA_MAX_TRACES * QA_TRACE_W, UINT_STRIDE);

        shader.SetInt("MaxActiveLeaves", maxActiveLeaves);
        shader.SetInt("MaxOctreeNodes", maxOctreeNodes);
        shader.SetInt("CellCount", DEFAULT_CHUNK_RESOLUTION);
        shader.SetFloat("Step", BASE_LATTICE_SIZE);
        shader.SetVector("PlanetCenter", activePlanetCenter);
        shader.SetFloat("PlanetRadius", activePlanetRadius);
        shader.SetInt("NoiseSeed", activeNoiseSeed);
        shader.SetFloat("NoiseFrequency", activeNoiseFrequency);
        shader.SetFloat("NoiseHeight", activeNoiseHeight);
        shader.SetInt("DensityEditCount", densityEditCount);
        shader.SetVector("DensityEditBoundsMin", densityEditBoundsMin);
        shader.SetVector("DensityEditBoundsMax", densityEditBoundsMax);

        shader.SetBuffer(kernel, "OctreeNodeReadBuffer", octreeNodeBuffer);
        shader.SetBuffer(kernel, "ActiveLeafReadBuffer", activeLeafBuffer);
        shader.SetBuffer(kernel, "ActiveLeafCountReadBuffer", activeLeafCountBuffer);
        shader.SetBuffer(kernel, "QuadrantAuditBuffer", audit);
        shader.SetBuffer(kernel, "QuadrantRecordBuffer", records);
        shader.SetBuffer(kernel, "QuadrantTraceBuffer", traces);

        if (densityEditBuffer != null)
            shader.SetBuffer(kernel, "DensityEditBuffer", densityEditBuffer);

        audit.SetData(new uint[QA_COUNTERS]);
        shader.Dispatch(kernel, Mathf.Max(1, (activeCount + 63) / 64), 1, 1);

        uint[] r = new uint[QA_COUNTERS];
        audit.GetData(r, 0, 0, QA_COUNTERS);

        int recordCount = r[IDX_RECORDS] > (uint) QA_MAX_RECORDS ? QA_MAX_RECORDS : (int) r[IDX_RECORDS];
        int traceCount = r[IDX_TRACES] > (uint) QA_MAX_TRACES ? QA_MAX_TRACES : (int) r[IDX_TRACES];

        uint[] rec = new uint[Mathf.Max(1, recordCount * QA_REC_W)];
        if (recordCount > 0)
            records.GetData(rec, 0, 0, recordCount * QA_REC_W);

        uint[] trc = new uint[Mathf.Max(1, traceCount * QA_TRACE_W)];
        if (traceCount > 0)
            traces.GetData(trc, 0, 0, traceCount * QA_TRACE_W);

        records.Release();
        traces.Release();
        audit.Release();

        LogDebug($"[QuadAudit] sweep segments={r[1]} probes={r[2]} records={r[IDX_RECORDS]} " +
            $"recordOverflow={r[IDX_RECORD_OVERFLOW]} traces={r[IDX_TRACES]} " +
            $"traceOverflow={r[IDX_TRACE_OVERFLOW]}");

        LogDebug($"[QuadAudit] probes face={r[4]} edge={r[5]} interior={r[6]} outside={r[7]} " +
            $"noLeaf={r[3]} noOverlap={r[8]} incident={r[9]} retried={r[16]} " +
            $"mixedLod={r[15]} probeSideBad={r[38]} minOffsetSlots={r[39]} nonFinite={r[37]}");

        LogDebug($"[QuadAudit] outsideProbes outOfBounds={r[17]} insideNoLeaf={r[18]} " +
            $"insidePerpOut={r[19]} insideMinOffset={r[20]} insideNoOverlap={r[21]}");

        LogDebug($"[QuadAudit] ringSegments r0={r[10]} r1={r[11]} r2={r[12]} r3={r[13]} r4={r[14]}");
        LogDebug($"[QuadAudit] incompleteSegments repeated={r[25]} domain={r[22]} internal={r[23]} " +
            $"unsupported={r[24]}");
        LogDebug($"[QuadAudit] signSegments ring1={r[26]} ring2={r[27]} ring3={r[28]} ring4={r[29]} " +
            $"noSign={r[30]} signInternalIncomplete={r[31]} signDomainIncomplete={r[32]}");

        string[] classNames = { "repeated", "domain", "internal", "unsupported" };

        for (int ring = 1; ring <= 3; ring++)
        {
            for (int cls = 0; cls < 4; cls++)
            {
                int b = 40 + (ring - 1) * 8 + cls * 2;
                LogDebug($"[QuadAudit] matrix ring={ring} class={classNames[cls]} " +
                    $"sign={r[b + 1]} noSign={r[b]}");
            }
        }

        // Canonical key: (start.x, start.y, start.z, axis, lod). Stride = 1 << lod.
        // The key fully determines the two endpoints, so different geometric
        // segments never share a key.
        var unique = new Dictionary<(int, int, int, int, int), uint>(Mathf.Max(16, recordCount));
        int conflicts = 0;

        for (int i = 0; i < recordCount; i++)
        {
            int b = i * QA_REC_W;
            var key = (
                (int) rec[b + 0],
                (int) rec[b + 1],
                (int) rec[b + 2],
                (int) (rec[b + 3] & 3u),
                (int) ((rec[b + 3] >> 2) & 31u));

            uint meta = rec[b + 3];

            if (unique.TryGetValue(key, out uint previous))
            {
                if (previous != meta) conflicts++;
            }
            else
            {
                unique.Add(key, meta);
            }
        }

        int[] ringHist = new int[5];
        int[] classHist = new int[5];
        int[] signByRing = new int[5];
        int[] signMatrix = new int[24];
        int signRepeated = 0;
        int signInternalIncomplete = 0;
        int signDomainIncomplete = 0;
        int signUnsupportedIncomplete = 0;

        foreach (var pair in unique)
        {
            uint meta = pair.Value;
            int ring = Mathf.Clamp((int) ((meta >> 7) & 7u), 0, 4);
            int cls = Mathf.Clamp((int) ((meta >> 10) & 7u), 0, 4);
            bool sign = ((meta >> 13) & 1u) != 0u;

            ringHist[ring]++;

            if (ring < 4)
            {
                classHist[cls]++;

                int clsIndex = cls == 1 ? 0 : (cls == 2 ? 1 : (cls == 3 ? 2 : 3));
                signMatrix[(ring - 1) * 8 + clsIndex * 2 + (sign ? 1 : 0)]++;

                if (sign)
                {
                    if (cls == 3) signInternalIncomplete++;
                    else if (cls == 2) signDomainIncomplete++;
                    else if (cls == 4) signUnsupportedIncomplete++;
                    else signRepeated++;
                }
            }

            if (sign) signByRing[ring]++;
        }

        int duplicates = recordCount - unique.Count;

        int[] lodHist = new int[24];
        foreach (var key in unique.Keys)
            lodHist[Mathf.Clamp(key.Item5, 0, 23)]++;

        int coarseSegments = 0;
        int coarseCoveredByFiner = 0;
        int coarseWithBothHalves = 0;
        int coarseSignMismatch = 0;

        foreach (var pair in unique)
        {
            var key = pair.Key;
            int lod = key.Item5;

            if (lod <= 0) continue;

            coarseSegments++;

            bool signCoarse = ((pair.Value >> 13) & 1u) != 0u;

            int half = 1 << (lod - 1);
            int fx = key.Item1;
            int fy = key.Item2;
            int fz = key.Item3;

            if (key.Item4 == 0) fx += half;
            else if (key.Item4 == 1) fy += half;
            else fz += half;

            bool firstHalf = unique.TryGetValue(
                (key.Item1, key.Item2, key.Item3, key.Item4, lod - 1), out uint meta0);
            bool secondHalf = unique.TryGetValue(
                (fx, fy, fz, key.Item4, lod - 1), out uint meta1);

            if (firstHalf || secondHalf) coarseCoveredByFiner++;

            if (firstHalf && secondHalf)
            {
                coarseWithBothHalves++;

                bool sign0 = ((meta0 >> 13) & 1u) != 0u;
                bool sign1 = ((meta1 >> 13) & 1u) != 0u;

                // A coarse segment crosses if and only if exactly one of its
                // two halves crosses.
                if (signCoarse != (sign0 != sign1)) coarseSignMismatch++;
            }
        }

        var lodText = new List<string>();
        for (int lod = 0; lod < 24; lod++)
            if (lodHist[lod] > 0) lodText.Add($"lod{lod}={lodHist[lod]}");

        LogDebug($"[QuadAudit] unique byLod {string.Join(" ", lodText)}");

        var perPath = new Dictionary<(int, int, int, int), HashSet<int>>();
        foreach (var key in unique.Keys)
        {
            var path = (key.Item1, key.Item2, key.Item3, key.Item4);
            if (!perPath.TryGetValue(path, out HashSet<int> set))
            {
                set = new HashSet<int>();
                perPath.Add(path, set);
            }

            set.Add(key.Item5);
        }

        int sharedEndpointDifferentStride = 0;
        foreach (var set in perPath.Values)
            if (set.Count > 1) sharedEndpointDifferentStride++;

        LogDebug($"[QuadAudit] unique segments={unique.Count} duplicates={duplicates} " +
            $"duplicateFieldConflicts={conflicts}");
        LogDebug($"[QuadAudit] unique ring hist r0={ringHist[0]} r1={ringHist[1]} r2={ringHist[2]} " +
            $"r3={ringHist[3]} r4={ringHist[4]}");
        LogDebug($"[QuadAudit] unique incomplete repeated={classHist[1]} domain={classHist[2]} " +
            $"internal={classHist[3]} unsupported={classHist[4]}");
        LogDebug($"[QuadAudit] unique sign ring1={signByRing[1]} ring2={signByRing[2]} " +
            $"ring3={signByRing[3]} ring4={signByRing[4]} ring0={signByRing[0]}");
        LogDebug($"[QuadAudit] unique sign incomplete repeated={signRepeated} " +
            $"internal={signInternalIncomplete} domain={signDomainIncomplete} " +
            $"unsupported={signUnsupportedIncomplete}");
        LogDebug($"[QuadAudit] coherence coarseSegments={coarseSegments} " +
            $"coarseCoveredByFiner={coarseCoveredByFiner} coarseWithBothHalves={coarseWithBothHalves} " +
            $"coarseSignMismatch={coarseSignMismatch} " +
            $"pathsWithSeveralStrides={sharedEndpointDifferentStride} " +
            $"uniquePaths={perPath.Count}");

        // Retry arithmetic per stride, in doubled and canonical units.
        for (int lod = 0; lod <= 5; lod++)
        {
            int stride = 1 << lod;
            var seq = new List<int>();
            int off = Mathf.Max(2, stride);

            while (true)
            {
                seq.Add(off);
                if (off <= 2) break;
                off = Mathf.Max(2, off >> 1);
            }

            var canonical = seq.ConvertAll(v => v / 2);
            LogDebug($"[QuadAudit] retry stride={stride} doubled=[{string.Join(",", seq)}] " +
                $"canonical=[{string.Join(",", canonical)}]");
        }

        // Compact trace of internal incomplete rings.
        int internalTraces = 0;
        int loggedTraces = 0;

        for (int i = 0; i < traceCount; i++)
        {
            int b = i * QA_TRACE_W;
            uint meta = trc[b + 3];

            int ring = (int) ((meta >> 7) & 7u);
            int cls = (int) ((meta >> 10) & 7u);

            if (cls != 3) continue;

            internalTraces++;

            if (loggedTraces >= 20) continue;
            loggedTraces++;

            int axis = (int) (meta & 3u);
            int lod = (int) ((meta >> 2) & 31u);
            bool sign = ((meta >> 13) & 1u) != 0u;
            uint outside = (meta >> 14) & 15u;

            var cells = new HashSet<(int, int, int)>();
            int repeated = 0;

            for (int s = 0; s < 4; s++)
            {
                uint cellWord = trc[b + 9 + s];
                if (cellWord == 0xFFFFFFFFu) continue;

                var cell = (
                    (int) (cellWord & 0xFFu),
                    (int) ((cellWord >> 8) & 0xFFu),
                    (int) ((cellWord >> 16) & 0xFFu));

                if (!cells.Add(cell)) repeated++;
            }

            LogDebug($"[QuadAudit] trace seg=({(int) trc[b]},{(int) trc[b + 1]},{(int) trc[b + 2]}) " +
                $"axis={axis} stride={1 << lod} ring={ring} sign={(sign ? 1 : 0)} outside=0x{outside:X} " +
                $"repeatedCells={repeated}");

            for (int s = 0; s < 4; s++)
            {
                uint leaf = trc[b + 5 + s];
                uint cellWord = trc[b + 9 + s];

                if (leaf == 0xFFFFFFFFu)
                {
                    LogDebug($"[QuadAudit]   q{s} failReason={(cellWord >> 29) & 7u}");
                }
                else
                {
                    LogDebug($"[QuadAudit]   q{s} leaf={leaf} lod={(cellWord >> 24) & 31u} " +
                        $"cell=({cellWord & 0xFFu},{(cellWord >> 8) & 0xFFu},{(cellWord >> 16) & 0xFFu})");
                }
            }
        }

        LogDebug($"[QuadAudit] internalIncompleteTraces={internalTraces} logged={loggedTraces}");
    }

    // Stage 0D diagnostic: interior face rows of every leaf face plane.
    //
    // Diagnostic only. Reads production buffers and writes nothing that the
    // meshing path reads.
    public void DiagValidateFaceRows()
    {
        const int QA_COUNTERS = 64;
        const int QA_REC_W = 16;
        const int QA_MAX_RECORDS = 131072;
        const int QA_FACE_SEGMENTS = 11904;
        const int QA_CHUNK = 64;

        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
            "Assets/VoxelV2/ComputeShaders/V/VoxelFaceRowAudit.compute");

        if (shader == null)
        {
            LogDebug("[FaceRowAudit] shader not found");
            return;
        }

        int kernel = shader.FindKernel("CSValidateFaceRows");

        uint[] cnt = new uint[1];
        activeLeafCountBuffer.GetData(cnt, 0, 0, 1);
        int activeCount = Mathf.Min((int) cnt[0], maxActiveLeaves);

        uint[] leafData = new uint[Mathf.Max(1, activeCount * 6)];
        if (activeCount > 0)
            activeLeafBuffer.GetData(leafData, 0, 0, activeCount * 6);

        uint hash = 2166136261u;
        for (int i = 0; i < activeCount * 6; i++)
        {
            hash ^= leafData[i];
            hash *= 16777619u;
        }

        int interiorRows = DEFAULT_CHUNK_RESOLUTION - 1;

        LogDebug($"[FaceRowAudit] stage=0D snapshot leaves={activeCount} hash=0x{hash:X8}");
        LogDebug($"[FaceRowAudit] domain faces=6 edgeAxes=2 interiorRows=1..{interiorRows} " +
            $"positions=0..{DEFAULT_CHUNK_RESOLUTION - 1} perLeaf={QA_FACE_SEGMENTS} " +
            $"fullCandidates={activeCount * QA_FACE_SEGMENTS}");

        var audit = new GraphicsBuffer(GraphicsBuffer.Target.Structured, QA_COUNTERS, UINT_STRIDE);
        var records = new GraphicsBuffer(GraphicsBuffer.Target.Structured, QA_MAX_RECORDS * QA_REC_W, UINT_STRIDE);

        shader.SetInt("MaxActiveLeaves", maxActiveLeaves);
        shader.SetInt("MaxOctreeNodes", maxOctreeNodes);
        shader.SetInt("CellCount", DEFAULT_CHUNK_RESOLUTION);
        shader.SetFloat("Step", BASE_LATTICE_SIZE);
        shader.SetVector("PlanetCenter", activePlanetCenter);
        shader.SetFloat("PlanetRadius", activePlanetRadius);
        shader.SetInt("NoiseSeed", activeNoiseSeed);
        shader.SetFloat("NoiseFrequency", activeNoiseFrequency);
        shader.SetFloat("NoiseHeight", activeNoiseHeight);
        shader.SetInt("DensityEditCount", densityEditCount);
        shader.SetVector("DensityEditBoundsMin", densityEditBoundsMin);
        shader.SetVector("DensityEditBoundsMax", densityEditBoundsMax);

        shader.SetBuffer(kernel, "OctreeNodeReadBuffer", octreeNodeBuffer);
        shader.SetBuffer(kernel, "ActiveLeafReadBuffer", activeLeafBuffer);
        shader.SetBuffer(kernel, "ActiveLeafCountReadBuffer", activeLeafCountBuffer);
        shader.SetBuffer(kernel, "FaceRowAuditBuffer", audit);
        shader.SetBuffer(kernel, "FaceRowRecordBuffer", records);

        if (densityEditBuffer != null)
            shader.SetBuffer(kernel, "DensityEditBuffer", densityEditBuffer);

        audit.SetData(new uint[QA_COUNTERS]);

        int groupsX = (QA_FACE_SEGMENTS + 63) / 64;

        for (int begin = 0; begin < activeCount; begin += QA_CHUNK)
        {
            int chunkRows = Mathf.Min(QA_CHUNK, activeCount - begin);
            shader.SetInt("QuadrantAuditLeafBegin", begin);
            shader.SetInt("QuadrantAuditLeafChunk", QA_CHUNK);
            shader.Dispatch(kernel, groupsX, chunkRows, 1);
        }

        uint[] r = new uint[QA_COUNTERS];
        audit.GetData(r, 0, 0, QA_COUNTERS);

        int recordCount = r[34] > (uint) QA_MAX_RECORDS ? QA_MAX_RECORDS : (int) r[34];
        uint[] rec = new uint[Mathf.Max(1, recordCount * QA_REC_W)];
        if (recordCount > 0)
            records.GetData(rec, 0, 0, recordCount * QA_REC_W);

        records.Release();
        audit.Release();

        LogDebug($"[FaceRowAudit] segments={r[1]} probes={r[2]} records={r[34]} " +
            $"recordOverflow={r[35]} skippedEqualFace={r[36]} negFaceOtherLod={r[38]} " +
            $"negFaceMissing={r[37]}");
        LogDebug($"[FaceRowAudit] probes face={r[4]} edge={r[5]} interior={r[6]} outside={r[7]} " +
            $"noLeaf={r[3]} noOverlap={r[8]} incident={r[9]} retried={r[16]} " +
            $"mixedLod={r[15]} probeSideBad={r[39]} nonFinite={r[56]}");
        LogDebug($"[FaceRowAudit] outsideProbes outOfBounds={r[17]} insideNoLeaf={r[18]} " +
            $"insidePerpOut={r[19]} insideMinOffset={r[20]} insideNoOverlap={r[21]}");
        LogDebug($"[FaceRowAudit] ringSegments r0={r[10]} r1={r[11]} r2={r[12]} r3={r[13]} " +
            $"r4={r[14]} fourDistinct={r[57]}");
        LogDebug($"[FaceRowAudit] classes repeated={r[25]} domain={r[22]} internal={r[23]} " +
            $"unsupported={r[24]}");
        LogDebug($"[FaceRowAudit] signSegments r1={r[26]} r2={r[27]} r3={r[28]} r4={r[29]} " +
            $"noSign={r[30]} signRepeated={r[33]} signInternal={r[31]} signDomain={r[32]}");

        var patternText = new List<string>();
        for (int p = 0; p < 16; p++)
            if (r[40 + p] > 0)
                patternText.Add($"0x{p:X}={r[40 + p]}");

        LogDebug($"[FaceRowAudit] repeatPatterns {string.Join(" ", patternText)}");

        int signTotal = 0;
        int signCompleteDistinct = 0;
        int signRepeatedTriangle = 0;
        int signRepeatedDegenerate = 0;
        int signRepeatedOther = 0;
        int signIncomplete = 0;
        int signMissingVertex = 0;

        var signKeys = new Dictionary<(int, int, int, int, int), byte>();

        int examples = 0;

        int[] slotLeaf = new int[4];
        int[] slotCellX = new int[4];
        int[] slotCellY = new int[4];
        int[] slotCellZ = new int[4];
        int[] slotVertex = new int[4];

        for (int i = 0; i < recordCount; i++)
        {
            int b = i * QA_REC_W;
            uint meta = rec[b + 3];

            if (((meta >> 13) & 1u) == 0u) continue;

            int axis = (int) (meta & 3u);
            int lod = (int) ((meta >> 2) & 31u);

            signTotal++;

            int present = 0;
            int withVertex = 0;

            for (int s = 0; s < 4; s++)
            {
                int baseIndex = b + 4 + s * 3;
                uint leaf = rec[baseIndex + 0];
                uint packed = rec[baseIndex + 1];

                slotLeaf[s] = leaf == 0xFFFFFFFFu ? -1 : (int) leaf;
                slotCellX[s] = (int) (packed & 0xFFu);
                slotCellY[s] = (int) ((packed >> 8) & 0xFFu);
                slotCellZ[s] = (int) ((packed >> 16) & 0xFFu);
                slotVertex[s] = (int) rec[baseIndex + 2];

                if (slotLeaf[s] >= 0)
                {
                    present++;
                    if (slotVertex[s] != 0) withVertex++;
                }
            }

            bool diagonal = false;
            bool adjacent = false;

            for (int a = 0; a < 4; a++)
            {
                for (int c = a + 1; c < 4; c++)
                {
                    if (slotLeaf[a] < 0 || slotLeaf[a] != slotLeaf[c]) continue;
                    if (slotCellX[a] != slotCellX[c] ||
                        slotCellY[a] != slotCellY[c] ||
                        slotCellZ[a] != slotCellZ[c]) continue;

                    int gap = c - a;

                    // Gap 2 is the diagonal across the segment, gap 1 or 3 is
                    // the neighbouring slot in the cyclic order.
                    if (gap == 2) diagonal = true;
                    else adjacent = true;
                }
            }

            if (present == 4 && !diagonal && !adjacent)
            {
                signCompleteDistinct++;
            }
            else if (present == 4 && diagonal)
            {
                signRepeatedDegenerate++;
            }
            else if (present == 4 && adjacent)
            {
                signRepeatedTriangle++;
            }
            else if (present == 4)
            {
                signRepeatedOther++;
            }
            else
            {
                signIncomplete++;
            }

            if (withVertex < present)
                signMissingVertex++;

            int sx = (int) rec[b + 0];

            if ((diagonal || adjacent) && examples < 10)
            {
                examples++;

                var slotText = new List<string>();

                for (int s = 0; s < 4; s++)
                {
                    if (slotLeaf[s] < 0)
                        slotText.Add($"q{s}=fail");
                    else
                        slotText.Add($"q{s}=L{slotLeaf[s]}({slotCellX[s]},{slotCellY[s]},{slotCellZ[s]})v{slotVertex[s]}");
                }

                LogDebug($"[FaceRowAudit] example seg=({sx},{(int) rec[b + 1]},{(int) rec[b + 2]}) " +
                    $"axis={axis} stride={1 << lod} present={present} diagonal={diagonal} " +
                    $"adjacent={adjacent} {string.Join(" ", slotText)}");
            }
            int sy = (int) rec[b + 1];
            int sz = (int) rec[b + 2];

            if (!signKeys.ContainsKey((sx, sy, sz, axis, lod)))
                signKeys.Add((sx, sy, sz, axis, lod), (byte) present);
        }

        LogDebug($"[FaceRowAudit] signRecords total={signTotal} completeDistinct={signCompleteDistinct} " +
            $"repeatedTriangle={signRepeatedTriangle} repeatedDegenerate={signRepeatedDegenerate} " +
            $"repeatedOther={signRepeatedOther} incomplete={signIncomplete} " +
            $"missingVertex={signMissingVertex}");

        int coarseSign = 0;
        int coarseWithFinerCrossing = 0;

        foreach (var key in signKeys.Keys)
        {
            int lod = key.Item5;
            if (lod <= 0) continue;

            coarseSign++;

            int half = 1 << (lod - 1);
            int fx = key.Item1;
            int fy = key.Item2;
            int fz = key.Item3;

            if (key.Item4 == 0) fx += half;
            else if (key.Item4 == 1) fy += half;
            else fz += half;

            bool first = signKeys.ContainsKey((key.Item1, key.Item2, key.Item3, key.Item4, lod - 1));
            bool second = signKeys.ContainsKey((fx, fy, fz, key.Item4, lod - 1));

            if (first || second) coarseWithFinerCrossing++;
        }

        LogDebug($"[FaceRowAudit] ownership signCoarse={coarseSign} " +
            $"coarseWithFinerCrossing={coarseWithFinerCrossing} uniqueSignSegments={signKeys.Count}");
        LogDebug("[FaceRowAudit] countBuild crossCheck=unavailable " +
            "(production Count and Build do not expose per-edge ring decisions)");
    }

    // Shadow check: canonical boundary decisions, compared with the active
    // production boundary path. Nothing here feeds Count or Build.
    public void DiagBuildBoundaryDecisions()
    {
        const int DEC_COUNTERS = 48;
        const int DEC_REC_W = 16;
        const int DEC_MAX_RECORDS = 262144;
        const int DEC_PER_LEAF = 12672;
        const int DEC_CHUNK = 64;

        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
            "Assets/VoxelV2/ComputeShaders/V/VoxelBoundaryDecision.compute");

        if (shader == null)
        {
            LogDebug("[Decision] shader not found");
            return;
        }

        int kernel = shader.FindKernel("CSBuildBoundaryDecisions");

        uint[] cnt = new uint[1];
        activeLeafCountBuffer.GetData(cnt, 0, 0, 1);
        int activeCount = Mathf.Min((int) cnt[0], maxActiveLeaves);

        uint[] leafData = new uint[Mathf.Max(1, activeCount * 6)];
        if (activeCount > 0)
            activeLeafBuffer.GetData(leafData, 0, 0, activeCount * 6);

        uint hash = 2166136261u;
        for (int i = 0; i < activeCount * 6; i++)
        {
            hash ^= leafData[i];
            hash *= 16777619u;
        }

        LogDebug($"[Decision] snapshot leaves={activeCount} hash=0x{hash:X8} " +
            $"perLeaf={DEC_PER_LEAF} shadow=1");

        const int DEC_MISSING_MAX = 16384;

        var audit = new GraphicsBuffer(GraphicsBuffer.Target.Structured, DEC_COUNTERS, UINT_STRIDE);
        var records = new GraphicsBuffer(GraphicsBuffer.Target.Structured, DEC_MAX_RECORDS * DEC_REC_W, UINT_STRIDE);
        var missing = new GraphicsBuffer(GraphicsBuffer.Target.Structured, DEC_MISSING_MAX * 4, UINT_STRIDE);
        var ringLow = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 8192 * 20, UINT_STRIDE);

        shader.SetInt("MaxActiveLeaves", maxActiveLeaves);
        shader.SetInt("MaxOctreeNodes", maxOctreeNodes);
        shader.SetInt("CellCount", DEFAULT_CHUNK_RESOLUTION);
        shader.SetInt("MeshVertexHashCapacity", meshVertexHashCapacity);
        shader.SetFloat("Step", BASE_LATTICE_SIZE);
        shader.SetVector("PlanetCenter", activePlanetCenter);
        shader.SetFloat("PlanetRadius", activePlanetRadius);
        shader.SetInt("NoiseSeed", activeNoiseSeed);
        shader.SetFloat("NoiseFrequency", activeNoiseFrequency);
        shader.SetFloat("NoiseHeight", activeNoiseHeight);
        shader.SetInt("DensityEditCount", densityEditCount);

        shader.SetBuffer(kernel, "OctreeNodeReadBuffer", octreeNodeBuffer);
        shader.SetBuffer(kernel, "ActiveLeafReadBuffer", activeLeafBuffer);
        shader.SetBuffer(kernel, "ActiveLeafCountReadBuffer", activeLeafCountBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshSlotReadBuffer", activeLeafMeshSlotBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshVertexHashKeyReadBuffer", activeLeafMeshVertexHashKeyBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshVertexHashValueReadBuffer", activeLeafMeshVertexHashValueBuffer);
        shader.SetInt("DecisionRecordCapacity", DEC_MAX_RECORDS);
        shader.SetInt("DecisionSkipCubeDup", 1);

        shader.SetBuffer(kernel, "DecisionAuditBuffer", audit);
        shader.SetBuffer(kernel, "DecisionRecordBuffer", records);
        shader.SetBuffer(kernel, "DecisionMissingRegionBuffer", missing);
        shader.SetBuffer(kernel, "DecisionRingLowBuffer", ringLow);

        if (densityEditBuffer != null)
            shader.SetBuffer(kernel, "DensityEditBuffer", densityEditBuffer);

        audit.SetData(new uint[DEC_COUNTERS]);

        int groupsX = (DEC_PER_LEAF + 63) / 64;

        for (int begin = 0; begin < activeCount; begin += DEC_CHUNK)
        {
            int rows = Mathf.Min(DEC_CHUNK, activeCount - begin);
            shader.SetInt("DecisionLeafBegin", begin);
            shader.SetInt("DecisionLeafChunk", DEC_CHUNK);
            shader.Dispatch(kernel, groupsX, rows, 1);
        }

        uint[] r = new uint[DEC_COUNTERS];
        audit.GetData(r, 0, 0, DEC_COUNTERS);

        int recordCount = r[14] > (uint) DEC_MAX_RECORDS ? DEC_MAX_RECORDS : (int) r[14];
        uint[] rec = new uint[Mathf.Max(1, recordCount * DEC_REC_W)];
        if (recordCount > 0)
            records.GetData(rec, 0, 0, recordCount * DEC_REC_W);

        int missingSlotCount = r[30] > (uint) DEC_MISSING_MAX ? DEC_MISSING_MAX : (int) r[30];
        uint[] regionRefs = new uint[Mathf.Max(1, missingSlotCount * 4)];
        if (missingSlotCount > 0)
            missing.GetData(regionRefs, 0, 0, missingSlotCount * 4);

        int ringLowCount = r[32] > 8192u ? 8192 : (int) r[32];
        uint[] low = new uint[Mathf.Max(1, ringLowCount * 20)];
        if (ringLowCount > 0)
            ringLow.GetData(low, 0, 0, ringLowCount * 20);

        ringLow.Release();
        missing.Release();
        records.Release();
        audit.Release();

        var regionMap = new Dictionary<(uint, uint, uint, uint), int>();
        int sharedRegions = 0;
        int maxRefs = 0;

        for (int i = 0; i < missingSlotCount; i++)
        {
            var key = (regionRefs[i * 4 + 0], regionRefs[i * 4 + 1],
                regionRefs[i * 4 + 2], regionRefs[i * 4 + 3]);

            regionMap.TryGetValue(key, out int refs);
            refs++;
            regionMap[key] = refs;

            if (refs > maxRefs) maxRefs = refs;
        }

        foreach (var pair in regionMap)
            if (pair.Value > 1) sharedRegions++;

        LogDebug($"[Decision] missing slots={missingSlotCount} regionOverflow={r[31]} " +
            $"uniqueRegions={regionMap.Count} sharedRegions={sharedRegions} maxRefsPerRegion={maxRefs}");

        long productionIndices = 0;
        uint[] leafIndexCounts = new uint[Mathf.Max(1, activeCount)];
        if (activeCount > 0)
        {
            activeLeafMeshIndexCounterBuffer.GetData(leafIndexCounts, 0, 0, activeCount);
            for (int i = 0; i < activeCount; i++)
                productionIndices += leafIndexCounts[i];
        }

        LogDebug($"[Decision] segments={r[1]} sign={r[2]} owners={r[12]} notOwner={r[13]} " +
            $"decisions={r[14]} overflow={r[15]} unowned={r[28]} ownerFallback={r[21]}");
        LogDebug($"[Decision] rings r1={r[3]} r2={r[4]} r3={r[5]} r4={r[6]} " +
            $"diagonalRepeat={r[7]} adjacentRepeat={r[8]} domainSlot={r[11]} " +
            $"coarseFine={r[10]} missingVertex={r[9]}");
        LogDebug($"[Decision] polygons triangle={r[22]} quad={r[23]} ring3Complete={r[25]} " +
            $"ring4Complete={r[26]} zeroArea={r[29]} ring2Unsupported={r[16]} " +
            $"nonFinite={r[27]}");
        LogDebug($"[Decision] indices decisionTotal={r[24]} productionTotal={productionIndices} " +
            "note=notConsumedByCountOrBuildYet");

        var seen = new Dictionary<(int, int, int, int, int), (uint owner, uint meta)>();
        int duplicates = 0;
        int ownerConflicts = 0;
        int payloadConflicts = 0;
        int withPolygon = 0;
        int missingVertexRecords = 0;

        for (int i = 0; i < recordCount; i++)
        {
            int b = i * DEC_REC_W;
            uint meta = rec[b + 3];

            var key = (
                (int) rec[b + 0],
                (int) rec[b + 1],
                (int) rec[b + 2],
                (int) (meta & 3u),
                (int) ((meta >> 2) & 31u));

            uint owner = rec[b + 4];

            if ((rec[b + 6] & 1u) != 0u)
                missingVertexRecords++;

            if (((meta >> 12) & 3u) != 0u)
                withPolygon++;

            if (seen.TryGetValue(key, out var previous))
            {
                duplicates++;

                if (previous.owner != owner)
                    ownerConflicts++;

                if (previous.meta != meta)
                    payloadConflicts++;
            }
            else
            {
                seen.Add(key, (owner, meta));
            }
        }

        LogDebug($"[Decision] shadow uniqueKeys={seen.Count} duplicates={duplicates} " +
            $"ownerConflicts={ownerConflicts} payloadConflicts={payloadConflicts} " +
            $"withPolygon={withPolygon} missingVertexRecords={missingVertexRecords}");
        LogDebug($"[Decision] dedup skippedCubeEdgeDuplicates={r[34]} ringLowTraces={r[32]} " +
            $"ringLowOverflow={r[33]}");

        // Per canonical key: discoveries and emitted records.
        var perKey = new Dictionary<(int, int, int, int, int), (int disc, int emit)>();

        for (int i = 0; i < recordCount; i++)
        {
            int b = i * DEC_REC_W;
            uint meta = rec[b + 3];

            var key = ((int) rec[b + 0], (int) rec[b + 1], (int) rec[b + 2],
                (int) (meta & 3u), (int) ((meta >> 2) & 31u));

            bool notOwner = (rec[b + 6] & 32u) != 0u;

            perKey.TryGetValue(key, out var v);
            perKey[key] = (v.disc + 1, v.emit + (notOwner ? 0 : 1));
        }

        int[] byDisc = new int[5];
        int[] byEmit = new int[4];
        int multiEmit = 0;
        int zeroEmit = 0;

        foreach (var pair in perKey)
        {
            byDisc[Mathf.Min(pair.Value.disc, 4)]++;
            byEmit[Mathf.Min(pair.Value.emit, 3)]++;

            if (pair.Value.emit > 1) multiEmit++;
            if (pair.Value.emit == 0) zeroEmit++;
        }

        LogDebug($"[Decision] perKey keys={perKey.Count} disc1={byDisc[1]} disc2={byDisc[2]} " +
            $"disc3={byDisc[3]} disc4={byDisc[4]} emit0={zeroEmit} emit1={byEmit[1]} " +
            $"emit2={byEmit[2]} emit3={byEmit[3]} multiEmit={multiEmit}");

        var groups = new Dictionary<string, int>();
        var groupExample = new Dictionary<string, string>();

        for (int i = 0; i < ringLowCount; i++)
        {
            int b = i * 20;
            uint meta = low[b + 3];

            int axis = (int) (meta & 3u);
            int lod = (int) ((meta >> 2) & 31u);
            int distinct = (int) ((meta >> 7) & 7u);
            bool isOwner = ((meta >> 10) & 1u) != 0u;
            bool fallback = ((meta >> 11) & 1u) != 0u;
            uint outside = low[b + 5];

            var slotText = new List<string>();
            int vertexCount = 0;

            for (int s = 0; s < 4; s++)
            {
                uint leaf = low[b + 6 + s];
                uint word = low[b + 14 + s];

                if (leaf == 0xFFFFFFFFu)
                {
                    slotText.Add("none");
                    continue;
                }

                int slotLod = (int) (word & 0xFFu);
                bool hasVertex = ((word >> 8) & 1u) != 0u;
                if (hasVertex) vertexCount++;

                string rel = slotLod == lod ? "=" : (slotLod > lod ? ">" : "<");
                slotText.Add($"{rel}{slotLod - lod}{(hasVertex ? "v" : "V")}");
            }

            string group = $"ring{distinct} lod{lod} slots[{string.Join(",", slotText)}] " +
                $"out{outside} fb{(fallback ? 1 : 0)} own{(isOwner ? 1 : 0)}";

            groups.TryGetValue(group, out int count);
            groups[group] = count + 1;

            if (!groupExample.ContainsKey(group))
            {
                groupExample[group] = $"seg=({(int) low[b]},{(int) low[b + 1]},{(int) low[b + 2]}) " +
                    $"axis={axis} stride={1 << lod} verts={vertexCount}";
            }
        }

        var ordered = new List<KeyValuePair<string, int>>(groups);
        ordered.Sort((a, b) => b.Value.CompareTo(a.Value));

        int shownGroups = 0;

        foreach (var pair in ordered)
        {
            if (shownGroups >= 12) break;
            shownGroups++;

            LogDebug($"[Decision] ringLow group count={pair.Value} {pair.Key} " +
                $"eg:{groupExample[pair.Key]}");
        }

        // A/B: independent integer geometry for every ring 1/2 trace.
        var nodeToSlot = new Dictionary<uint, int>();
        for (int l = 0; l < activeCount; l++)
            nodeToSlot[leafData[l * 6]] = l;

        int gpuMatched = 0, probeMissedTotal = 0, probeExtraTotal = 0, expectedEmpty = 0;
        int shownTrace = 0;
        int[] segMinA = new int[3];
        int[] segMaxA = new int[3];
        int[] cellMinA = new int[3];
        int[] segP = new int[3];

        for (int i = 0; i < ringLowCount; i++)
        {
            int b = i * 20;
            uint meta = low[b + 3];

            int axis = (int) (meta & 3u);
            int lod = (int) ((meta >> 2) & 31u);
            int stride = 1 << lod;

            segP[0] = (int) low[b];
            segP[1] = (int) low[b + 1];
            segP[2] = (int) low[b + 2];

            for (int a = 0; a < 3; a++)
            {
                segMinA[a] = segP[a];
                segMaxA[a] = segP[a];
            }

            segMaxA[axis] += stride;

            var expected = new List<(int slot, int cx, int cy, int cz)>();

            for (int l = 0; l < activeCount; l++)
            {
                int nb = l * 6;
                int leafLod = (int) leafData[nb + 1];
                int t = 1 << Mathf.Clamp(leafLod, 0, 20);
                int ox = (int) leafData[nb + 2];
                int oy = (int) leafData[nb + 3];
                int oz = (int) leafData[nb + 4];
                int span = DEFAULT_CHUNK_RESOLUTION * t;

                if (segMaxA[0] < ox || segMinA[0] > ox + span) continue;
                if (segMaxA[1] < oy || segMinA[1] > oy + span) continue;
                if (segMaxA[2] < oz || segMinA[2] > oz + span) continue;

                int lo0 = Mathf.Clamp((segMinA[0] - ox) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);
                int hi0 = Mathf.Clamp((segMaxA[0] - ox) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);
                int lo1 = Mathf.Clamp((segMinA[1] - oy) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);
                int hi1 = Mathf.Clamp((segMaxA[1] - oy) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);
                int lo2 = Mathf.Clamp((segMinA[2] - oz) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);
                int hi2 = Mathf.Clamp((segMaxA[2] - oz) / t, 0, DEFAULT_CHUNK_RESOLUTION - 1);

                for (int cx = lo0; cx <= hi0; cx++)
                {
                    for (int cy = lo1; cy <= hi1; cy++)
                    {
                        for (int cz = lo2; cz <= hi2; cz++)
                        {
                            cellMinA[0] = ox + cx * t;
                            cellMinA[1] = oy + cy * t;
                            cellMinA[2] = oz + cz * t;

                            bool perpOk = true;

                            for (int a = 0; a < 3; a++)
                            {
                                if (a == axis) continue;
                                if (segP[a] < cellMinA[a] || segP[a] > cellMinA[a] + t)
                                    perpOk = false;
                            }

                            bool overlapOk =
                                cellMinA[axis] <= segP[axis] + stride &&
                                cellMinA[axis] + t >= segP[axis];

                            if (perpOk && overlapOk)
                                expected.Add((l, cx, cy, cz));
                        }
                    }
                }
            }

            int covered = 0;
            int gpuSlots = 0;

            for (int s = 0; s < 4; s++)
            {
                uint node = low[b + 6 + s];
                if (node == 0xFFFFFFFFu) continue;

                gpuSlots++;

                uint packedCell = low[b + 10 + s];
                int cx = (int) (packedCell & 0xFFu);
                int cy = (int) ((packedCell >> 8) & 0xFFu);
                int cz = (int) ((packedCell >> 16) & 0xFFu);

                if (!nodeToSlot.TryGetValue(node, out int slot))
                {
                    probeExtraTotal++;
                    continue;
                }

                bool found = false;

                for (int e = 0; e < expected.Count; e++)
                {
                    if (expected[e].slot == slot && expected[e].cx == cx &&
                        expected[e].cy == cy && expected[e].cz == cz)
                    {
                        found = true;
                        break;
                    }
                }

                if (found) covered++;
                else probeExtraTotal++;
            }

            probeMissedTotal += expected.Count - covered;

            if (expected.Count == 0) expectedEmpty++;
            if (expected.Count == covered && gpuSlots == covered && expected.Count > 0) gpuMatched++;

            if ((expected.Count != covered || expected.Count == 0) && shownTrace < 6)
            {
                shownTrace++;

                var expectedText = new List<string>();

                for (int e = 0; e < expected.Count && e < 6; e++)
                    expectedText.Add($"L{expected[e].slot}({expected[e].cx},{expected[e].cy},{expected[e].cz})");

                var gpuText = new List<string>();

                for (int s = 0; s < 4; s++)
                {
                    uint node = low[b + 6 + s];
                    if (node == 0xFFFFFFFFu) { gpuText.Add("none"); continue; }

                    uint pc = low[b + 10 + s];
                    gpuText.Add($"L{node}({pc & 0xFFu},{(pc >> 8) & 0xFFu},{(pc >> 16) & 0xFFu})");
                }

                LogDebug($"[Geom] seg=({segP[0]},{segP[1]},{segP[2]}) axis={axis} stride={stride} " +
                    $"expected={expected.Count} covered={covered} gpu=[{string.Join(",", gpuText)}] " +
                    $"exp=[{string.Join(",", expectedText)}]");
            }
        }

        LogDebug($"[Geom] traces={ringLowCount} fullyMatched={gpuMatched} " +
            $"missedCells={probeMissedTotal} extraGpuSlots={probeExtraTotal} " +
            $"expectedEmpty={expectedEmpty}");

        LogDebug("[Decision] sharedEdgeCheck=notImplemented " +
            "(needs Count/Build on the decision buffer)");
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct SnapElem12
    {
        public uint a, b, c, d, e, f, g, h, i, j, k, l;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct SnapElem6
    {
        public uint a, b, c, d, e, f;
    }

    // Diagnostic snapshot capture and replay for the octree topology.
    //
    // Captures the octree node buffer, active leaves, leaf slots, the vertex
    // hash and the density parameters. Replays the decision kernel from the
    // saved bytes and compares counters, then compares the canonical key sets
    // of the filtered and unfiltered enumeration.
    public void DiagCaptureReplaySnapshots()
    {
        const int NODE_WORDS = 12;   // int3 + int + int3 + int + int + uint + uint + uint
        const int LEAF_WORDS = 6;
        const int SLOT_WORDS = 1;
        const int DEC_COUNTERS = 48;
        const int DEC_REC_W = 16;
        const int DEC_PER_LEAF = 12672;
        const int DEC_CHUNK = 64;
        const int FILTERED_CAPACITY = 262144;
        const int UNFILTERED_CAPACITY = 1048576;

        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(
            "Assets/VoxelV2/ComputeShaders/V/VoxelBoundaryDecision.compute");

        if (shader == null)
        {
            LogDebug("[Snap] shader not found");
            return;
        }

        int kernel = shader.FindKernel("CSBuildBoundaryDecisions");

        string hierarchyId = name + "#" + GetHashCode();

        LogDebug($"[Snap] S0 enter capture hierarchy={hierarchyId} " +
            $"maxOctreeNodes={maxOctreeNodes} maxActiveLeaves={maxActiveLeaves} " +
            $"hashCapacity={meshVertexHashCapacity}");

        bool ReadExact(string name, GraphicsBuffer buffer, int sourceCount, uint[] target, int words)
        {
            if (buffer == null)
            {
                LogDebug($"[Snap] read {name} FAILED buffer=null");
                return false;
            }

            string state;

            try
            {
                state = $"valid={buffer.IsValid()} count={buffer.count} stride={buffer.stride}";
            }
            catch (System.Exception e)
            {
                LogDebug($"[Snap] read {name} FAILED buffer invalid {e.GetType().Name}: {e.Message}");
                Debug.LogException(e);
                return false;
            }

            long bytes = (long) sourceCount * buffer.stride;

            if (bytes > (long) target.Length * 4L)
            {
                LogDebug($"[Snap] read {name} FAILED target too small bytes={bytes} " +
                    $"targetBytes={(long) target.Length * 4L}");
                return false;
            }

            LogDebug($"[Snap] read {name} begin type={buffer.GetType().Name} {state} " +
                $"target={target.GetType().Name} targetLength={target.Length} " +
                $"startIndex=0 sourceCount={sourceCount} wordsPerElement={words} bytes={bytes}");

            try
            {
                if (buffer.stride == 48)
                {
                    var tmp = new SnapElem12[sourceCount];
                    buffer.GetData(tmp, 0, 0, sourceCount);
                    System.Buffer.BlockCopy(tmp, 0, target, 0, (int) bytes);
                }
                else if (buffer.stride == 24)
                {
                    var tmp = new SnapElem6[sourceCount];
                    buffer.GetData(tmp, 0, 0, sourceCount);
                    System.Buffer.BlockCopy(tmp, 0, target, 0, (int) bytes);
                }
                else
                {
                    var tmp = new uint[bytes / 4];
                    buffer.GetData(tmp, 0, 0, sourceCount);
                    System.Buffer.BlockCopy(tmp, 0, target, 0, (int) bytes);
                }
            }
            catch (System.Exception e)
            {
                LogDebug($"[Snap] read {name} EXCEPTION type={e.GetType().FullName} " +
                    $"sourceCount={sourceCount} bytes={bytes} stride={buffer.stride}");
                Debug.LogException(e);
                return false;
            }

            LogDebug($"[Snap] read {name} ok bytes={bytes}");
            return true;
        }

        bool ProbeRead(string name, GraphicsBuffer buffer, int sourceCount, int words)
        {
            if (buffer == null)
            {
                LogDebug($"[Snap] probe {name} FAILED buffer=null");
                return false;
            }

            if (!ReadExact(name + ".p1", buffer, 1, new uint[words], words))
                return false;

            int n = Mathf.Min(sourceCount, 8);

            if (!ReadExact(name + ".p8", buffer, n, new uint[n * words], words))
                return false;

            return true;
        }

        LogDebug($"[Snap] S1 begin activeLeafCount read");

        uint[] cnt = new uint[1];

        if (!ReadExact("activeLeafCount", activeLeafCountBuffer, 1, cnt, 1))
        {
            LogDebug("[Snap] stop at stage 1");
            return;
        }

        int activeCount = Mathf.Min((int) cnt[0], maxActiveLeaves);

        LogDebug($"[Snap] S1 done activeCount={activeCount}");

        LogDebug($"[Snap] S2 probe buffers");

        if (!ProbeRead("octreeNodes", octreeNodeBuffer, maxOctreeNodes, NODE_WORDS) ||
            !ProbeRead("activeLeaves", activeLeafBuffer, maxActiveLeaves, LEAF_WORDS) ||
            !ProbeRead("leafSlots", activeLeafMeshSlotBuffer, maxOctreeNodes, SLOT_WORDS))
        {
            LogDebug("[Snap] stop at stage 2");
            return;
        }

        LogDebug("[Snap] S2 done");

        LogDebug("[Snap] S3 read nodes");

        uint[] nodes = new uint[maxOctreeNodes * NODE_WORDS];

        if (!ReadExact("octreeNodes.full", octreeNodeBuffer, maxOctreeNodes, nodes, NODE_WORDS))
        {
            LogDebug("[Snap] stop at stage 3");
            return;
        }

        LogDebug("[Snap] S3 done");

        LogDebug("[Snap] S4 read leaves");

        uint[] leaves = new uint[maxActiveLeaves * LEAF_WORDS];

        if (!ReadExact("activeLeaves.full", activeLeafBuffer, maxActiveLeaves, leaves, LEAF_WORDS))
        {
            LogDebug("[Snap] stop at stage 4");
            return;
        }

        LogDebug("[Snap] S4 done");

        LogDebug("[Snap] S5 read slots");

        uint[] slots = new uint[maxOctreeNodes * SLOT_WORDS];

        if (!ReadExact("leafSlots.full", activeLeafMeshSlotBuffer, maxOctreeNodes, slots, SLOT_WORDS))
        {
            LogDebug("[Snap] stop at stage 5");
            return;
        }

        LogDebug("[Snap] S5 done");

        LogDebug("[Snap] S6 read vertex hash");

        uint[] hashKeys = new uint[meshVertexHashCapacity];

        if (!ReadExact("hashKeys.full", activeLeafMeshVertexHashKeyBuffer, meshVertexHashCapacity, hashKeys, 1))
        {
            LogDebug("[Snap] stop at stage 6 keys");
            return;
        }

        uint[] hashValues = new uint[meshVertexHashCapacity];

        if (!ReadExact("hashValues.full", activeLeafMeshVertexHashValueBuffer, meshVertexHashCapacity, hashValues, 1))
        {
            LogDebug("[Snap] stop at stage 6 values");
            return;
        }

        LogDebug("[Snap] S6 done");

        uint captureHash = 2166136261u;
        for (int i = 0; i < Mathf.Max(1, activeCount) * LEAF_WORDS; i++)
        {
            captureHash ^= leaves[i];
            captureHash *= 16777619u;
        }

        LogDebug($"[Snap] S7 write file hash=0x{captureHash:X8}");

        string directory = System.IO.Path.Combine(UnityEngine.Application.dataPath, "..", "Snapshots");
        System.IO.Directory.CreateDirectory(directory);
        string path = System.IO.Path.Combine(directory, $"snapshot_{captureHash:X8}.bin");

        using (var stream = new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.Write))
        using (var writer = new System.IO.BinaryWriter(stream))
        {
            writer.Write(0x56445853);
            writer.Write(captureHash);
            writer.Write(activeCount);
            writer.Write(maxOctreeNodes);
            writer.Write(maxActiveLeaves);
            writer.Write(meshVertexHashCapacity);
            writer.Write(effectiveRootLod);
            writer.Write(DEFAULT_CHUNK_RESOLUTION);
            writer.Write(BASE_LATTICE_SIZE);
            writer.Write(activePlanetCenter.x);
            writer.Write(activePlanetCenter.y);
            writer.Write(activePlanetCenter.z);
            writer.Write(activePlanetRadius);
            writer.Write(activeNoiseSeed);
            writer.Write(activeNoiseFrequency);
            writer.Write(activeNoiseHeight);
            writer.Write(densityEditCount);
            WriteUints(writer, nodes);
            WriteUints(writer, leaves);
            WriteUints(writer, slots);
            WriteUints(writer, hashKeys);
            WriteUints(writer, hashValues);
        }

        long fileBytes = new System.IO.FileInfo(path).Length;

        LogDebug($"[Snap] S8 file created bytes={fileBytes} exists={System.IO.File.Exists(path)}");
        LogDebug($"[Snap] captured leaves={activeCount} hash=0x{captureHash:X8} " +
            $"file={path} bytes={fileBytes} nodeWords={NODE_WORDS} leafWords={LEAF_WORDS}");

        // ---- replay from the file ----
        int replayActive;
        uint replayHash;
        int replayMaxNodes;
        int replayMaxLeaves;
        int replayHashCapacity;
        float replayPlanetRadius;
        Vector3 replayCenter;
        float replayNoiseHeight;
        int replayNoiseSeed;
        float replayNoiseFrequency;
        uint[] replayNodes;
        uint[] replayLeaves;
        uint[] replaySlots;
        uint[] replayHashKeys;
        uint[] replayHashValues;

        using (var stream = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read))
        using (var reader = new System.IO.BinaryReader(stream))
        {
            int magic = reader.ReadInt32();
            replayHash = reader.ReadUInt32();
            replayActive = reader.ReadInt32();
            replayMaxNodes = reader.ReadInt32();
            replayMaxLeaves = reader.ReadInt32();
            replayHashCapacity = reader.ReadInt32();
            reader.ReadInt32(); // root lod
            reader.ReadInt32(); // cell count
            reader.ReadSingle(); // base lattice
            replayCenter = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            replayPlanetRadius = reader.ReadSingle();
            replayNoiseSeed = reader.ReadInt32();
            replayNoiseFrequency = reader.ReadSingle();
            replayNoiseHeight = reader.ReadSingle();
            reader.ReadInt32(); // density edit count
            replayNodes = ReadUints(reader);
            replayLeaves = ReadUints(reader);
            replaySlots = ReadUints(reader);
            replayHashKeys = ReadUints(reader);
            replayHashValues = ReadUints(reader);

            if (magic != 0x56445853)
            {
                LogDebug("[Snap] bad magic, replay skipped");
                return;
            }
        }

        uint replayLeafHash = 2166136261u;
        for (int i = 0; i < Mathf.Max(1, replayActive) * LEAF_WORDS; i++)
        {
            replayLeafHash ^= replayLeaves[i];
            replayLeafHash *= 16777619u;
        }

        LogDebug($"[Snap] replay hash=0x{replayLeafHash:X8} hashMatch={replayLeafHash == captureHash} " +
            $"leaves={replayActive}");

        var nodeBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, replayMaxNodes, NODE_STRIDE);
        var leafBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, replayMaxLeaves, ACTIVE_LEAF_STRIDE);
        var leafCountBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, UINT_STRIDE);
        var slotBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, replayMaxNodes, ACTIVE_LEAF_MESH_SLOT_STRIDE);
        var hashKeyBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, replayHashCapacity, UINT_STRIDE);
        var hashValueBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, replayHashCapacity, UINT_STRIDE);
        var audit = new GraphicsBuffer(GraphicsBuffer.Target.Structured, DEC_COUNTERS, UINT_STRIDE);
        var records = new GraphicsBuffer(GraphicsBuffer.Target.Structured, UNFILTERED_CAPACITY * DEC_REC_W, UINT_STRIDE);

        LogDebug($"[Snap] replay upload nodes={replayMaxNodes} leaves={replayMaxLeaves} " +
            $"slots={replayMaxNodes} hash={replayHashCapacity}");

        try
        {
            var nodeElems = new SnapElem12[replayMaxNodes];
            System.Buffer.BlockCopy(replayNodes, 0, nodeElems, 0, replayMaxNodes * NODE_STRIDE);
            nodeBuffer.SetData(nodeElems, 0, 0, replayMaxNodes);

            var leafElems = new SnapElem6[replayMaxLeaves];
            System.Buffer.BlockCopy(replayLeaves, 0, leafElems, 0, replayMaxLeaves * ACTIVE_LEAF_STRIDE);
            leafBuffer.SetData(leafElems, 0, 0, replayMaxLeaves);

            leafCountBuffer.SetData(new uint[] { (uint) replayActive });
            slotBuffer.SetData(replaySlots, 0, 0, replayMaxNodes);
            hashKeyBuffer.SetData(replayHashKeys, 0, 0, replayHashCapacity);
            hashValueBuffer.SetData(replayHashValues, 0, 0, replayHashCapacity);
        }
        catch (System.Exception e)
        {
            LogDebug($"[Snap] replay upload EXCEPTION type={e.GetType().FullName}");
            Debug.LogException(e);
            return;
        }

        LogDebug("[Snap] replay upload ok");

        shader.SetInt("MaxActiveLeaves", replayMaxLeaves);
        shader.SetInt("MaxOctreeNodes", replayMaxNodes);
        shader.SetInt("CellCount", DEFAULT_CHUNK_RESOLUTION);
        shader.SetInt("MeshVertexHashCapacity", replayHashCapacity);
        shader.SetFloat("Step", BASE_LATTICE_SIZE);
        shader.SetVector("PlanetCenter", replayCenter);
        shader.SetFloat("PlanetRadius", replayPlanetRadius);
        shader.SetInt("NoiseSeed", replayNoiseSeed);
        shader.SetFloat("NoiseFrequency", replayNoiseFrequency);
        shader.SetFloat("NoiseHeight", replayNoiseHeight);
        shader.SetInt("DensityEditCount", 0);

        if (densityEditBuffer != null)
            shader.SetBuffer(kernel, "DensityEditBuffer", densityEditBuffer);

        shader.SetBuffer(kernel, "OctreeNodeReadBuffer", nodeBuffer);
        shader.SetBuffer(kernel, "ActiveLeafReadBuffer", leafBuffer);
        shader.SetBuffer(kernel, "ActiveLeafCountReadBuffer", leafCountBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshSlotReadBuffer", slotBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshVertexHashKeyReadBuffer", hashKeyBuffer);
        shader.SetBuffer(kernel, "ActiveLeafMeshVertexHashValueReadBuffer", hashValueBuffer);
        shader.SetBuffer(kernel, "DecisionAuditBuffer", audit);
        shader.SetBuffer(kernel, "DecisionRecordBuffer", records);

        var missing = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 16384 * 4, UINT_STRIDE);
        var ringLow = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 8192 * 20, UINT_STRIDE);
        shader.SetBuffer(kernel, "DecisionMissingRegionBuffer", missing);
        shader.SetBuffer(kernel, "DecisionRingLowBuffer", ringLow);

        int groupsX = (DEC_PER_LEAF + 63) / 64;

        uint[] Run(int filter, int capacity, out uint[] captured, out int capturedCount)
        {
            shader.SetInt("DecisionSkipCubeDup", filter);
            shader.SetInt("DecisionRecordCapacity", capacity);

            audit.SetData(new uint[DEC_COUNTERS]);

            for (int begin = 0; begin < replayActive; begin += DEC_CHUNK)
            {
                int rows = Mathf.Min(DEC_CHUNK, replayActive - begin);
                shader.SetInt("DecisionLeafBegin", begin);
                shader.SetInt("DecisionLeafChunk", DEC_CHUNK);
                shader.Dispatch(kernel, groupsX, rows, 1);
            }

            uint[] result = new uint[DEC_COUNTERS];
            audit.GetData(result, 0, 0, DEC_COUNTERS);

            capturedCount = result[14] > (uint) capacity ? capacity : (int) result[14];
            captured = new uint[Mathf.Max(1, capturedCount * DEC_REC_W)];

            if (capturedCount > 0)
                records.GetData(captured, 0, 0, capturedCount * DEC_REC_W);

            return result;
        }

        uint[] filteredA = Run(1, FILTERED_CAPACITY, out uint[] recFiltered, out int filteredCount);
        uint[] replayAgain = Run(1, FILTERED_CAPACITY, out uint[] recAgain, out int againCount);

        bool repeatable = filteredCount == againCount;
        int repeatDiffs = 0;

        if (repeatable)
        {
            for (int i = 0; i < filteredCount * DEC_REC_W; i++)
                if (recFiltered[i] != recAgain[i]) { repeatDiffs++; break; }
        }

        LogDebug($"[Snap] replay countersA segments={filteredA[1]} sign={filteredA[2]} " +
            $"owners={filteredA[12]} decisions={filteredA[14]} missingVertex={filteredA[9]} " +
            $"r3={filteredA[5]} r4={filteredA[6]}");

        // ---- canonical enumeration regression ----
        uint[] unfiltered = Run(0, UNFILTERED_CAPACITY, out uint[] recUnfiltered, out int unfilteredCount);

        LogDebug($"[Snap] unfiltered sign={unfiltered[2]} decisions={unfiltered[14]} " +
            $"overflow={unfiltered[15]} skipped={unfiltered[34]}");

        var filteredKeys = new HashSet<(int, int, int, int, int)>();
        var unfilteredKeys = new HashSet<(int, int, int, int, int)>();
        var filteredEmit = new Dictionary<(int, int, int, int, int), int>();

        for (int i = 0; i < filteredCount; i++)
        {
            int b = i * DEC_REC_W;
            uint meta = recFiltered[b + 3];
            var key = ((int) recFiltered[b], (int) recFiltered[b + 1], (int) recFiltered[b + 2],
                (int) (meta & 3u), (int) ((meta >> 2) & 31u));

            filteredKeys.Add(key);

            filteredEmit.TryGetValue(key, out int emitted);
            bool notOwner = (recFiltered[b + 6] & 32u) != 0u;
            filteredEmit[key] = emitted + (notOwner ? 0 : 1);
        }

        for (int i = 0; i < unfilteredCount; i++)
        {
            int b = i * DEC_REC_W;
            uint meta = recUnfiltered[b + 3];
            var key = ((int) recUnfiltered[b], (int) recUnfiltered[b + 1], (int) recUnfiltered[b + 2],
                (int) (meta & 3u), (int) ((meta >> 2) & 31u));

            unfilteredKeys.Add(key);
        }

        int lostKeys = 0;
        foreach (var key in filteredKeys)
            if (!unfilteredKeys.Contains(key)) lostKeys++;

        int extraKeys = 0;
        foreach (var key in unfilteredKeys)
            if (!filteredKeys.Contains(key)) extraKeys++;

        int multiEmit = 0;
        foreach (var pair in filteredEmit)
            if (pair.Value != 1) multiEmit++;

        LogDebug($"[Snap] keyDiff filtered={filteredKeys.Count} unfiltered={unfilteredKeys.Count} " +
            $"lost={lostKeys} extra={extraKeys} multiEmit={multiEmit} " +
            $"repeatable={repeatable} repeatDiffs={repeatDiffs}");

        missing.Release();
        ringLow.Release();
        records.Release();
        audit.Release();
        hashValueBuffer.Release();
        hashKeyBuffer.Release();
        slotBuffer.Release();
        leafCountBuffer.Release();
        leafBuffer.Release();
        nodeBuffer.Release();
    }

    private static void WriteUints(System.IO.BinaryWriter writer, uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        System.Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static uint[] ReadUints(System.IO.BinaryReader reader)
    {
        int byteCount = reader.ReadInt32();
        return AsUintArray(reader.ReadBytes(byteCount));
    }

    private static uint[] AsUintArray(byte[] bytes)
    {
        uint[] result = new uint[bytes.Length / 4];
        System.Buffer.BlockCopy(bytes, 0, result, 0, result.Length * 4);
        return result;
    }

    private static int Side(int value, int cellMin, int cellMax)
    {
        if (value < cellMin || value > cellMax) return 3;
        if (value == cellMin) return 0;
        if (value == cellMax) return 1;
        return 2;
    }
#endif

    private void DispatchBuildLeafMesh()
    {
        DispatchResetLeafMesh();

        DispatchCountLeafMeshVertices();

        DispatchScanLeafMeshVertexOffsets();

        DispatchBuildVertices();

        // Canonical boundary edges are resolved once, on the GPU, into a
        // shared decision buffer. Count and Build read that buffer only.
        DispatchResetCanonicalBoundary();
        DispatchBuildCanonicalDecisions();

        DispatchCountLeafMeshIndices();

        DispatchCountCanonicalBoundaryIndices();

        DispatchScanLeafMeshIndexOffsets();

        DispatchBuildXFaces();

        DispatchBuildYFaces();

        DispatchBuildZFaces();

        DispatchBuildCanonicalBoundaryFaces();

        DispatchFinalizeLeafMesh();

        unchecked
        {
            meshRevision++;
        }
    }

    private void DispatchResetLeafMesh()
    {
        int resetItemCount =
            Mathf.Max(
                maxActiveLeaves,
                meshVertexHashCapacity
            );

        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    resetItemCount /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            resetLeafMeshKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchLeafMeshPerLeaf(
        int kernel
    )
    {
        int groupsX =
            Mathf.Min(
                maxActiveLeaves,
                LEAF_SLOT_GROUPS_X
            );

        int groupsY =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxActiveLeaves /
                    (float)LEAF_SLOT_GROUPS_X
                )
            );

        voxelDensityShader.Dispatch(
            kernel,
            groupsX,
            groupsY,
            1
        );
    }

    // Diagnostic only. Reads the canonical pipeline counters for tests.
    public uint[] DiagReadCanonicalAudit()
    {
        if (canonicalAuditBuffer == null)
            return new uint[CanonicalAuditCounters];

        uint[] counters = new uint[CanonicalAuditCounters];
        canonicalAuditBuffer.GetData(counters, 0, 0, CanonicalAuditCounters);
        return counters;
    }

    private void DispatchResetCanonicalBoundary()
    {
        voxelDensityShader.Dispatch(
            resetCanonicalBoundaryKernel,
            1,
            1,
            1
        );
    }

    private void DispatchBuildCanonicalDecisions()
    {
        DispatchLeafMeshPerLeaf(
            buildCanonicalDecisionsKernel
        );
    }

    private void DispatchCountCanonicalBoundaryIndices()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    CanonicalRecordCapacity /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            countCanonicalIndicesKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchBuildCanonicalBoundaryFaces()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    CanonicalRecordCapacity /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            buildCanonicalFacesKernel,
            groups,
            1,
            1
        );
    }

    private void DispatchCountLeafMeshVertices()
    {
        DispatchLeafMeshPerLeaf(
            countLeafMeshVerticesKernel
        );
    }

    private void DispatchScanLeafMeshVertexOffsets()
    {
        voxelDensityShader.Dispatch(
            scanLeafMeshVertexOffsetsKernel,
            1,
            1,
            1
        );
    }

    private void DispatchBuildVertices()
    {
        DispatchLeafMeshPerLeaf(
            buildVerticesKernel
        );
    }

    private void DispatchCountLeafMeshIndices()
    {
        DispatchLeafMeshPerLeaf(
            countLeafMeshIndicesKernel
        );
    }

    private void DispatchScanLeafMeshIndexOffsets()
    {
        voxelDensityShader.Dispatch(
            scanLeafMeshIndexOffsetsKernel,
            1,
            1,
            1
        );
    }

    private void DispatchBuildXFaces()
    {
        DispatchLeafMeshPerLeaf(
            buildXFacesKernel
        );
    }

    private void DispatchBuildYFaces()
    {
        DispatchLeafMeshPerLeaf(
            buildYFacesKernel
        );
    }

    private void DispatchBuildZFaces()
    {
        DispatchLeafMeshPerLeaf(
            buildZFacesKernel
        );
    }

    private void DispatchBuildLeafBoundaryFaces()
    {
        DispatchLeafMeshPerLeaf(
            buildLeafBoundaryFacesKernel
        );
    }

    private void DispatchFinalizeLeafMesh()
    {
        voxelDensityShader.Dispatch(
            finalizeLeafMeshKernel,
            1,
            1,
            1
        );
    }

    private void DispatchResetLodStats()
    {
        voxelDensityShader.Dispatch(
            resetLodStatsKernel,
            1,
            1,
            1
        );
    }

    private void DispatchCalculateLodStats()
    {
        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    maxActiveLeaves /
                    (float)THREADS
                )
            );

        voxelDensityShader.Dispatch(
            calculateLodStatsKernel,
            groups,
            1,
            1
        );
    }

    private void ReadDebugState()
    {
        uint activeLeafCount =
            ReadSingleUInt(
                activeLeafCountBuffer
            );

        uint hierarchyChangedCount =
            ReadSingleUInt(
                hierarchyChangedCountBuffer
            );

        uint minLod =
            ReadSingleUInt(
                activeLeafMinLodBuffer
            );

        uint maxLod =
            ReadSingleUInt(
                activeLeafMaxLodBuffer
            );

        uint meshVertexCount =
            ReadSingleUInt(
                vertexCountBuffer
            );

        uint meshIndexCount =
            ReadSingleUInt(
                indexCountBuffer
            );

        uint meshOverflowFlags =
            ReadSingleUInt(
                meshOverflowFlagsBuffer
            );

        ReadDebugActiveLeafFields(
            activeLeafCount
        );

        bool changed =
            !hasLoggedLodState ||
            activeLeafCount != lastActiveLeafCount ||
            hierarchyChangedCount != lastHierarchyChangedCount ||
            minLod != lastMinLod ||
            maxLod != lastMaxLod ||
            meshVertexCount != lastMeshVertexCount ||
            meshIndexCount != lastMeshIndexCount ||
            meshOverflowFlags != lastMeshOverflowFlags;

        if (!changed)
            return;

        hasLoggedLodState = true;

        lastActiveLeafCount =
            activeLeafCount;

        lastHierarchyChangedCount =
            hierarchyChangedCount;

        lastMinLod =
            minLod;

        lastMaxLod =
            maxLod;

        lastMeshVertexCount =
            meshVertexCount;

        lastMeshIndexCount =
            meshIndexCount;

        lastMeshOverflowFlags =
            meshOverflowFlags;

        float targetDistance =
            Vector3.Distance(
                lodTargetPosition,
                Vector3.zero
            );

        LogDebug(
            $"TargetPos={lodTargetPosition} " +
            $"TargetDist={targetDistance:F0} " +
            $"Active={activeLeafCount} " +
            $"LOD=[{minLod}..{maxLod}] " +
            $"Changed={hierarchyChangedCount} " +
            $"MeshV={meshVertexCount} " +
            $"MeshI={meshIndexCount} " +
            $"MeshOverflow=0x{meshOverflowFlags:X8}"
        );
    }

    private void ReadDebugActiveLeafFields(
        uint activeLeafCount
    )
    {
        // Per-leaf synchronous GetData calls and disk logging are useful only
        // while diagnosing topology. Keep them opt-in; summary counters are
        // already reported by ReadDebugState.
        if (!debugReadback || !debugLeafTopology)
            return;

        if (activeLeafBuffer == null)
            return;

        if (activeLeafCount == 0)
            return;

        int count =
            Mathf.Min(
                (int)activeLeafCount,
                maxActiveLeaves
            );

        int uintCount =
            count * 6;

        activeLeafBuffer.GetData(
            activeLeafReadback,
            0,
            0,
            uintCount
        );

        ulong[] sums =
            new ulong[6];

        ulong[] sums2 =
            new ulong[6];

        unchecked
        {
            for (int leafIndex = 0;
                 leafIndex < count;
                 leafIndex++)
            {
                int baseIndex =
                    leafIndex * 6;

                for (int word = 0;
                     word < 6;
                     word++)
                {
                    ulong value =
                        activeLeafReadback[
                            baseIndex + word
                        ];

                    sums[word] += value;
                    sums2[word] += value * value;
                }
            }
        }

        LogDebug(
            $"ActiveLeafFields " +
            $"Count={count} " +
            $"W0=0x{sums[0]:X16}/0x{sums2[0]:X16} " +
            $"W1=0x{sums[1]:X16}/0x{sums2[1]:X16} " +
            $"W2=0x{sums[2]:X16}/0x{sums2[2]:X16} " +
            $"W3=0x{sums[3]:X16}/0x{sums2[3]:X16} " +
            $"W4=0x{sums[4]:X16}/0x{sums2[4]:X16} " +
            $"W5=0x{sums[5]:X16}/0x{sums2[5]:X16}"
        );

        for (int leafIndex = 0;
             leafIndex < count;
             leafIndex++)
        {
            int baseIndex = leafIndex * 6;
            uint nodeIndex = activeLeafReadback[baseIndex];

            if (nodeIndex >= (uint)maxOctreeNodes)
                continue;

            activeLeafNeighborTopologyBuffer.GetData(
                activeLeafTopologyReadback,
                0,
                (int)nodeIndex * 24,
                24
            );

            LogDebug(
                $"Leaf slot={leafIndex} " +
                $"node={nodeIndex} " +
                $"lod={activeLeafReadback[baseIndex + 1]} " +
                $"origin=({unchecked((int)activeLeafReadback[baseIndex + 2])}," +
                $"{unchecked((int)activeLeafReadback[baseIndex + 3])}," +
                $"{unchecked((int)activeLeafReadback[baseIndex + 4])}) " +
                $"negX={FormatNeighborQuad(0)} " +
                $"posX={FormatNeighborQuad(4)} " +
                $"negY={FormatNeighborQuad(8)} " +
                $"posY={FormatNeighborQuad(12)} " +
                $"negZ={FormatNeighborQuad(16)} " +
                $"posZ={FormatNeighborQuad(20)}"
            );
        }
    }

    private string FormatNeighborQuad(int offset)
    {
        return
            $"[{activeLeafTopologyReadback[offset + 0]} " +
            $"{activeLeafTopologyReadback[offset + 1]} " +
            $"{activeLeafTopologyReadback[offset + 2]} " +
            $"{activeLeafTopologyReadback[offset + 3]}]";
    }

    private void ReadDebugRoot()
    {
        if (octreeNodeBuffer == null)
            return;

        Array.Clear(
            rootReadback,
            0,
            rootReadback.Length
        );

        octreeNodeBuffer.GetData(
            rootReadback,
            0,
            0,
            12
        );

        int rootLodRead =
            unchecked(
                (int)rootReadback[3]
            );

        Vector3Int canonicalOrigin =
            new Vector3Int(
                unchecked(
                    (int)rootReadback[4]
                ),
                unchecked(
                    (int)rootReadback[5]
                ),
                unchecked(
                    (int)rootReadback[6]
                )
            );

        int parentIndex =
            unchecked(
                (int)rootReadback[7]
            );

        int firstChildIndex =
            unchecked(
                (int)rootReadback[8]
            );

        uint state =
            rootReadback[9];

        uint flags =
            rootReadback[10];

        uint neighborMask =
            rootReadback[11];

        LogDebug(
            $"Root LOD={rootLodRead} " +
            $"Origin={canonicalOrigin} " +
            $"Parent={parentIndex} " +
            $"FirstChild={firstChildIndex} " +
            $"State={state} " +
            $"Flags={flags} " +
            $"NeighborMask={neighborMask}"
        );
    }

    private uint ReadSingleUInt(
        GraphicsBuffer buffer
    )
    {
        if (buffer == null)
            return 0u;

        oneUint[0] = 0u;

        buffer.GetData(
            oneUint,
            0,
            0,
            1
        );

        return oneUint[0];
    }

    private bool CalculateRoot(
        Vector3 densityPlanetCenter,
        float densityPlanetRadius,
        float densityNoiseHeight
    )
    {
        float chunkWorldSize =
            DEFAULT_CHUNK_RESOLUTION *
            BASE_LATTICE_SIZE;

        // The octree root is the hard spatial limit for density sampling and
        // meshing. Grow it until the complete density shell fits, even when
        // the Inspector's configured root LOD was chosen for smaller planets.
        float shellRadius =
            densityPlanetRadius +
            Mathf.Abs(densityNoiseHeight) +
            1.0f +
            BASE_LATTICE_SIZE;

        float requiredDiameter = shellRadius * 2.0f;
        int minimumRootLod = 0;
        float minimumRootWorldSize = chunkWorldSize;

        while (minimumRootWorldSize < requiredDiameter &&
               minimumRootLod < 25)
        {
            minimumRootLod++;
            minimumRootWorldSize *= 2.0f;
        }

        effectiveRootLod = Mathf.Max(rootLod, minimumRootLod);
        if (effectiveRootLod > 25)
        {
            LogError(
                $"Planet shell diameter {requiredDiameter:F2} cannot fit " +
                "inside the supported octree root LOD range [0..25]."
            );
            return false;
        }

        float rootWorldSize =
            chunkWorldSize * Mathf.Pow(2.0f, effectiveRootLod);

        if (effectiveRootLod > rootLod)
        {
            LogWarning(
                $"Planet shell diameter={requiredDiameter:F2} exceeds the " +
                $"configured RootLod={rootLod} cube. Using RootLod=" +
                $"{effectiveRootLod} (RootWorldSize={rootWorldSize:F0})."
            );
        }

        // Center the root on the planet, then snap down only to the base
        // lattice. Snapping to a whole root-sized world cell can place the
        // planet center at a root boundary and clip a large sphere.
        Vector3 rootMinWorld = new Vector3(
            densityPlanetCenter.x - rootWorldSize * 0.5f,
            densityPlanetCenter.y - rootWorldSize * 0.5f,
            densityPlanetCenter.z - rootWorldSize * 0.5f
        );

        rootCanonicalOrigin =
            new Vector3Int(
                Mathf.FloorToInt(
                    rootMinWorld.x /
                    BASE_LATTICE_SIZE
                ),
                Mathf.FloorToInt(
                    rootMinWorld.y /
                    BASE_LATTICE_SIZE
                ),
                Mathf.FloorToInt(
                    rootMinWorld.z /
                    BASE_LATTICE_SIZE
                )
            );

        return true;
    }

    private float GetRootWorldSize()
    {
        float chunkWorldSize =
            DEFAULT_CHUNK_RESOLUTION *
            BASE_LATTICE_SIZE;

        return chunkWorldSize *
               Mathf.Pow(
                   2.0f,
                   effectiveRootLod
               );
    }

    private void ReleaseBuffers()
    {
        ReleaseBuffer(ref octreeNodeBuffer);
        ReleaseBuffer(ref activeLeafBuffer);
        ReleaseBuffer(ref activeLeafNeighborTopologyBuffer);
        ReleaseBuffer(ref activeLeafTransitionTopologyBuffer);
        ReleaseBuffer(ref activeLeafMeshSlotBuffer);

        ReleaseBuffer(ref activeLeafMeshInfoBuffer);
        ReleaseBuffer(ref activeLeafMeshVertexCounterBuffer);
        ReleaseBuffer(ref activeLeafMeshIndexCounterBuffer);
        ReleaseBuffer(ref activeLeafMeshVertexHashKeyBuffer);
        ReleaseBuffer(ref activeLeafMeshVertexHashValueBuffer);
        ReleaseBuffer(ref meshOverflowFlagsBuffer);

        ReleaseBuffer(ref octreeFreeNodeStack);
        ReleaseBuffer(ref octreeFreeNodeCountBuffer);
        ReleaseBuffer(ref activeLeafCountBuffer);
        ReleaseBuffer(ref hierarchyChangedCountBuffer);
        ReleaseBuffer(ref activeLeafMinLodBuffer);
        ReleaseBuffer(ref activeLeafMaxLodBuffer);

        ReleaseBuffer(ref vertexBuffer);
        ReleaseBuffer(ref normalBuffer);
        ReleaseBuffer(ref vertexValidBuffer);
        ReleaseBuffer(ref vertexCountBuffer);
        ReleaseBuffer(ref indexBuffer);
        ReleaseBuffer(ref indexCountBuffer);
        ReleaseBuffer(ref canonicalDecisionBuffer);
        ReleaseBuffer(ref canonicalAuditBuffer);
        ReleaseBuffer(ref densityEditBuffer);
    }

    private void ReleaseBuffer(
        ref GraphicsBuffer buffer
    )
    {
        if (buffer == null)
            return;

        buffer.Release();
        buffer = null;
    }

    private void LogDebug(
        string message
    )
    {
        VoxelDebugLogger.Log(
            $"[VoxelGpuHierarchy] {message}"
        );
    }

    private void LogWarning(
        string message
    )
    {
        VoxelDebugLogger.Warning(
            $"[VoxelGpuHierarchy] {message}"
        );
    }

    private void LogError(
        string message
    )
    {
        VoxelDebugLogger.Error(
            $"[VoxelGpuHierarchy] {message}"
        );
    }
}
