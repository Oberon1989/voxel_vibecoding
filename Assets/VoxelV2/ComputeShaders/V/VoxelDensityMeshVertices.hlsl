#ifndef VOXEL_DENSITY_MESH_VERTICES_INCLUDED
#define VOXEL_DENSITY_MESH_VERTICES_INCLUDED
#include "VoxelDensityMeshCommon.hlsl"
#include "VoxelDensityQEF.hlsl"

// ============================================================
// TRANSITION CELL
// ============================================================
//
// A coarse cell that touches a finer leaf can be part of the seam ring of a
// sign-changing fine edge while none of its own eight corners changes sign.
// Such a cell has no conventional dual vertex, so it needs a shared
// transition vertex. The identity of the transition vertex is the coarse
// cell identity (leaf slot, local cell index): every incident seam edge reuses
// the same vertex, so no crack or extra vertex per edge is created.
// ============================================================

bool LeafFaceHasFinerNeighbor(VoxelActiveLeaf leaf, uint face)
{
    return GetNeighborLODState(leaf.neighborLODMask, face) == NEIGHBOR_LOD_FINER;
}


bool CellTouchesFinerFace(VoxelActiveLeaf leaf, int x, int y, int z)
{
    int lastCell = CellCount - 1;

    if (x == 0 && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_NEG_X))
        return true;

    if (x == lastCell && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_POS_X))
        return true;

    if (y == 0 && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_NEG_Y))
        return true;

    if (y == lastCell && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_POS_Y))
        return true;

    if (z == 0 && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_NEG_Z))
        return true;

    if (z == lastCell && LeafFaceHasFinerNeighbor(leaf, NEIGHBOR_FACE_POS_Z))
        return true;

    return false;
}


// Predicate for the count pass. It must match the build pass exactly.
bool CellNeedsTransitionVertex(
    VoxelActiveLeaf leaf,
    int x,
    int y,
    int z,
    float3 cellMin,
    float cellStep)
{
    if (!CellTouchesFinerFace(leaf, x, y, z))
        return false;

    float d0 = SampleDensity(cellMin);
    float d1 = SampleDensity(cellMin + float3(cellStep, 0.0f, 0.0f));
    float d2 = SampleDensity(cellMin + float3(0.0f, cellStep, 0.0f));
    float d3 = SampleDensity(cellMin + float3(cellStep, cellStep, 0.0f));
    float d4 = SampleDensity(cellMin + float3(0.0f, 0.0f, cellStep));
    float d5 = SampleDensity(cellMin + float3(cellStep, 0.0f, cellStep));
    float d6 = SampleDensity(cellMin + float3(0.0f, cellStep, cellStep));
    float d7 = SampleDensity(cellMin + float3(cellStep, cellStep, cellStep));

    bool hasInside =
        d0 < 0.0f || d1 < 0.0f || d2 < 0.0f || d3 < 0.0f ||
        d4 < 0.0f || d5 < 0.0f || d6 < 0.0f || d7 < 0.0f;

    bool hasOutside =
        d0 >= 0.0f || d1 >= 0.0f || d2 >= 0.0f || d3 >= 0.0f ||
        d4 >= 0.0f || d5 >= 0.0f || d6 >= 0.0f || d7 >= 0.0f;

    // A sign-changing cell already gets a conventional dual vertex.
    if (hasInside && hasOutside)
        return false;

    float minAbs = abs(d0);
    minAbs = min(minAbs, abs(d1));
    minAbs = min(minAbs, abs(d2));
    minAbs = min(minAbs, abs(d3));
    minAbs = min(minAbs, abs(d4));
    minAbs = min(minAbs, abs(d5));
    minAbs = min(minAbs, abs(d6));
    minAbs = min(minAbs, abs(d7));

    // Only cells whose surface lies near the seam need a transition vertex.
    return minAbs <= cellStep * 1.5f;
}


// Shared transition vertex position: project the cell centre onto the surface.
float3 SolveTransitionVertex(float3 cellMin, float3 cellMax, float cellStep)
{
    float3 p = (cellMin + cellMax) * 0.5f;

    for (uint iteration = 0u; iteration < 4u; iteration++)
    {
        float d = SampleDensity(p);

        if (!IsFiniteFloat(d))
            break;

        float3 gradient = EstimateNormal(p);

        p -= gradient * d;
    }

    return clamp(p, cellMin, cellMax);
}
void CSResetLeafMeshImpl(uint3 id : SV_DispatchThreadID)
{
    uint index = id.x;

    if (index < (uint) MaxActiveLeaves)
    {
        VoxelLeafMeshInfo info;
        info.nodeIndex = VOXEL_INVALID_NODE_INDEX;
        info.vertexBase = 0u;
        info.vertexCapacity = 0u;
        info.vertexCount = 0u;
        info.indexBase = 0u;
        info.indexCapacity = 0u;
        info.indexCount = 0u;

        ActiveLeafMeshInfoBuffer[index] = info;
        ActiveLeafMeshVertexCounterBuffer[index] = 0u;
        ActiveLeafMeshIndexCounterBuffer[index] = 0u;
    }

    if (index < (uint) MeshVertexHashCapacity)
    {
        ActiveLeafMeshVertexHashKeyBuffer[index] = 0u;
        ActiveLeafMeshVertexHashValueBuffer[index] = VOXEL_INVALID_NODE_INDEX;
    }

    if (index == 0u)
    {
        VertexCountBuffer[0] = 0u;
        IndexCountBuffer[0] = 0u;
        MeshOverflowFlagsBuffer[0] = 0u;
    }
}

