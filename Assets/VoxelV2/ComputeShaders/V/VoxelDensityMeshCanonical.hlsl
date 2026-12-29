#ifndef VOXEL_DENSITY_MESH_CANONICAL_INCLUDED
#define VOXEL_DENSITY_MESH_CANONICAL_INCLUDED

// ============================================================
// CANONICAL BOUNDARY EDGE PIPELINE
// ============================================================
//
// Unit of work: one geometric primal edge on a leaf face plane.
//
//     key = (start.x, start.y, start.z, axis, length)
//
// Every sign-changing edge is resolved geometrically:
//   * the four cells around the edge are found by octree descent,
//   * the edge is dropped when a finer cell exposes it
//     (the finer cell owns that surface patch),
//   * the edge is emitted by exactly one deterministic owner: the
//     incident cell with the shortest stride, then the smallest
//     canonical origin, then the smallest node index.
//
// The owner writes one immutable decision record. Count and Build both
// read that record only. No CPU readback is involved.
// ============================================================

#include "VoxelDensityTypes.hlsl"
#include "VoxelDensityMath.hlsl"
#include "VoxelDensityDensity.hlsl"
#include "VoxelOctree.hlsl"

RWStructuredBuffer<uint> CanonicalDecisionBuffer;
RWStructuredBuffer<uint> CanonicalAuditBuffer;

int CanonicalDecisionCapacity;

static const uint CANON_REC_W = 16u;
static const uint CANON_INVALID = 0xFFFFFFFFu;

#define CANON_DECISIONS      0
#define CANON_OWNED_EDGES    1
#define CANON_QUADS          2
#define CANON_TRIANGLES      3
#define CANON_MISSING_VERTEX 4
#define CANON_RING_BELOW3    5
#define CANON_SKIPPED_FINER  6
#define CANON_NOT_OWNER      7
#define CANON_OVERFLOW       8
#define CANON_DEGENERATE     9
#define CANON_INDEX_TOTAL    10
#define CANON_NONFINITE      11
#define CANON_RING3          12
#define CANON_RING4          13
#define CANON_DOMAIN_RING    14
#define CANON_COUNTERS       16


int3 CanonAxisVector(int axis, int value)
{
    if (axis == 0) return int3(value, 0, 0);
    if (axis == 1) return int3(0, value, 0);
    return int3(0, 0, value);
}


int3 CanonAdd(int3 v, int axis, int value)
{
    if (axis == 0) return int3(v.x + value, v.y, v.z);
    if (axis == 1) return int3(v.x, v.y + value, v.z);
    return int3(v.x, v.y, v.z + value);
}


// Exact octree descent to the leaf that contains a canonical point.
int CanonFindLeaf(int3 p)
{
    VoxelOctreeNode root = OctreeNodeReadBuffer[0];
    int rootSpan = BalanceGetNodeCanonicalSpan(root);
    int3 rootMin = root.canonicalOrigin;

    if (p.x < rootMin.x || p.x >= rootMin.x + rootSpan ||
        p.y < rootMin.y || p.y >= rootMin.y + rootSpan ||
        p.z < rootMin.z || p.z >= rootMin.z + rootSpan)
    {
        return -1;
    }

    int nodeIndex = 0;

    for (int depth = 0; depth < 32; depth++)
    {
        if (nodeIndex < 0 || nodeIndex >= MaxOctreeNodes)
            return -1;

        VoxelOctreeNode node = OctreeNodeReadBuffer[nodeIndex];

        if (node.state == OCTREE_NODE_LEAF)
            return nodeIndex;

        if (node.state != OCTREE_NODE_INTERNAL || node.firstChildIndex < 0)
            return -1;

        int span = BalanceGetNodeCanonicalSpan(node);
        int half = span >> 1;
        int3 local = p - node.canonicalOrigin;

        uint child = 0u;
        if (local.x >= half) child |= 1u;
        if (local.y >= half) child |= 2u;
        if (local.z >= half) child |= 4u;

        nodeIndex = node.firstChildIndex + (int) child;
    }

    return -1;
}


