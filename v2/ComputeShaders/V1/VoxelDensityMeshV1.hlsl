#ifndef VOXEL_DENSITY_MESH_V1_INCLUDED
#define VOXEL_DENSITY_MESH_V1_INCLUDED

// V1 keeps the density/QEF vertex stage but replaces the old face passes.
// Connectivity is generated from sign-changing canonical primal edges.
#include "../V/VoxelDensityMeshCommon.hlsl"
#include "../V/VoxelDensityQEF.hlsl"
#include "../V/VoxelDensityMeshVertices.hlsl"
#include "../V/VoxelDensityMeshFinalize.hlsl"

struct V1EdgePolygon
{
    uint4 vertices;
    uint count;
    uint ownerNode;
    uint ownerSlot;
    uint finestLod;
    uint coarsestLod;
    uint missingVertices;
};

uint V1EdgeCountPerAxis(uint resolution)
{
    return resolution * (resolution + 1u) * (resolution + 1u);
}

int3 V1DecodeEdgeGrid(uint axis, uint index, uint resolution)
{
    uint side = resolution + 1u;
    if (axis == 0u)
    {
        uint x = index % resolution;
        uint t = index / resolution;
        return int3((int)x, (int)(t % side), (int)(t / side));
    }
    if (axis == 1u)
    {
        uint y = index % resolution;
        uint t = index / resolution;
        return int3((int)(t % side), (int)y, (int)(t / side));
    }
    uint z = index % resolution;
    uint t = index / resolution;
    return int3((int)(t % side), (int)(t / side), (int)z);
}

int3 V1CanonicalAxisOffset(uint axis, int distance)
{
    if (axis == 0u) return int3(distance, 0, 0);
    if (axis == 1u) return int3(0, distance, 0);
    return int3(0, 0, distance);
}

// Local copy of the canonical octree lookup keeps this include self-contained
// for Unity's HLSL diagnostics, which may analyze this file without resolving
// helper definitions from the parent compute shader's include chain.
int V1FindLeafAtCanonicalPoint(int3 sampleCoord)
{
    VoxelOctreeNode rootNode = OctreeNodeReadBuffer[0];
    int rootLod = clamp(rootNode.lod, 0, 25);
    int rootSpan = DEFAULT_CHUNK_RESOLUTION << rootLod;
    int3 rootMin = rootNode.canonicalOrigin;
    int3 rootMax = rootMin + int3(rootSpan, rootSpan, rootSpan);

    if (sampleCoord.x < rootMin.x || sampleCoord.x >= rootMax.x ||
        sampleCoord.y < rootMin.y || sampleCoord.y >= rootMax.y ||
        sampleCoord.z < rootMin.z || sampleCoord.z >= rootMax.z)
        return -1;

    int currentNodeIndex = 0;
    for (int depth = 0; depth < 32; ++depth)
    {
        if (currentNodeIndex < 0 || currentNodeIndex >= MaxOctreeNodes)
            return -1;

        VoxelOctreeNode currentNode = OctreeNodeReadBuffer[currentNodeIndex];
        if (currentNode.state == OCTREE_NODE_LEAF)
            return currentNodeIndex;
        if (currentNode.state != OCTREE_NODE_INTERNAL ||
            currentNode.firstChildIndex < 0)
            return -1;

        int nodeLod = clamp(currentNode.lod, 0, 25);
        int halfSpan = (DEFAULT_CHUNK_RESOLUTION << nodeLod) >> 1;
        int3 localCoord = sampleCoord - currentNode.canonicalOrigin;
        uint childOffset = 0u;
        if (localCoord.x >= halfSpan) childOffset |= 1u;
        if (localCoord.y >= halfSpan) childOffset |= 2u;
        if (localCoord.z >= halfSpan) childOffset |= 4u;

        currentNodeIndex = currentNode.firstChildIndex + (int)childOffset;
    }

    return -1;
}