void CSCountLeafMeshVerticesImpl(
    uint3 groupId : SV_GroupID,
    uint3 groupThreadId : SV_GroupThreadID)
{
    uint leafSlot = GetLeafSlot(groupId);
    if (!IsActiveLeafSlot(leafSlot)) return;

    VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];
    int resolution = CellCount;
    if (resolution <= 0) return;

    float leafStep = GetLeafStep(leaf);
    float3 leafOrigin = GetLeafOrigin(leaf);
    uint resolutionU = (uint) resolution;
    uint totalCells = resolutionU * resolutionU * resolutionU;
    uint localCount = 0u;
    uint threadIndex = groupThreadId.x;

    for (uint linearIndex = threadIndex;
         linearIndex < totalCells;
         linearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint x = linearIndex % resolutionU;
        uint layer = linearIndex / resolutionU;
        uint y = layer % resolutionU;
        uint z = layer / resolutionU;

        float3 cellMin = leafOrigin + float3(x, y, z) * leafStep;

        if (CellHasSurface(cellMin, leafStep))
        {
            localCount++;
        }
        else if (CellNeedsTransitionVertex(
            leaf, (int) x, (int) y, (int) z, cellMin, leafStep))
        {
            localCount++;
        }
    }

    if (localCount > 0u)
    {
        InterlockedAdd(
            ActiveLeafMeshVertexCounterBuffer[leafSlot],
            localCount
        );
    }
}

void CSScanLeafMeshVertexOffsetsImpl(uint3 id : SV_DispatchThreadID)
{
    if (id.x != 0u) return;

    uint activeCount = ActiveLeafCountReadBuffer[0];
    uint safeActiveCount = min(activeCount, (uint) MaxActiveLeaves);
    uint arenaCursor = 0u;
    uint arenaCapacity = (uint) MeshVertexArenaCapacity;

    for (uint leafSlot = 0u; leafSlot < safeActiveCount; ++leafSlot)
    {
        uint requestedCapacity = ActiveLeafMeshVertexCounterBuffer[leafSlot];
        VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];

        VoxelLeafMeshInfo info;
        info.nodeIndex = leaf.nodeIndex;
        info.vertexBase = arenaCursor;
        info.vertexCount = 0u;
        info.indexBase = 0u;
        info.indexCapacity = 0u;
        info.indexCount = 0u;

        uint available = 0u;
        if (arenaCursor < arenaCapacity)
            available = arenaCapacity - arenaCursor;

        uint reservedCapacity = min(requestedCapacity, available);
        info.vertexCapacity = reservedCapacity;

        if (reservedCapacity < requestedCapacity)
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_VERTEX_ARENA
            );
        }

        ActiveLeafMeshInfoBuffer[leafSlot] = info;
        ActiveLeafMeshVertexCounterBuffer[leafSlot] = 0u;
        arenaCursor += reservedCapacity;
    }

    VertexCountBuffer[0] = 0u;
}