bool CanonTryGetLeafSlot(uint nodeIndex, out uint leafSlot)
{
    leafSlot = 0u;

    if (nodeIndex == CANON_INVALID || nodeIndex >= (uint) MaxOctreeNodes)
        return false;

    uint slot = ActiveLeafMeshSlotReadBuffer[nodeIndex];

    if (slot >= (uint) MaxActiveLeaves)
        return false;

    VoxelLeafMeshInfo info = ActiveLeafMeshInfoReadBuffer[slot];

    if (info.nodeIndex != nodeIndex)
        return false;

    leafSlot = slot;
    return true;
}


// One candidate: axis, position along the axis, and the two
// perpendicular coordinates. Every candidate lies on a leaf face plane.
uint CanonWorkPerLeaf()
{
    uint cellCount = (uint) max(CellCount, 2);
    return 3u * cellCount * 4u * cellCount;
}


void CanonDecodeCandidate(
    uint index,
    out int axis,
    out int along,
    out int perpU,
    out int perpV,
    out int coordU,
    out int coordV)
{
    uint cellCount = (uint) max(CellCount, 2);
    uint perAxis = cellCount * 4u * cellCount;

    uint axisU = index / perAxis;
    uint rest = index - axisU * perAxis;
    uint alongU = rest % cellCount;
    uint perimeter = rest / cellCount;

    // Perimeter order of a (cellCount+1)^2 grid: four sides, no repeats.
    uint side = cellCount + 1u;
    uint u;
    uint v;

    if (perimeter < side)
    {
        u = 0u;
        v = perimeter;
    }
    else if (perimeter < 2u * side)
    {
        u = cellCount;
        v = perimeter - side;
    }
    else if (perimeter < 2u * side + (cellCount - 1u))
    {
        u = perimeter - 2u * side + 1u;
        v = 0u;
    }
    else
    {
        u = perimeter - 2u * side - (cellCount - 1u) + 1u;
        v = cellCount;
    }

    axis = (int) axisU;
    along = (int) alongU;
    perpU = (axis + 1) % 3;
    perpV = (axis + 2) % 3;
    coordU = (int) u;
    coordV = (int) v;
}


// Winding is decided once per polygon from the density gradient along the
// primal edge: the outward normal points from negative to positive density.
// Neighbouring polygons share the same rule, so shared edges run opposite.
void CanonWriteTriangle(
    uint baseIndex,
    uint v0,
    uint v1,
    uint v2,
    float3 expected)
{
    float3 p0 = VertexBuffer[v0];
    float3 p1 = VertexBuffer[v1];
    float3 p2 = VertexBuffer[v2];

    float3 normal = cross(p1 - p0, p2 - p0);

    if (dot(normal, expected) < 0.0f)
    {
        uint swap = v1;
        v1 = v2;
        v2 = swap;
    }

    IndexBuffer[baseIndex + 0u] = v0;
    IndexBuffer[baseIndex + 1u] = v1;
    IndexBuffer[baseIndex + 2u] = v2;
}