// Resolve the dual vertex for the cell incident to one side of a minimal
// primal edge. Integer canonical points avoid float boundary classification.
bool V1ResolveIncidentCell(
    int3 edgeStart,
    uint axis,
    int sideA,
    int sideB,
    out uint nodeIndex,
    out uint leafSlot,
    out uint globalVertex)
{
    nodeIndex = VOXEL_INVALID_NODE_INDEX;
    leafSlot = VOXEL_INVALID_NODE_INDEX;
    globalVertex = VOXEL_INVALID_NODE_INDEX;

    // Avoid the reserved token used by an older version of this local name.
    int3 sampleCoord = edgeStart;
    if (axis == 0u)
    {
        sampleCoord.y += sideA < 0 ? -1 : 0;
        sampleCoord.z += sideB < 0 ? -1 : 0;
    }
    else if (axis == 1u)
    {
        sampleCoord.x += sideA < 0 ? -1 : 0;
        sampleCoord.z += sideB < 0 ? -1 : 0;
    }
    else
    {
        sampleCoord.x += sideA < 0 ? -1 : 0;
        sampleCoord.y += sideB < 0 ? -1 : 0;
    }

    int foundNode = V1FindLeafAtCanonicalPoint(sampleCoord);
    if (foundNode < 0 || foundNode >= MaxOctreeNodes) return false;

    nodeIndex = (uint)foundNode;
    VoxelOctreeNode node = OctreeNodeReadBuffer[nodeIndex];
    if (node.state != OCTREE_NODE_LEAF || node.lod < 0 || node.lod > 25)
        return false;

    leafSlot = ActiveLeafMeshSlotReadBuffer[nodeIndex];
    if (leafSlot >= ActiveLeafCountReadBuffer[0]) return false;

    int canonicalStep = 1 << node.lod;
    int3 relative = sampleCoord - node.canonicalOrigin;
    int3 cell = relative / canonicalStep;
    if (any(cell < 0) || any(cell >= CellCount)) return false;

    uint localCell = GetVertexIndex(cell.x, cell.y, cell.z);
    TryGetLeafVertex(leafSlot, localCell, globalVertex);
    // A valid incident cell still participates in deterministic edge
    // ownership even when its QEF vertex is unexpectedly absent.
    return true;
}

void V1AppendUnique(inout V1EdgePolygon polygon, uint vertex)
{
    if (vertex == VOXEL_INVALID_NODE_INDEX) return;
    if (polygon.count > 0u && polygon.vertices.x == vertex) return;
    if (polygon.count > 1u && polygon.vertices.y == vertex) return;
    if (polygon.count > 2u && polygon.vertices.z == vertex) return;
    if (polygon.count > 3u && polygon.vertices.w == vertex) return;

    if (polygon.count == 0u) polygon.vertices.x = vertex;
    else if (polygon.count == 1u) polygon.vertices.y = vertex;
    else if (polygon.count == 2u) polygon.vertices.z = vertex;
    else if (polygon.count == 3u) polygon.vertices.w = vertex;
    else return;
    polygon.count++;
}

void V1AccumulateIncidentCell(
    int3 edgeStart,
    uint axis,
    int sideA,
    int sideB,
    inout V1EdgePolygon polygon)
{
    uint nodeIndex, neighborSlot, vertexIndex;
    if (!V1ResolveIncidentCell(
            edgeStart, axis, sideA, sideB,
            nodeIndex, neighborSlot, vertexIndex))
    {
        polygon.missingVertices++;
        return;
    }

    uint lod = ActiveLeafReadBuffer[neighborSlot].lod;
    polygon.finestLod = min(polygon.finestLod, lod);
    polygon.coarsestLod = max(polygon.coarsestLod, lod);

    bool takeOwnership = polygon.ownerNode == VOXEL_INVALID_NODE_INDEX;
    if (!takeOwnership)
    {
        uint currentOwnerLod =
            ActiveLeafReadBuffer[polygon.ownerSlot].lod;
        takeOwnership = lod < currentOwnerLod ||
            (lod == currentOwnerLod && nodeIndex < polygon.ownerNode);
    }
    if (takeOwnership)
    {
        polygon.ownerNode = nodeIndex;
        polygon.ownerSlot = neighborSlot;
    }

    if (vertexIndex == VOXEL_INVALID_NODE_INDEX)
        polygon.missingVertices++;
    else
        V1AppendUnique(polygon, vertexIndex);
}