void CSBuildVerticesImpl(
    uint3 groupId : SV_GroupID,
    uint3 groupThreadId : SV_GroupThreadID)
{
    uint leafSlot = GetLeafSlot(groupId);
    if (!IsActiveLeafSlot(leafSlot)) return;

    VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];
    VoxelLeafMeshInfo info = ActiveLeafMeshInfoReadBuffer[leafSlot];

    int resolution = CellCount;
    if (resolution <= 0) return;

    float leafStep = GetLeafStep(leaf);
    float3 leafOrigin = GetLeafOrigin(leaf);
    uint resolutionU = (uint) resolution;
    uint totalCells = resolutionU * resolutionU * resolutionU;
    uint threadIndex = groupThreadId.x;

    for (uint linearIndex = threadIndex;
         linearIndex < totalCells;
         linearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint x = linearIndex % resolutionU;
        uint layer = linearIndex / resolutionU;
        uint y = layer % resolutionU;
        uint z = layer / resolutionU;

        float3 cellMin = leafOrigin + float3(x, y, z) * leafStep;
        float3 cellMax = cellMin + float3(leafStep, leafStep, leafStep);
        float3 cellCenter = (cellMin + cellMax) * 0.5f;

        float3 p0 = cellMin;
        float3 p1 = cellMin + float3(leafStep, 0.0f, 0.0f);
        float3 p2 = cellMin + float3(0.0f, leafStep, 0.0f);
        float3 p3 = cellMin + float3(leafStep, leafStep, 0.0f);
        float3 p4 = cellMin + float3(0.0f, 0.0f, leafStep);
        float3 p5 = cellMin + float3(leafStep, 0.0f, leafStep);
        float3 p6 = cellMin + float3(0.0f, leafStep, leafStep);
        float3 p7 = cellMax;

        float d0 = SampleDensity(p0);
        float d1 = SampleDensity(p1);
        float d2 = SampleDensity(p2);
        float d3 = SampleDensity(p3);
        float d4 = SampleDensity(p4);
        float d5 = SampleDensity(p5);
        float d6 = SampleDensity(p6);
        float d7 = SampleDensity(p7);

        if (!IsFiniteFloat(d0) || !IsFiniteFloat(d1) ||
            !IsFiniteFloat(d2) || !IsFiniteFloat(d3) ||
            !IsFiniteFloat(d4) || !IsFiniteFloat(d5) ||
            !IsFiniteFloat(d6) || !IsFiniteFloat(d7))
        {
            continue;
        }

        bool hasInside =
            d0 < 0.0f || d1 < 0.0f || d2 < 0.0f || d3 < 0.0f ||
            d4 < 0.0f || d5 < 0.0f || d6 < 0.0f || d7 < 0.0f;

        bool hasOutside =
            d0 >= 0.0f || d1 >= 0.0f || d2 >= 0.0f || d3 >= 0.0f ||
            d4 >= 0.0f || d5 >= 0.0f || d6 >= 0.0f || d7 >= 0.0f;

        bool surfaceCell = hasInside && hasOutside;
        bool transitionCell = false;

        if (!surfaceCell)
        {
            transitionCell = CellNeedsTransitionVertex(
                leaf, (int) x, (int) y, (int) z, cellMin, leafStep);
        }

        if (!surfaceCell && !transitionCell) continue;

        float3 vertex;

        if (surfaceCell)
        {
            QEFData qef;
            ResetQEF(qef);

            AccumulateConstraint(qef, p0, p1, d0, d1, cellCenter);
            AccumulateConstraint(qef, p2, p3, d2, d3, cellCenter);
            AccumulateConstraint(qef, p4, p5, d4, d5, cellCenter);
            AccumulateConstraint(qef, p6, p7, d6, d7, cellCenter);
            AccumulateConstraint(qef, p0, p2, d0, d2, cellCenter);
            AccumulateConstraint(qef, p1, p3, d1, d3, cellCenter);
            AccumulateConstraint(qef, p4, p6, d4, d6, cellCenter);
            AccumulateConstraint(qef, p5, p7, d5, d7, cellCenter);
            AccumulateConstraint(qef, p0, p4, d0, d4, cellCenter);
            AccumulateConstraint(qef, p1, p5, d1, d5, cellCenter);
            AccumulateConstraint(qef, p2, p6, d2, d6, cellCenter);
            AccumulateConstraint(qef, p3, p7, d3, d7, cellCenter);

            if (qef.intersectionCount == 0u) continue;

            vertex = SolveCellVertex(
                qef,
                cellCenter,
                cellMin,
                cellMax,
                leafStep
            );
        }
        else
        {
            vertex = SolveTransitionVertex(
                cellMin,
                cellMax,
                leafStep
            );
        }

        // Keep the vertex strictly inside its cell. Two neighbouring cells that
        // clamp to the same shared corner would otherwise produce geometrically
        // coincident vertices, and every polygon that uses both becomes a
        // zero-area triangle.
        float vertexInset = leafStep * 1e-4f;
        vertex = clamp(
            vertex,
            cellMin + float3(vertexInset, vertexInset, vertexInset),
            cellMax - float3(vertexInset, vertexInset, vertexInset)
        );

        if (!IsFiniteFloat3(vertex)) continue;

        float3 vertexNormal = EstimateNormal(vertex);

        if (!IsFiniteFloat3(vertexNormal))
        {
            vertexNormal = float3(0.0f, 1.0f, 0.0f);
        }
        else
        {
            vertexNormal = SafeNormalize(
                vertexNormal,
                float3(0.0f, 1.0f, 0.0f)
            );
        }

        uint localVertexIndex = GetVertexIndex(
            (int) x,
            (int) y,
            (int) z
        );

        uint localVertexOrdinal;
        InterlockedAdd(
            ActiveLeafMeshVertexCounterBuffer[leafSlot],
            1u,
            localVertexOrdinal
        );

        if (localVertexOrdinal >= info.vertexCapacity)
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_VERTEX_ARENA
            );
            continue;
        }

        uint globalVertexIndex = info.vertexBase + localVertexOrdinal;
        if (globalVertexIndex >= (uint) MeshVertexArenaCapacity) continue;

        VertexBuffer[globalVertexIndex] = vertex;
        NormalBuffer[globalVertexIndex] = vertexNormal;

        if (!InsertLeafVertexHash(
            leafSlot,
            localVertexIndex,
            globalVertexIndex
        ))
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_VERTEX_HASH
            );
        }
    }
}

#endif