void CanonWriteQuad(
    uint baseIndex,
    uint v0,
    uint v1,
    uint v2,
    uint v3,
    float3 expected)
{
    float3 p0 = VertexBuffer[v0];
    float3 p1 = VertexBuffer[v1];
    float3 p2 = VertexBuffer[v2];
    float3 p3 = VertexBuffer[v3];

    float3 ac1 = cross(p1 - p0, p2 - p0);
    float3 ac2 = cross(p2 - p0, p3 - p0);
    float3 bd1 = cross(p1 - p0, p3 - p0);
    float3 bd2 = cross(p2 - p1, p3 - p1);

    // A warped quad has one triangulation that keeps both triangles on the
    // same side of the surface. Use that one, so no triangle folds inward.
    bool acForward =
        dot(ac1, expected) > 0.0f && dot(ac2, expected) > 0.0f;
    bool bdForward =
        dot(bd1, expected) > 0.0f && dot(bd2, expected) > 0.0f;

    float acMin = min(length(ac1), length(ac2));
    float bdMin = min(length(bd1), length(bd2));

    bool useAc = acForward != bdForward
        ? acForward
        : acMin >= bdMin;

    if (useAc)
    {
        if (dot(ac1 + ac2, expected) < 0.0f)
        {
            IndexBuffer[baseIndex + 0u] = v0;
            IndexBuffer[baseIndex + 1u] = v2;
            IndexBuffer[baseIndex + 2u] = v1;
            IndexBuffer[baseIndex + 3u] = v0;
            IndexBuffer[baseIndex + 4u] = v3;
            IndexBuffer[baseIndex + 5u] = v2;
        }
        else
        {
            IndexBuffer[baseIndex + 0u] = v0;
            IndexBuffer[baseIndex + 1u] = v1;
            IndexBuffer[baseIndex + 2u] = v2;
            IndexBuffer[baseIndex + 3u] = v0;
            IndexBuffer[baseIndex + 4u] = v2;
            IndexBuffer[baseIndex + 5u] = v3;
        }
    }
    else
    {
        if (dot(bd1 + bd2, expected) < 0.0f)
        {
            IndexBuffer[baseIndex + 0u] = v0;
            IndexBuffer[baseIndex + 1u] = v3;
            IndexBuffer[baseIndex + 2u] = v1;
            IndexBuffer[baseIndex + 3u] = v1;
            IndexBuffer[baseIndex + 4u] = v3;
            IndexBuffer[baseIndex + 5u] = v2;
        }
        else
        {
            IndexBuffer[baseIndex + 0u] = v0;
            IndexBuffer[baseIndex + 1u] = v1;
            IndexBuffer[baseIndex + 2u] = v3;
            IndexBuffer[baseIndex + 3u] = v1;
            IndexBuffer[baseIndex + 4u] = v2;
            IndexBuffer[baseIndex + 5u] = v3;
        }
    }
}


void CanonEmitRecord(
    uint ownerSlot,
    uint indexCount,
    uint v0,
    uint v1,
    uint v2,
    uint v3,
    uint distinctCount,
    uint flags,
    int3 start,
    int axis,
    int lod,
    uint orientation)
{
    uint recordIndex = 0u;
    InterlockedAdd(CanonicalAuditBuffer[CANON_DECISIONS], 1u, recordIndex);

    if (recordIndex >= (uint) max(CanonicalDecisionCapacity, 0))
    {
        InterlockedAdd(CanonicalAuditBuffer[CANON_OVERFLOW], 1u);
        return;
    }

    uint b = recordIndex * CANON_REC_W;

    CanonicalDecisionBuffer[b + 0u] = ownerSlot;
    CanonicalDecisionBuffer[b + 1u] = indexCount;
    CanonicalDecisionBuffer[b + 2u] = v0;
    CanonicalDecisionBuffer[b + 3u] = v1;
    CanonicalDecisionBuffer[b + 4u] = v2;
    CanonicalDecisionBuffer[b + 5u] = v3;
    CanonicalDecisionBuffer[b + 6u] = distinctCount;
    CanonicalDecisionBuffer[b + 7u] = flags;
    CanonicalDecisionBuffer[b + 8u] = (uint) start.x;
    CanonicalDecisionBuffer[b + 9u] = (uint) start.y;
    CanonicalDecisionBuffer[b + 10u] = (uint) start.z;
    CanonicalDecisionBuffer[b + 11u] =
        ((uint) axis) |
        (((uint) lod) << 2u) |
        (min(distinctCount, 15u) << 7u) |
        (indexCount << 11u);
    CanonicalDecisionBuffer[b + 12u] = orientation;
    CanonicalDecisionBuffer[b + 13u] = 0u;
    CanonicalDecisionBuffer[b + 14u] = 0u;
    CanonicalDecisionBuffer[b + 15u] = 0u;
}


void CSResetCanonicalBoundaryImpl(uint3 id : SV_DispatchThreadID)
{
    if (id.x < CANON_COUNTERS)
        CanonicalAuditBuffer[id.x] = 0u;
}