bool V1BuildEdgePolygon(
    uint leafSlot,
    VoxelActiveLeaf leaf,
    uint axis,
    int3 edgeGrid,
    out V1EdgePolygon polygon,
    out float densityA,
    out float densityB)
{
    polygon.vertices = uint4(
        VOXEL_INVALID_NODE_INDEX,
        VOXEL_INVALID_NODE_INDEX,
        VOXEL_INVALID_NODE_INDEX,
        VOXEL_INVALID_NODE_INDEX);
    polygon.count = 0u;
    polygon.ownerNode = VOXEL_INVALID_NODE_INDEX;
    polygon.ownerSlot = VOXEL_INVALID_NODE_INDEX;
    polygon.finestLod = 0xFFFFFFFFu;
    polygon.coarsestLod = 0u;
    polygon.missingVertices = 0u;
    densityA = 0.0f;
    densityB = 0.0f;

    int canonicalStep = 1 << (int)leaf.lod;
    int3 edgeStart = leaf.canonicalOrigin + edgeGrid * canonicalStep;
    int3 edgeEnd = edgeStart + V1CanonicalAxisOffset(axis, canonicalStep);
    float3 worldA = (float3)edgeStart * BASE_LATTICE_SIZE;
    float3 worldB = (float3)edgeEnd * BASE_LATTICE_SIZE;
    densityA = SampleDensity(worldA);
    densityB = SampleDensity(worldB);
    if (!IsFiniteFloat(densityA) || !IsFiniteFloat(densityB) ||
        !IsSignChange(densityA, densityB))
        return false;

    // Keep the fixed four-cell walk explicit. The original V2 mesh kernels
    // use plain for-loops; nesting an attributed loop around the bounded
    // octree walk made the DX12 compiler reject these kernels.
    if (axis == 0u)
    {
        V1AccumulateIncidentCell(edgeStart, axis, -1, -1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1, -1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1,  1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis, -1,  1, polygon);
    }
    else if (axis == 1u)
    {
        V1AccumulateIncidentCell(edgeStart, axis, -1, -1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis, -1,  1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1,  1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1, -1, polygon);
    }
    else
    {
        V1AccumulateIncidentCell(edgeStart, axis, -1, -1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1, -1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis,  1,  1, polygon);
        V1AccumulateIncidentCell(edgeStart, axis, -1,  1, polygon);
    }

    if (polygon.missingVertices > 0u)
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_TRANSITION_MISSING_VERTICES);

    if (polygon.ownerNode != leaf.nodeIndex) return false;

    // Only the finest lattice emits a shared edge. Coarse candidates are
    // suppressed when a fine cell touches them; the fine lattice subdivides it.
    if (polygon.finestLod < leaf.lod) return false;
    if (polygon.count < 3u)
    {
        // Bit 4 only reports an incomplete incident ring. That can still
        // produce a valid triangle from the remaining three vertices. Set a
        // separate bit only when this owned, sign-changing edge is actually
        // discarded and therefore contributes no polygon to the mesh.
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_DROPPED_EDGE_POLYGON);
        return false;
    }
    return true;
}

uint V1PolygonIndexCount(V1EdgePolygon polygon)
{
    return polygon.count >= 3u ? (polygon.count - 2u) * 3u : 0u;
}

uint V1AxisEdgeCount(uint axis, uint resolution)
{
    return V1EdgeCountPerAxis(resolution);
}

void CSCountLeafMeshIndicesImpl(uint3 groupId, uint3 groupThreadId)
{
    uint leafSlot = GetLeafSlot(groupId);
    if (!IsActiveLeafSlot(leafSlot)) return;
    VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];
    uint resolution = (uint)CellCount;
    if (resolution == 0u) return;

    uint perAxis = V1AxisEdgeCount(0u, resolution);
    uint total = perAxis * 3u;
    uint count = 0u;
    for (uint i = groupThreadId.x; i < total;
         i += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint axis = i / perAxis;
        int3 edgeGrid = V1DecodeEdgeGrid(axis, i - axis * perAxis, resolution);
        V1EdgePolygon polygon;
        float da, db;
        if (V1BuildEdgePolygon(leafSlot, leaf, axis, edgeGrid, polygon, da, db))
            count += V1PolygonIndexCount(polygon);
    }
    if (count > 0u)
        InterlockedAdd(ActiveLeafMeshIndexCounterBuffer[leafSlot], count);
}

void CSScanLeafMeshIndexOffsetsImpl(uint3 id : SV_DispatchThreadID)
{
    if (id.x != 0u) return;
    uint activeCount = min(ActiveLeafCountReadBuffer[0], (uint)MaxActiveLeaves);
    uint cursor = 0u;
    uint capacity = (uint)MeshIndexArenaCapacity;
    for (uint slot = 0u; slot < activeCount; ++slot)
    {
        VoxelLeafMeshInfo info = ActiveLeafMeshInfoBuffer[slot];
        uint requested = ActiveLeafMeshIndexCounterBuffer[slot];
        uint available = cursor < capacity ? capacity - cursor : 0u;
        uint reserved = min(requested, available);
        reserved = (reserved / 3u) * 3u;
        info.indexBase = cursor;
        info.indexCapacity = reserved;
        info.indexCount = 0u;
        ActiveLeafMeshInfoBuffer[slot] = info;
        ActiveLeafMeshIndexCounterBuffer[slot] = 0u;
        if (reserved < requested)
            InterlockedOr(MeshOverflowFlagsBuffer[0], MESH_OVERFLOW_INDEX_ARENA);
        cursor += reserved;
    }
    IndexCountBuffer[0] = 0u;
}

void V1WritePolygon(uint ownerSlot, V1EdgePolygon polygon, bool positiveWinding)
{
    if (!positiveWinding)
    {
        if (polygon.count == 3u)
        {
            uint temp = polygon.vertices.y;
            polygon.vertices.y = polygon.vertices.z;
            polygon.vertices.z = temp;
        }
        else
        {
            uint temp = polygon.vertices.y;
            polygon.vertices.y = polygon.vertices.w;
            polygon.vertices.w = temp;
        }
    }

    uint writeOffset;
    uint indexCount = V1PolygonIndexCount(polygon);
    InterlockedAdd(ActiveLeafMeshIndexCounterBuffer[ownerSlot], indexCount, writeOffset);
    VoxelLeafMeshInfo info = ActiveLeafMeshInfoReadBuffer[ownerSlot];
    if (writeOffset + indexCount > info.indexCapacity)
    {
        InterlockedOr(MeshOverflowFlagsBuffer[0], MESH_OVERFLOW_INDEX_WRITE);
        return;
    }

    uint cursor = info.indexBase + writeOffset;
    if (polygon.count == 3u)
    {
        IndexBuffer[cursor++] = polygon.vertices.x;
        IndexBuffer[cursor++] = polygon.vertices.y;
        IndexBuffer[cursor++] = polygon.vertices.z;
    }
    else if (polygon.count == 4u)
    {
        IndexBuffer[cursor++] = polygon.vertices.x;
        IndexBuffer[cursor++] = polygon.vertices.y;
        IndexBuffer[cursor++] = polygon.vertices.z;
        IndexBuffer[cursor++] = polygon.vertices.x;
        IndexBuffer[cursor++] = polygon.vertices.z;
        IndexBuffer[cursor++] = polygon.vertices.w;
    }
}

void V1BuildAxisEdges(uint3 groupId, uint3 groupThreadId, uint axis)
{
    uint leafSlot = GetLeafSlot(groupId);
    if (!IsActiveLeafSlot(leafSlot)) return;
    VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];
    uint resolution = (uint)CellCount;
    uint total = V1AxisEdgeCount(axis, resolution);
    for (uint i = groupThreadId.x; i < total;
         i += LEAF_MESH_THREADS_PER_LEAF)
    {
        int3 edgeGrid = V1DecodeEdgeGrid(axis, i, resolution);
        V1EdgePolygon polygon;
        float da, db;
        if (!V1BuildEdgePolygon(leafSlot, leaf, axis, edgeGrid, polygon, da, db))
            continue;
        V1WritePolygon(polygon.ownerSlot, polygon, da < db);
    }
}

void CSBuildXFacesImpl(uint3 groupId, uint3 groupThreadId)
{
    V1BuildAxisEdges(groupId, groupThreadId, 0u);
}

void CSBuildYFacesImpl(uint3 groupId, uint3 groupThreadId)
{
    V1BuildAxisEdges(groupId, groupThreadId, 1u);
}

void CSBuildZFacesImpl(uint3 groupId, uint3 groupThreadId)
{
    V1BuildAxisEdges(groupId, groupThreadId, 2u);
}

// All leaf-boundary edges are enumerated by the three axis passes above.
void CSBuildLeafBoundaryFacesImpl(uint3 groupId, uint3 groupThreadId) { }

#endif