// One thread group per active leaf. Each thread walks a strided slice of
// the leaf's face-plane edges.
void CSBuildCanonicalBoundaryDecisionsImpl(
    uint3 groupId : SV_GroupID,
    uint3 groupThreadId : SV_GroupThreadID)
{
    uint leafSlot = GetLeafSlot(groupId);

    if (!IsActiveLeafSlot(leafSlot))
        return;

    VoxelActiveLeaf leaf = ActiveLeafReadBuffer[leafSlot];
    int stride = 1 << clamp((int) leaf.lod, 0, 20);
    int3 origin = leaf.canonicalOrigin;
    uint totalWork = CanonWorkPerLeaf();
    uint threadIndex = groupThreadId.x;

    for (uint index = threadIndex; index < totalWork; index += LEAF_MESH_THREADS_PER_LEAF)
    {
        int axis;
        int along;
        int perpU;
        int perpV;
        int coordU;
        int coordV;

        CanonDecodeCandidate(index, axis, along, perpU, perpV, coordU, coordV);

        int3 start = origin;
        start = CanonAdd(start, axis, along * stride);
        start = CanonAdd(start, perpU, coordU * stride);
        start = CanonAdd(start, perpV, coordV * stride);

        float3 world0 = (float3) start * BASE_LATTICE_SIZE;
        float3 world1 =
            (float3) (start + CanonAxisVector(axis, stride)) * BASE_LATTICE_SIZE;

        float d0 = SampleDensity(world0);
        float d1 = SampleDensity(world1);

        if (!IsFiniteFloat(d0) || !IsFiniteFloat(d1))
        {
            InterlockedAdd(CanonicalAuditBuffer[CANON_NONFINITE], 1u);
            continue;
        }

        if (!IsSignChange(d0, d1))
            continue;

        // Midpoint of the edge in doubled canonical coordinates.
        int3 mid2 = CanonAdd(2 * start, axis, stride);

        int ringStride[4];
        int3 ringCell[4];
        int ringNodeIndex[4];
        bool valid[4];
        bool finer = false;
        bool domainProbe = false;

        for (uint o = 0u; o < 4u; o++)
        {
            // Cyclic order around the axis: (-,-), (+,-), (+,+), (-,+).
            uint q = (o == 0u) ? 0u : ((o == 1u) ? 1u : ((o == 2u) ? 3u : 2u));

            int s1 = ((q & 1u) != 0u) ? 1 : -1;
            int s2 = ((q & 2u) != 0u) ? 1 : -1;

            int3 p2 = mid2;
            p2 = CanonAdd(p2, perpU, s1 * stride);
            p2 = CanonAdd(p2, perpV, s2 * stride);

            // Both terms have the same parity, so the halving is exact.
            int3 probePoint = int3(p2.x >> 1, p2.y >> 1, p2.z >> 1);

            valid[o] = false;
            ringStride[o] = 0;
            ringCell[o] = int3(0, 0, 0);
            ringNodeIndex[o] = -1;

            int nodeIndex = CanonFindLeaf(probePoint);

            if (nodeIndex < 0)
            {
                domainProbe = true;
                continue;
            }

            VoxelOctreeNode node = OctreeNodeReadBuffer[nodeIndex];
            int leafStride = 1 << clamp((int) node.lod, 0, 20);

            if (leafStride < stride)
            {
                finer = true;
                continue;
            }

            int3 local = probePoint - node.canonicalOrigin;
            int3 cell;
            cell.x = clamp(local.x / leafStride, 0, CellCount - 1);
            cell.y = clamp(local.y / leafStride, 0, CellCount - 1);
            cell.z = clamp(local.z / leafStride, 0, CellCount - 1);

            valid[o] = true;
            ringStride[o] = leafStride;
            ringCell[o] = cell;
            ringNodeIndex[o] = nodeIndex;
        }

        if (finer)
        {
            InterlockedAdd(CanonicalAuditBuffer[CANON_SKIPPED_FINER], 1u);
            continue;
        }

        // Deterministic owner: the shortest incident cell, then the
        // smallest canonical origin, then the smallest node index.
        int ownerNode = -1;
        int3 ownerOrigin = int3(0, 0, 0);

        for (uint o = 0u; o < 4u; o++)
        {
            if (!valid[o] || ringStride[o] != stride)
                continue;

            int nodeIndex = ringNodeIndex[o];
            int3 candidateOrigin = OctreeNodeReadBuffer[nodeIndex].canonicalOrigin;

            bool better =
                ownerNode < 0 ||
                candidateOrigin.x < ownerOrigin.x ||
                (candidateOrigin.x == ownerOrigin.x &&
                 (candidateOrigin.y < ownerOrigin.y ||
                  (candidateOrigin.y == ownerOrigin.y &&
                   (candidateOrigin.z < ownerOrigin.z ||
                    (candidateOrigin.z == ownerOrigin.z &&
                     nodeIndex < ownerNode)))));

            if (better)
            {
                ownerNode = nodeIndex;
                ownerOrigin = candidateOrigin;
            }
        }

        if (ownerNode < 0)
        {
            // Every incident cell is coarser than the edge. The coarser
            // cell's own edge covers this surface patch.
            InterlockedAdd(CanonicalAuditBuffer[CANON_SKIPPED_FINER], 1u);
            continue;
        }

        if (ownerNode != (int) leaf.nodeIndex)
        {
            InterlockedAdd(CanonicalAuditBuffer[CANON_NOT_OWNER], 1u);
            continue;
        }

        uint ownerSlot;
        if (!CanonTryGetLeafSlot((uint) ownerNode, ownerSlot))
            continue;

        InterlockedAdd(CanonicalAuditBuffer[CANON_OWNED_EDGES], 1u);

        // Collapse repeated cells while keeping the cyclic order.
        int distinctNode[4];
        int3 distinctCell[4];
        uint distinctCount = 0u;
        uint flags = 0u;

        for (uint o = 0u; o < 4u; o++)
        {
            if (!valid[o])
            {
                flags |= 1u;
                continue;
            }

            bool seen = false;

            for (uint k = 0u; k < distinctCount; k++)
            {
                if (distinctNode[k] == ringNodeIndex[o] &&
                    distinctCell[k].x == ringCell[o].x &&
                    distinctCell[k].y == ringCell[o].y &&
                    distinctCell[k].z == ringCell[o].z)
                {
                    seen = true;
                    break;
                }
            }

            if (seen)
            {
                flags |= 2u;
                continue;
            }

            distinctNode[distinctCount] = ringNodeIndex[o];
            distinctCell[distinctCount] = ringCell[o];
            distinctCount++;
        }

        if (distinctCount == 3u)
            InterlockedAdd(CanonicalAuditBuffer[CANON_RING3], 1u);
        else if (distinctCount >= 4u)
            InterlockedAdd(CanonicalAuditBuffer[CANON_RING4], 1u);

        // Resolve the dual vertex of every distinct incident cell.
        uint vertex[4];
        uint uniqueCount = 0u;
        bool missing = false;

        for (uint k = 0u; k < distinctCount; k++)
        {
            uint slot;
            uint globalVertex = CANON_INVALID;
            bool ok = false;

            if (CanonTryGetLeafSlot((uint) distinctNode[k], slot))
            {
                uint localIndex = GetVertexIndex(
                    distinctCell[k].x,
                    distinctCell[k].y,
                    distinctCell[k].z);

                ok = TryGetLeafVertex(slot, localIndex, globalVertex);
            }

            if (!ok)
            {
                missing = true;
                continue;
            }

            bool duplicate = false;
            for (uint u = 0u; u < uniqueCount; u++)
            {
                if (vertex[u] == globalVertex)
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
                vertex[uniqueCount++] = globalVertex;
        }

        if (missing || uniqueCount < 3u)
        {
            if (missing)
                InterlockedAdd(CanonicalAuditBuffer[CANON_MISSING_VERTEX], 1u);

            if (uniqueCount < 3u)
            {
                if (domainProbe)
                    InterlockedAdd(CanonicalAuditBuffer[CANON_DOMAIN_RING], 1u);
                else
                    InterlockedAdd(CanonicalAuditBuffer[CANON_RING_BELOW3], 1u);
            }

            continue;
        }

        if (uniqueCount == 3u)
        {
            InterlockedAdd(CanonicalAuditBuffer[CANON_TRIANGLES], 1u);
            InterlockedAdd(CanonicalAuditBuffer[CANON_INDEX_TOTAL], 3u);

            CanonEmitRecord(
                ownerSlot, 3u, vertex[0], vertex[1], vertex[2], CANON_INVALID,
                distinctCount, flags, start, axis, (int) leaf.lod,
                (d0 < 0.0f) ? 1u : 0u);
        }
        else
        {
            InterlockedAdd(CanonicalAuditBuffer[CANON_QUADS], 1u);
            InterlockedAdd(CanonicalAuditBuffer[CANON_INDEX_TOTAL], 6u);

            CanonEmitRecord(
                ownerSlot, 6u, vertex[0], vertex[1], vertex[2], vertex[3],
                distinctCount, flags, start, axis, (int) leaf.lod,
                (d0 < 0.0f) ? 1u : 0u);
        }
    }
}


void CSCountCanonicalBoundaryIndicesImpl(uint3 id : SV_DispatchThreadID)
{
    uint recordIndex = id.x;
    int capacity = max(CanonicalDecisionCapacity, 0);

    if (recordIndex >= (uint) capacity)
        return;

    uint count = CanonicalAuditBuffer[CANON_DECISIONS];

    if (recordIndex >= count)
        return;

    uint b = recordIndex * CANON_REC_W;
    uint ownerSlot = CanonicalDecisionBuffer[b + 0u];
    uint indexCount = CanonicalDecisionBuffer[b + 1u];

    if (indexCount == 0u)
        return;

    if (ownerSlot >= (uint) MaxActiveLeaves)
        return;

    InterlockedAdd(ActiveLeafMeshIndexCounterBuffer[ownerSlot], indexCount);
}


void CSBuildCanonicalBoundaryFacesImpl(uint3 id : SV_DispatchThreadID)
{
    uint recordIndex = id.x;
    int capacity = max(CanonicalDecisionCapacity, 0);

    if (recordIndex >= (uint) capacity)
        return;

    uint count = CanonicalAuditBuffer[CANON_DECISIONS];

    if (recordIndex >= count)
        return;

    uint b = recordIndex * CANON_REC_W;
    uint ownerSlot = CanonicalDecisionBuffer[b + 0u];
    uint indexCount = CanonicalDecisionBuffer[b + 1u];

    if (indexCount == 0u)
        return;

    if (ownerSlot >= (uint) MaxActiveLeaves)
        return;

    uint v0 = CanonicalDecisionBuffer[b + 2u];
    uint v1 = CanonicalDecisionBuffer[b + 3u];
    uint v2 = CanonicalDecisionBuffer[b + 4u];
    uint v3 = CanonicalDecisionBuffer[b + 5u];

    uint axis = CanonicalDecisionBuffer[b + 11u] & 3u;
    uint lod = (CanonicalDecisionBuffer[b + 11u] >> 2u) & 31u;

    int3 start = int3(
        (int) CanonicalDecisionBuffer[b + 8u],
        (int) CanonicalDecisionBuffer[b + 9u],
        (int) CanonicalDecisionBuffer[b + 10u]);

    int stride = 1 << clamp((int) lod, 0, 20);

    // Full density gradient at the edge midpoint orients the polygon. The
    // axis-projected sign alone is unstable when the gradient is nearly
    // perpendicular to the edge.
    float3 edgeMidpoint =
        ((float3) start * 2.0f +
         (axis == 0u
            ? float3((float) stride, 0.0f, 0.0f)
            : (axis == 1u
                ? float3(0.0f, (float) stride, 0.0f)
                : float3(0.0f, 0.0f, (float) stride)))) *
        (0.5f * BASE_LATTICE_SIZE);

    float3 expected = EstimateNormal(edgeMidpoint);

    uint localOffset = 0u;
    InterlockedAdd(ActiveLeafMeshIndexCounterBuffer[ownerSlot], indexCount, localOffset);

    VoxelLeafMeshInfo info = ActiveLeafMeshInfoReadBuffer[ownerSlot];

    if (info.indexCapacity < indexCount ||
        localOffset > info.indexCapacity - indexCount)
    {
        InterlockedOr(MeshOverflowFlagsBuffer[0], MESH_OVERFLOW_INDEX_WRITE);
        return;
    }

    uint baseIndex = info.indexBase + localOffset;

    if (indexCount == 3u)
    {
        // The decision record already collapsed repeated cell vertices, so
        // the three indices are distinct. Always write the reserved slots.
        CanonWriteTriangle(baseIndex, v0, v1, v2, expected);
        return;
    }

    CanonWriteQuad(baseIndex, v0, v1, v2, v3, expected);
}

#endif
