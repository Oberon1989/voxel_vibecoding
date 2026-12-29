#ifndef VOXEL_DENSITY_MESH_BOUNDARY_INCLUDED
#define VOXEL_DENSITY_MESH_BOUNDARY_INCLUDED

#include "VoxelDensityTypes.hlsl"
#include "VoxelDensityMath.hlsl"
#include "VoxelDensityDensity.hlsl"
#include "VoxelDensityTopology.hlsl"
#include "VoxelDensityMeshCommon.hlsl"


uint GetBoundaryNeighborNodeIndex(
    VoxelActiveLeafNeighborTopology topology,
    uint face,
    uint quadrant)
{
    if (quadrant >= 4u)
        return VOXEL_INVALID_NODE_INDEX;

    if (face == 0u)
    {
        if (quadrant == 0u)
            return topology.negX.x;

        if (quadrant == 1u)
            return topology.negX.y;

        if (quadrant == 2u)
            return topology.negX.z;

        return topology.negX.w;
    }

    if (face == 1u)
    {
        if (quadrant == 0u)
            return topology.posX.x;

        if (quadrant == 1u)
            return topology.posX.y;

        if (quadrant == 2u)
            return topology.posX.z;

        return topology.posX.w;
    }

    if (face == 2u)
    {
        if (quadrant == 0u)
            return topology.negY.x;

        if (quadrant == 1u)
            return topology.negY.y;

        if (quadrant == 2u)
            return topology.negY.z;

        return topology.negY.w;
    }

    if (face == 3u)
    {
        if (quadrant == 0u)
            return topology.posY.x;

        if (quadrant == 1u)
            return topology.posY.y;

        if (quadrant == 2u)
            return topology.posY.z;

        return topology.posY.w;
    }

    if (face == 4u)
    {
        if (quadrant == 0u)
            return topology.negZ.x;

        if (quadrant == 1u)
            return topology.negZ.y;

        if (quadrant == 2u)
            return topology.negZ.z;

        return topology.negZ.w;
    }

    if (face == 5u)
    {
        if (quadrant == 0u)
            return topology.posZ.x;

        if (quadrant == 1u)
            return topology.posZ.y;

        if (quadrant == 2u)
            return topology.posZ.z;

        return topology.posZ.w;
    }

    return VOXEL_INVALID_NODE_INDEX;
}


bool IsDuplicateBoundaryNeighbor(
    VoxelActiveLeafNeighborTopology topology,
    uint face,
    uint quadrant,
    uint nodeIndex)
{
    if (quadrant == 0u)
        return false;

    for (uint q = 0u;
         q < quadrant;
         ++q)
    {
        uint previousNodeIndex =
            GetBoundaryNeighborNodeIndex(
                topology,
                face,
                q
            );

        if (previousNodeIndex ==
            nodeIndex)
        {
            return true;
        }
    }

    return false;
}


bool TryResolveBoundaryNeighborSlot(
    uint neighborNodeIndex,
    out uint neighborLeafSlot)
{
    neighborLeafSlot = 0u;

    if (neighborNodeIndex ==
        VOXEL_INVALID_NODE_INDEX)
    {
        return false;
    }

    if (neighborNodeIndex >=
        (uint) MaxOctreeNodes)
    {
        return false;
    }

    uint candidateSlot =
        ActiveLeafMeshSlotReadBuffer[
            neighborNodeIndex
        ];

    if (candidateSlot >=
        (uint) MaxActiveLeaves)
    {
        return false;
    }

    VoxelLeafMeshInfo info =
        ActiveLeafMeshInfoReadBuffer[
            candidateSlot
        ];

    if (info.nodeIndex !=
        neighborNodeIndex)
    {
        return false;
    }

    neighborLeafSlot =
        candidateSlot;

    return true;
}


// Two leaves can share a polygon only when their cubes touch: one axis must
// be exactly adjacent and the other two must overlap. A leaf that resolved to
// the wrong quadrant is far away, and its cells would give a long, wrong
// triangle.
bool DoLeafCubesTouch(
    VoxelActiveLeaf a,
    VoxelActiveLeaf b)
{
    int spanA =
        GetLODLatticeStride((int) a.lod) *
        CellCount *
        2;

    int spanB =
        GetLODLatticeStride((int) b.lod) *
        CellCount *
        2;

    if (spanA <= 0 || spanB <= 0)
        return false;

    bool touch = false;

    if (!(a.canonicalOrigin.x < b.canonicalOrigin.x + spanB &&
          b.canonicalOrigin.x < a.canonicalOrigin.x + spanA))
    {
        if (a.canonicalOrigin.x + spanA != b.canonicalOrigin.x &&
            b.canonicalOrigin.x + spanB != a.canonicalOrigin.x)
        {
            return false;
        }

        touch = true;
    }

    if (!(a.canonicalOrigin.y < b.canonicalOrigin.y + spanB &&
          b.canonicalOrigin.y < a.canonicalOrigin.y + spanA))
    {
        if (a.canonicalOrigin.y + spanA != b.canonicalOrigin.y &&
            b.canonicalOrigin.y + spanB != a.canonicalOrigin.y)
        {
            return false;
        }

        touch = true;
    }

    if (!(a.canonicalOrigin.z < b.canonicalOrigin.z + spanB &&
          b.canonicalOrigin.z < a.canonicalOrigin.z + spanA))
    {
        if (a.canonicalOrigin.z + spanA != b.canonicalOrigin.z &&
            b.canonicalOrigin.z + spanB != a.canonicalOrigin.z)
        {
            return false;
        }

        touch = true;
    }

    return touch;
}


float3 GetBoundaryFaceSamplePoint(
    VoxelActiveLeaf leaf,
    uint face,
    uint orientation,
    uint s0,
    uint s1)
{
    float step =
        GetLeafStep(
            leaf
        );

    float3 origin =
        GetLeafOrigin(
            leaf
        );

    float normalCoordinate =
        ((face & 1u) != 0u)
        ? (float) CellCount
        : 0.0f;

    float3 local;

    if (face == 0u ||
        face == 1u)
    {
        if (orientation == 0u)
        {
            local =
                float3(
                    normalCoordinate,
                    (float) s0,
                    (float) s1
                );
        }
        else
        {
            local =
                float3(
                    normalCoordinate,
                    (float) s1,
                    (float) s0
                );
        }
    }
    else if (face == 2u ||
             face == 3u)
    {
        if (orientation == 0u)
        {
            local =
                float3(
                    (float) s0,
                    normalCoordinate,
                    (float) s1
                );
        }
        else
        {
            local =
                float3(
                    (float) s1,
                    normalCoordinate,
                    (float) s0
                );
        }
    }
    else
    {
        if (orientation == 0u)
        {
            local =
                float3(
                    (float) s0,
                    (float) s1,
                    normalCoordinate
                );
        }
        else
        {
            local =
                float3(
                    (float) s1,
                    (float) s0,
                    normalCoordinate
                );
        }
    }

    return origin +
           local * step;
}


void GetBoundaryFaceEdgePoints(
    VoxelActiveLeaf leaf,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB,
    out float3 p0,
    out float3 p1)
{
    p0 =
        GetBoundaryFaceSamplePoint(
            leaf,
            face,
            orientation,
            edgeA,
            edgeB
        );

    p1 =
        GetBoundaryFaceSamplePoint(
            leaf,
            face,
            orientation,
            edgeA + 1u,
            edgeB
        );
}


void GetSameLodBoundaryCells(
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB,
    out int3 current0,
    out int3 current1,
    out int3 neighbor0,
    out int3 neighbor1)
{
    int lastCell =
        CellCount - 1;

    int currentNormal =
        ((face & 1u) != 0u)
        ? lastCell
        : 0;

    int neighborNormal =
        ((face & 1u) != 0u)
        ? 0
        : lastCell;

    int tangentLow =
        (int) edgeB - 1;

    int tangentHigh =
        (int) edgeB;

    int edge =
        (int) edgeA;

    current0 = int3(0, 0, 0);
    current1 = int3(0, 0, 0);
    neighbor0 = int3(0, 0, 0);
    neighbor1 = int3(0, 0, 0);

    if (face == 0u ||
        face == 1u)
    {
        if (orientation == 0u)
        {
            current0 =
                int3(
                    currentNormal,
                    edge,
                    tangentLow
                );

            current1 =
                int3(
                    currentNormal,
                    edge,
                    tangentHigh
                );

            neighbor0 =
                int3(
                    neighborNormal,
                    edge,
                    tangentLow
                );

            neighbor1 =
                int3(
                    neighborNormal,
                    edge,
                    tangentHigh
                );
        }
        else
        {
            current0 =
                int3(
                    currentNormal,
                    tangentLow,
                    edge
                );

            current1 =
                int3(
                    currentNormal,
                    tangentHigh,
                    edge
                );

            neighbor0 =
                int3(
                    neighborNormal,
                    tangentLow,
                    edge
                );

            neighbor1 =
                int3(
                    neighborNormal,
                    tangentHigh,
                    edge
                );
        }

        return;
    }

    if (face == 2u ||
        face == 3u)
    {
        if (orientation == 0u)
        {
            current0 =
                int3(
                    edge,
                    currentNormal,
                    tangentLow
                );

            current1 =
                int3(
                    edge,
                    currentNormal,
                    tangentHigh
                );

            neighbor0 =
                int3(
                    edge,
                    neighborNormal,
                    tangentLow
                );

            neighbor1 =
                int3(
                    edge,
                    neighborNormal,
                    tangentHigh
                );
        }
        else
        {
            current0 =
                int3(
                    tangentLow,
                    currentNormal,
                    edge
                );

            current1 =
                int3(
                    tangentHigh,
                    currentNormal,
                    edge
                );

            neighbor0 =
                int3(
                    tangentLow,
                    neighborNormal,
                    edge
                );

            neighbor1 =
                int3(
                    tangentHigh,
                    neighborNormal,
                    edge
                );
        }

        return;
    }

    if (orientation == 0u)
    {
        current0 =
            int3(
                edge,
                tangentLow,
                currentNormal
            );

        current1 =
            int3(
                edge,
                tangentHigh,
                currentNormal
            );

        neighbor0 =
            int3(
                edge,
                tangentLow,
                neighborNormal
            );

        neighbor1 =
            int3(
                edge,
                tangentHigh,
                neighborNormal
            );
    }
    else
    {
        current0 =
            int3(
                tangentLow,
                edge,
                currentNormal
            );

        current1 =
            int3(
                tangentHigh,
                edge,
                currentNormal
            );

        neighbor0 =
            int3(
                tangentLow,
                edge,
                neighborNormal
            );

        neighbor1 =
            int3(
                tangentHigh,
                edge,
                neighborNormal
            );
    }
}


void GetFineBoundaryCells(
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB,
    out int3 fine0,
    out int3 fine1)
{
    int lastCell =
        CellCount - 1;

    // A positive face touches the last cell in the leaf; a negative
    // face touches the first one.
    int fineNormal =
        ((face & 1u) != 0u)
        ? lastCell
        : 0;

    int tangentLow =
        (int) edgeB - 1;

    int tangentHigh =
        (int) edgeB;

    int edge =
        (int) edgeA;

    fine0 = int3(0, 0, 0);
    fine1 = int3(0, 0, 0);

    if (face == 0u ||
        face == 1u)
    {
        if (orientation == 0u)
        {
            fine0 =
                int3(
                    fineNormal,
                    edge,
                    tangentLow
                );

            fine1 =
                int3(
                    fineNormal,
                    edge,
                    tangentHigh
                );
        }
        else
        {
            fine0 =
                int3(
                    fineNormal,
                    tangentLow,
                    edge
                );

            fine1 =
                int3(
                    fineNormal,
                    tangentHigh,
                    edge
                );
        }

        return;
    }

    if (face == 2u ||
        face == 3u)
    {
        if (orientation == 0u)
        {
            fine0 =
                int3(
                    edge,
                    fineNormal,
                    tangentLow
                );

            fine1 =
                int3(
                    edge,
                    fineNormal,
                    tangentHigh
                );
        }
        else
        {
            fine0 =
                int3(
                    tangentLow,
                    fineNormal,
                    edge
                );

            fine1 =
                int3(
                    tangentHigh,
                    fineNormal,
                    edge
                );
        }

        return;
    }

    if (orientation == 0u)
    {
        fine0 =
            int3(
                edge,
                tangentLow,
                fineNormal
            );

        fine1 =
            int3(
                edge,
                tangentHigh,
                fineNormal
            );
    }
    else
    {
        fine0 =
            int3(
                tangentLow,
                edge,
                fineNormal
            );

        fine1 =
            int3(
                tangentHigh,
                edge,
                fineNormal
            );
    }
}


// A face is split into four quadrants, and each quadrant can touch a
// different neighbour leaf. Map each cell to its own quadrant, so an edge on
// the centre line of a face stitches both of its cells to the leaf that
// really sits behind each one.
uint GetFaceCellQuadrant(
    VoxelActiveLeaf leaf,
    uint face,
    int3 cell)
{
    uint tangentU =
        face < 2u ? 1u : 0u;

    uint tangentV =
        face < 4u ? 2u : 1u;

    int cellU =
        tangentU == 0u
        ? cell.x
        : (tangentU == 1u ? cell.y : cell.z);

    int cellV =
        tangentV == 0u
        ? cell.x
        : (tangentV == 1u ? cell.y : cell.z);

    int cellCount =
        (int) CellCount;

    uint quadrant = 0u;

    // Compare the cell centre with the leaf centre without floats.
    if (cellU * 2 + 1 > cellCount)
        quadrant += 1u;

    if (cellV * 2 + 1 > cellCount)
        quadrant += 2u;

    return quadrant;
}


// Resolve one neighbour leaf for each of the two cells that touch this face
// edge. The count pass and the build pass must use exactly this function.
bool TryResolveBoundaryCellNeighborSlots(
    VoxelActiveLeaf leaf,
    VoxelActiveLeafNeighborTopology topology,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB,
    out uint neighborSlot0,
    out uint neighborSlot1)
{
    neighborSlot0 = 0u;
    neighborSlot1 = 0u;

    int3 cell0;
    int3 cell1;

    GetFineBoundaryCells(
        face,
        orientation,
        edgeA,
        edgeB,
        cell0,
        cell1
    );

    uint node0 =
        GetBoundaryNeighborNodeIndex(
            topology,
            face,
            GetFaceCellQuadrant(
                leaf,
                face,
                cell0
            )
        );

    if (!TryResolveBoundaryNeighborSlot(
        node0,
        neighborSlot0))
    {
        return false;
    }

    uint node1 =
        GetBoundaryNeighborNodeIndex(
            topology,
            face,
            GetFaceCellQuadrant(
                leaf,
                face,
                cell1
            )
        );

    if (!TryResolveBoundaryNeighborSlot(
        node1,
        neighborSlot1))
    {
        return false;
    }

    return true;
}


int3 MapFineCellToCoarseCell(
    VoxelActiveLeaf fineLeaf,
    int3 fineCell,
    VoxelActiveLeaf coarseLeaf)
{
    int fineStride =
        GetLODLatticeStride(
            (int) fineLeaf.lod
        );

    int coarseStride =
        GetLODLatticeStride(
            (int) coarseLeaf.lod
        );

    if (fineStride <= 0 ||
        coarseStride <= 0)
    {
        return int3(
            -1,
            -1,
            -1
        );
    }

    int3 fineCellCanonicalOrigin =
        fineLeaf.canonicalOrigin +
        fineCell *
        fineStride;

    int3 relative =
        fineCellCanonicalOrigin -
        coarseLeaf.canonicalOrigin;

    float3 coarseCellFloat =
        floor(
            (float3) relative /
            (float) coarseStride
        );

    int3 coarseCell =
        (int3) coarseCellFloat;

    int lastCell =
        CellCount - 1;

    coarseCell =
        clamp(
            coarseCell,
            int3(0, 0, 0),
            int3(
                lastCell,
                lastCell,
                lastCell
            )
        );

    return coarseCell;
}


void DecodeBoundaryWorkIndex(
    uint linearIndex,
    out uint face,
    out uint quadrant,
    out uint orientation,
    out uint edgeA,
    out uint edgeB)
{
    uint resolutionU =
        (uint) CellCount;

    uint minorResolutionU =
        (resolutionU > 0u)
        ? resolutionU - 1u
        : 0u;

    uint edgeCount =
        resolutionU *
        minorResolutionU;

    uint orientationCount =
        edgeCount *
        2u;

    uint quadrantCount =
        orientationCount *
        4u;

    if (quadrantCount == 0u)
    {
        face = 0u;
        quadrant = 0u;
        orientation = 0u;
        edgeA = 0u;
        edgeB = 1u;

        return;
    }

    face =
        linearIndex /
        quadrantCount;

    uint faceRemainder =
        linearIndex -
        face *
        quadrantCount;

    quadrant =
        faceRemainder /
        orientationCount;

    uint quadrantRemainder =
        faceRemainder -
        quadrant *
        orientationCount;

    orientation =
        quadrantRemainder /
        edgeCount;

    uint edgeIndex =
        quadrantRemainder -
        orientation *
        edgeCount;

    edgeA =
        edgeIndex %
        resolutionU;

    edgeB =
        edgeIndex /
        resolutionU;

    edgeB += 1u;

    if (face >= 6u)
        face = 5u;

    if (quadrant >= 4u)
        quadrant = 3u;

    if (orientation >= 2u)
        orientation = 1u;
}


void DecodeBoundaryIntersectionWorkIndex(
    uint linearIndex,
    uint resolution,
    out uint face,
    out uint orientation,
    out uint edgeA,
    out uint edgeB)
{
    // A chunk has twelve geometric edges.  The previous implementation
    // visited only the three negative/negative edges, which left the other
    // edge configurations unstitched when the incident leaves had mixed LODs.
    uint group = linearIndex / resolution;

    edgeA =
        linearIndex -
        group *
        resolution;

    edgeB = 0u;

    if (group < 4u)
    {
        // X-parallel edge: select its Y face and the Z-side edge.
        face = (group & 1u) != 0u ? 3u : 2u;
        orientation = 0u;
        edgeB = (group & 2u) != 0u ? resolution : 0u;
        return;
    }

    if (group < 8u)
    {
        // Y-parallel edge: select its X face and the Z-side edge.
        uint localGroup = group - 4u;
        face = (localGroup & 1u) != 0u ? 1u : 0u;
        orientation = 0u;
        edgeB = (localGroup & 2u) != 0u ? resolution : 0u;
        return;
    }

    // Z-parallel edge: select its X face and the Y-side edge.
    uint localGroup = group - 8u;
    face = (localGroup & 1u) != 0u ? 1u : 0u;
    orientation = 1u;
    edgeB = (localGroup & 2u) != 0u ? resolution : 0u;
}


uint GetBoundaryIntersectionSecondFace(
    uint face,
    uint orientation,
    uint edgeB)
{
    uint side = edgeB == 0u ? 0u : 1u;

    if (face == 2u || face == 3u)
    {
        return 4u + side;
    }

    if (face == 0u || face == 1u)
    {
        if (orientation == 0u)
            return 4u + side;

        return 2u + side;
    }

    return 2u + side;
}


float3 GetBoundaryIntersectionCanonicalPoint(
    VoxelActiveLeaf leaf,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    float sideOffset = edgeB == 0u ? 0.25f : (float) CellCount - 0.25f;
    float normalOffset = (face & 1u) != 0u
        ? (float) CellCount - 0.25f
        : 0.25f;
    float3 local;

    if (face < 2u)
    {
        local = orientation == 0u
            ? float3(normalOffset, (float) edgeA + 0.5f, sideOffset)
            : float3(normalOffset, sideOffset, (float) edgeA + 0.5f);
    }
    else if (face < 4u)
    {
        local = orientation == 0u
            ? float3((float) edgeA + 0.5f, normalOffset, sideOffset)
            : float3(sideOffset, normalOffset, (float) edgeA + 0.5f);
    }
    else
    {
        local = orientation == 0u
            ? float3((float) edgeA + 0.5f, sideOffset, normalOffset)
            : float3(sideOffset, (float) edgeA + 0.5f, normalOffset);
    }

    return (float3) leaf.canonicalOrigin +
        local * (float) GetLODLatticeStride((int) leaf.lod);
}


uint GetBoundaryIntersectionQuadrantInLeaf(
    VoxelActiveLeaf leaf,
    uint pointFace,
    uint orientation,
    uint edgeA,
    uint edgeB,
    uint queryFace)
{
    float3 canonicalPoint = GetBoundaryIntersectionCanonicalPoint(
        leaf,
        pointFace,
        orientation,
        edgeA,
        edgeB
    );

    float3 center = (float3) leaf.canonicalOrigin +
        (float) (GetLODLatticeStride((int) leaf.lod) * CellCount) * 0.5f;

    uint tangentU = queryFace < 2u ? 1u : (queryFace < 4u ? 0u : 0u);
    uint tangentV = queryFace < 2u ? 2u : (queryFace < 4u ? 2u : 1u);
    bool highU = canonicalPoint[tangentU] > center[tangentU];
    bool highV = canonicalPoint[tangentV] > center[tangentV];
    return (highU ? 1u : 0u) + (highV ? 2u : 0u);
}


uint GetBoundaryIntersectionQuadrantOnNeighbor(
    VoxelActiveLeaf leaf,
    VoxelActiveLeaf neighbor,
    uint pointFace,
    uint orientation,
    uint edgeA,
    uint edgeB,
    uint queryFace)
{
    float3 canonicalPoint = GetBoundaryIntersectionCanonicalPoint(
        leaf,
        pointFace,
        orientation,
        edgeA,
        edgeB
    );

    float3 neighborOrigin = (float3) neighbor.canonicalOrigin;
    float neighborSpan = (float) (GetLODLatticeStride((int) neighbor.lod) * CellCount);
    float3 neighborCenter = neighborOrigin + neighborSpan * 0.5f;

    uint tangentU = queryFace < 2u ? 1u : 0u;
    uint tangentV = queryFace < 4u ? 2u : 1u;
    bool highU = canonicalPoint[tangentU] > neighborCenter[tangentU];
    bool highV = canonicalPoint[tangentV] > neighborCenter[tangentV];
    return (highU ? 1u : 0u) + (highV ? 2u : 0u);
}


int3 GetBoundaryIntersectionCurrentCell(
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    int lastCell =
        CellCount - 1;

    int normalCell = (face & 1u) != 0u ? lastCell : 0;
    int otherEdgeCell = edgeB == 0u ? 0 : lastCell;

    if (face < 2u)
    {
        return orientation == 0u
            ? int3(normalCell, (int) edgeA, otherEdgeCell)
            : int3(normalCell, otherEdgeCell, (int) edgeA);
    }

    if (face < 4u)
    {
        return orientation == 0u
            ? int3((int) edgeA, normalCell, otherEdgeCell)
            : int3(otherEdgeCell, normalCell, (int) edgeA);
    }

    return orientation == 0u
        ? int3((int) edgeA, otherEdgeCell, normalCell)
        : int3(otherEdgeCell, (int) edgeA, normalCell);
}


// The cells of a corner ring lie one step beyond this leaf's face: the cell
// across the face and the cell past the end of the edge. This returns the
// cells to map into the neighbour frames. The real boundary cells stay in use
// for this leaf's own vertex lookup.
bool IsCanonicalPointInsideLeaf(
    int3 canonicalPoint,
    VoxelActiveLeaf leaf)
{
    // One leaf spans CellCount cells of its own lattice stride. The earlier
    // *2 made the test accept a region twice as large as the leaf.
    int span =
        GetLODLatticeStride((int) leaf.lod) *
        CellCount;

    if (span <= 0)
        return false;

    int3 minCorner =
        leaf.canonicalOrigin;

    int3 maxCorner =
        minCorner +
        int3(span, span, span);

    return
        canonicalPoint.x >= minCorner.x &&
        canonicalPoint.x < maxCorner.x &&
        canonicalPoint.y >= minCorner.y &&
        canonicalPoint.y < maxCorner.y &&
        canonicalPoint.z >= minCorner.z &&
        canonicalPoint.z < maxCorner.z;
}


int3 GetBoundaryIntersectionMapCell(
    int3 currentCell,
    uint face,
    uint orientation,
    bool shiftOtherAxis)
{
    int3 mapCell =
        currentCell;

    int otherAxis =
        0;

    if (face < 2u)
        otherAxis = orientation == 0u ? 2 : 1;
    else if (face < 4u)
        otherAxis = orientation == 0u ? 2 : 0;
    else
        otherAxis = orientation == 0u ? 1 : 0;

    int otherValue =
        otherAxis == 0
        ? currentCell.x
        : (otherAxis == 1 ? currentCell.y : currentCell.z);

    int lastCell =
        (int) CellCount - 1;

    // Two leaves touch face to face, so the neighbour cell that meets the seam
    // is the neighbour's OWN boundary cell. Force it: a mapped index lands on
    // the cell on the wrong side when the neighbour covers the seam inside its
    // own leaf.
    int normalCell =
        ((face & 1u) != 0u)
        ? 0
        : lastCell;

    // The cell past the end of the edge lies one unit outside this leaf, so map
    // it from the index just outside the cell range. That lets a coarser
    // neighbour answer with the cell just past the corner.
    int beyondOther =
        otherValue <= 0
        ? -1
        : (int) CellCount;

    // The cell that meets the seam along the edge is the neighbour's own
    // boundary cell: the two leaves touch face to face.
    int boundaryOther =
        otherValue <= 0
        ? lastCell
        : 0;

    int normalAxis =
        (int) (face >> 1u);

    // Do not rewrite the cell here. MapFineCellToCoarseCell maps this same
    // geometric cell into the neighbour frame (canonical origin, stride,
    // floor + clamp), which puts it on the neighbour's boundary cell.
    return mapCell;
}


bool TryResolveBoundaryIntersectionLeafSlots(
    VoxelActiveLeaf leaf,
    VoxelActiveLeafNeighborTopology topology,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB,
    out uint faceNeighborSlot,
    out uint secondNeighborSlot,
    out uint diagonalSlot)
{
    faceNeighborSlot = 0u;
    secondNeighborSlot = 0u;
    diagonalSlot = 0u;

    uint secondFace =
        GetBoundaryIntersectionSecondFace(
            face,
            orientation,
            edgeB
        );

    if (secondFace >= 6u)
        return false;

    uint faceNeighborNode =
        GetBoundaryNeighborNodeIndex(
            topology,
            face,
            GetBoundaryIntersectionQuadrantInLeaf(
                leaf,
                face,
                orientation,
                edgeA,
                edgeB,
                face
            )
        );

    if (!TryResolveBoundaryNeighborSlot(
        faceNeighborNode,
        faceNeighborSlot))
    {
        return false;
    }

    uint secondNeighborNode =
        GetBoundaryNeighborNodeIndex(
            topology,
            secondFace,
            GetBoundaryIntersectionQuadrantInLeaf(
                leaf,
                face,
                orientation,
                edgeA,
                edgeB,
                secondFace
            )
        );

    if (!TryResolveBoundaryNeighborSlot(
        secondNeighborNode,
        secondNeighborSlot))
    {
        return false;
    }

    VoxelActiveLeafNeighborTopology
        faceNeighborTopology =
        ActiveLeafNeighborTopologyReadBuffer[
            faceNeighborNode
        ];

    VoxelActiveLeaf faceNeighborLeaf =
        ActiveLeafReadBuffer[faceNeighborSlot];

    VoxelActiveLeaf secondNeighborLeaf =
        ActiveLeafReadBuffer[secondNeighborSlot];

    uint diagonalQuadrant =
        GetBoundaryIntersectionQuadrantOnNeighbor(
            leaf,
            faceNeighborLeaf,
            face,
            orientation,
            edgeA,
            edgeB,
            secondFace
        );

    uint diagonalNode =
        GetBoundaryNeighborNodeIndex(
            faceNeighborTopology,
            secondFace,
            diagonalQuadrant
        );

    if (diagonalNode ==
        VOXEL_INVALID_NODE_INDEX)
    {
        // The second plane can run through the inside of a larger neighbour
        // leaf: a leaf only reports neighbours across its own faces, so the
        // lookup comes back empty. That larger leaf is then part of its own
        // corner ring. Use it as the diagonal instead of dropping the corner.
        int stride =
            GetLODLatticeStride((int) faceNeighborLeaf.lod);

        int3 cornerCell =
            GetBoundaryIntersectionCurrentCell(
                face,
                orientation,
                edgeA,
                edgeB
            );

        int3 cornerMapCell =
            GetBoundaryIntersectionMapCell(
                cornerCell,
                face,
                orientation,
                true
            );

        int3 diagonalPoint =
            faceNeighborLeaf.canonicalOrigin +
            cornerMapCell * stride +
            int3(stride / 2, stride / 2, stride / 2);

        if (IsCanonicalPointInsideLeaf(
            diagonalPoint,
            faceNeighborLeaf))
        {
            diagonalNode = faceNeighborNode;
        }
        else if (IsCanonicalPointInsideLeaf(
            diagonalPoint,
            secondNeighborLeaf))
        {
            diagonalNode = secondNeighborNode;
        }
        else
        {
            return false;
        }
    }

    // The diagonal cell must belong to the leaf that really contains it. When a
    // coarser face neighbour covers the corner, that neighbour is the diagonal
    // itself; the lookup across the second face returns a leaf that does not
    // contain the point, and its mapped cell lands on the wrong side.
    {
        int probeStride = GetLODLatticeStride((int) leaf.lod);

        int3 probeCell =
            GetBoundaryIntersectionCurrentCell(
                face,
                orientation,
                edgeA,
                edgeB
            );

        int probeNormalAxis = (int) (face >> 1u);
        int probeOtherAxis = face < 2u
            ? (orientation == 0u ? 2 : 1)
            : (face < 4u
                ? (orientation == 0u ? 2 : 0)
                : (orientation == 0u ? 1 : 0));

        // No dynamic component index here: it makes the dx12 compiler unroll
        // a loop it cannot unroll and the kernel fails to compile.
        int normalSign = ((face & 1u) != 0u) ? 1 : -1;
        int otherSign = (edgeB == 0u) ? -1 : 1;

        int3 probeStep = int3(0, 0, 0);

        if (probeNormalAxis == 0)
            probeStep.x = normalSign;
        else if (probeNormalAxis == 1)
            probeStep.y = normalSign;
        else
            probeStep.z = normalSign;

        if (probeOtherAxis == 0)
            probeStep.x = otherSign;
        else if (probeOtherAxis == 1)
            probeStep.y = otherSign;
        else
            probeStep.z = otherSign;

        int3 probePoint =
            leaf.canonicalOrigin +
            (probeCell + probeStep) * probeStride +
            int3(probeStride / 2, probeStride / 2, probeStride / 2);

        if (IsCanonicalPointInsideLeaf(probePoint, faceNeighborLeaf))
        {
            diagonalNode = faceNeighborNode;
        }
        else if (IsCanonicalPointInsideLeaf(probePoint, secondNeighborLeaf))
        {
            diagonalNode = secondNeighborNode;
        }
    }

    // The build pass reads this slot, so it must be resolved here too.
    if (!TryResolveBoundaryNeighborSlot(
        diagonalNode,
        diagonalSlot))
    {
        return false;
    }

    return true;
}


bool IsBoundaryIntersectionOwner(
    VoxelActiveLeaf leaf,
    VoxelActiveLeaf faceNeighbor,
    VoxelActiveLeaf secondNeighbor,
    VoxelActiveLeaf diagonal)
{
    // Resolve each primal edge at its finest incident resolution.  Equal-LOD
    // ties use node index so exactly one of the four leaves emits its polygon.
    if (faceNeighbor.lod < leaf.lod ||
        secondNeighbor.lod < leaf.lod ||
        diagonal.lod < leaf.lod)
    {
        return false;
    }

    if (faceNeighbor.lod == leaf.lod &&
        faceNeighbor.nodeIndex < leaf.nodeIndex)
    {
        return false;
    }

    if (secondNeighbor.lod == leaf.lod &&
        secondNeighbor.nodeIndex < leaf.nodeIndex)
    {
        return false;
    }

    if (diagonal.lod == leaf.lod &&
        diagonal.nodeIndex < leaf.nodeIndex)
    {
        return false;
    }

    return true;
}


float3 GetBoundaryExpectedNormal(
    float3 p0,
    float3 p1)
{
    float3 boundaryCenter =
        (p0 + p1) *
        0.5f;

    float3 normal =
        EstimateNormal(
            boundaryCenter
        );

    return SafeNormalize(
        normal,
        float3(
            0.0f,
            1.0f,
            0.0f
        )
    );
}


float3 GetBoundaryPolygonNormal(
    float3 p0,
    float3 p1,
    float3 p2,
    float3 p3)
{
    float3 normal =
        cross(
            p1 - p0,
            p2 - p0
        );

    float normalLengthSquared =
        dot(
            normal,
            normal
        );

    if (normalLengthSquared <
        1e-12f)
    {
        normal =
            cross(
                p2 - p0,
                p3 - p0
            );
    }

    return SafeNormalize(
        normal,
        float3(
            0.0f,
            1.0f,
            0.0f
        )
    );
}


bool ShouldReverseBoundaryPolygonWinding(
    float3 p0,
    float3 p1,
    float3 p2,
    float3 p3,
    float3 expectedNormal)
{
    float3 polygonNormal =
        GetBoundaryPolygonNormal(
            p0,
            p1,
            p2,
            p3
        );

    return dot(
        polygonNormal,
        expectedNormal
    ) < 0.0f;
}


void WriteBoundaryTriangle(
    uint baseIndex,
    uint a,
    uint b,
    uint c)
{
    // A triangle with a repeated index has no area and would add a self edge
    // to the mesh, so it is never written.
    if (a == b ||
        b == c ||
        a == c)
    {
        return;
    }

    WriteOutwardTriangle(
        baseIndex,
        a,
        b,
        c
    );
}


void WriteBoundaryQuad(
    uint baseIndex,
    uint a,
    uint b,
    uint c,
    uint d)
{
    WriteOutwardTriangle(
        baseIndex,
        a,
        b,
        c
    );

    WriteOutwardTriangle(
        baseIndex + 3u,
        a,
        c,
        d
    );
}


void AppendBoundaryQuad(
    uint leafSlot,
    uint a,
    uint b,
    uint c,
    uint d)
{
    uint localIndexOffset;

    InterlockedAdd(
        ActiveLeafMeshIndexCounterBuffer[
            leafSlot
        ],
        6u,
        localIndexOffset
    );

    VoxelLeafMeshInfo info =
        ActiveLeafMeshInfoReadBuffer[
            leafSlot
        ];

    if (info.indexCapacity < 6u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_OVERFLOW_INDEX_WRITE
        );
        return;
    }

    if (localIndexOffset >
        info.indexCapacity - 6u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_OVERFLOW_INDEX_WRITE
        );
        return;
    }

    // Diagnostic: count transition polygons in upper 16 bits of
    // MeshOverflowFlagsBuffer (avoids exceeding the 8-UAV limit).
    InterlockedAdd(
        MeshOverflowFlagsBuffer[0],
        1u << 16
    );

    uint baseIndex =
        info.indexBase +
        localIndexOffset;

    WriteBoundaryQuad(
        baseIndex,
        a,
        b,
        c,
        d
    );

}


void AppendBoundaryTriangle(
    uint leafSlot,
    uint a,
    uint b,
    uint c)
{
    uint localIndexOffset;

    InterlockedAdd(
        ActiveLeafMeshIndexCounterBuffer[
            leafSlot
        ],
        3u,
        localIndexOffset
    );

    VoxelLeafMeshInfo info =
        ActiveLeafMeshInfoReadBuffer[
            leafSlot
        ];

    if (info.indexCapacity < 3u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_OVERFLOW_INDEX_WRITE
        );
        return;
    }

    if (localIndexOffset >
        info.indexCapacity - 3u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_OVERFLOW_INDEX_WRITE
        );
        return;
    }

    InterlockedAdd(
        MeshOverflowFlagsBuffer[0],
        1u << 16
    );

    uint baseIndex =
        info.indexBase +
        localIndexOffset;

    WriteBoundaryTriangle(
        baseIndex,
        a,
        b,
        c
    );
}


void AppendBoundaryPolygon(
    uint leafSlot,
    uint a,
    uint b,
    uint c,
    uint d,
    bool validA,
    bool validB,
    bool validC,
    bool validD,
    bool reverseWinding)
{
    uint unique0 = 0u;
    uint unique1 = 0u;
    uint unique2 = 0u;
    uint unique3 = 0u;

    uint uniqueCount = 0u;

    if (validA)
    {
        unique0 =
            a;

        uniqueCount =
            1u;
    }

    if (validB)
    {
        bool duplicate =
            validA &&
            b == a;

        if (!duplicate)
        {
            if (uniqueCount == 0u)
            {
                unique0 =
                    b;

                uniqueCount =
                    1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 =
                    b;

                uniqueCount =
                    2u;
            }
        }
    }

    if (validC)
    {
        bool duplicateA =
            validA &&
            c == a;

        bool duplicateB =
            validB &&
            c == b;

        if (!duplicateA &&
            !duplicateB)
        {
            if (uniqueCount == 0u)
            {
                unique0 =
                    c;

                uniqueCount =
                    1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 =
                    c;

                uniqueCount =
                    2u;
            }
            else if (uniqueCount == 2u)
            {
                unique2 =
                    c;

                uniqueCount =
                    3u;
            }
        }
    }

    if (validD)
    {
        bool duplicateA =
            validA &&
            d == a;

        bool duplicateB =
            validB &&
            d == b;

        bool duplicateC =
            validC &&
            d == c;

        if (!duplicateA &&
            !duplicateB &&
            !duplicateC)
        {
            if (uniqueCount == 0u)
            {
                unique0 =
                    d;

                uniqueCount =
                    1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 =
                    d;

                uniqueCount =
                    2u;
            }
            else if (uniqueCount == 2u)
            {
                unique2 =
                    d;

                uniqueCount =
                    3u;
            }
            else if (uniqueCount == 3u)
            {
                unique3 =
                    d;

                uniqueCount =
                    4u;
            }
        }
    }

    if (uniqueCount < 3u)
        return;

    if (reverseWinding)
    {
        if (uniqueCount == 3u)
        {
            uint tempTriangle =
                unique1;

            unique1 =
                unique2;

            unique2 =
                tempTriangle;
        }
        else
        {
            uint tempQuad =
                unique1;

            unique1 =
                unique3;

            unique3 =
                tempQuad;
        }
    }

    if (uniqueCount == 3u)
    {
        AppendBoundaryTriangle(
            leafSlot,
            unique0,
            unique1,
            unique2
        );

        return;
    }

    AppendBoundaryQuad(
        leafSlot,
        unique0,
        unique1,
        unique2,
        unique3
    );
}


void BuildBoundaryIntersectionEdge(
    uint currentLeafSlot,
    VoxelActiveLeaf currentLeaf,
    VoxelActiveLeafNeighborTopology topology,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    uint faceNeighborSlot;
    uint secondNeighborSlot;
    uint diagonalSlot;

    if (!TryResolveBoundaryIntersectionLeafSlots(
        currentLeaf,
        topology,
        face,
        orientation,
        edgeA,
        edgeB,
        faceNeighborSlot,
        secondNeighborSlot,
        diagonalSlot))
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_INTERSECTION_NO_SLOT
        );
        return;
    }

    VoxelActiveLeaf faceNeighborLeaf =
        ActiveLeafReadBuffer[
            faceNeighborSlot
        ];

    VoxelActiveLeaf secondNeighborLeaf =
        ActiveLeafReadBuffer[
            secondNeighborSlot
        ];

    VoxelActiveLeaf diagonalLeaf =
        ActiveLeafReadBuffer[
            diagonalSlot
        ];

    if (!IsBoundaryIntersectionOwner(
        currentLeaf,
        faceNeighborLeaf,
        secondNeighborLeaf,
        diagonalLeaf))
    {
        return;
    }

    float3 p0;
    float3 p1;

    GetBoundaryFaceEdgePoints(
        currentLeaf,
        face,
        orientation,
        edgeA,
        edgeB,
        p0,
        p1
    );

    float da =
        SampleDensity(p0);

    float db =
        SampleDensity(p1);

    if (!IsSignChange(
        da,
        db))
    {
        return;
    }

    int3 currentCell =
        GetBoundaryIntersectionCurrentCell(
        face,
        orientation,
        edgeA,
        edgeB
    );

    // The face neighbour sits across the seam at the same place along the edge,
    // so only the seam axis moves. The second and diagonal cells lie past the
    // end of the edge, so both axes move by one cell.
    int3 faceMapCell =
        GetBoundaryIntersectionMapCell(
            currentCell,
            face,
            orientation,
            false
        );

    int3 cornerMapCell =
        GetBoundaryIntersectionMapCell(
            currentCell,
            face,
            orientation,
            true
        );

    int3 faceNeighborCell = MapFineCellToCoarseCell(
        currentLeaf,
        faceMapCell,
        faceNeighborLeaf
    );

    int3 secondNeighborCell = MapFineCellToCoarseCell(
        currentLeaf,
        cornerMapCell,
        secondNeighborLeaf
    );

    int3 diagonalCell = MapFineCellToCoarseCell(
        currentLeaf,
        cornerMapCell,
        diagonalLeaf
    );

    uint localCurrent =
        GetVertexIndex(
            currentCell.x,
            currentCell.y,
            currentCell.z
        );

    uint localFaceNeighbor =
        GetVertexIndex(
            faceNeighborCell.x,
            faceNeighborCell.y,
            faceNeighborCell.z
        );

    uint localSecondNeighbor =
        GetVertexIndex(
            secondNeighborCell.x,
            secondNeighborCell.y,
            secondNeighborCell.z
        );

    uint localDiagonal =
        GetVertexIndex(
            diagonalCell.x,
            diagonalCell.y,
            diagonalCell.z
        );

    uint currentVertex;
    uint faceNeighborVertex;
    uint secondNeighborVertex;
    uint diagonalVertex;

    bool validCurrent =
        TryGetLeafVertex(
            currentLeafSlot,
            localCurrent,
            currentVertex
        );

    bool validFaceNeighbor =
        TryGetLeafVertex(
            faceNeighborSlot,
            localFaceNeighbor,
            faceNeighborVertex
        );

    bool validSecondNeighbor =
        TryGetLeafVertex(
            secondNeighborSlot,
            localSecondNeighbor,
            secondNeighborVertex
        );

    bool validDiagonal =
        TryGetLeafVertex(
            diagonalSlot,
            localDiagonal,
            diagonalVertex
        );

    uint validCount = 0u;
    validCount += validCurrent ? 1u : 0u;
    validCount += validFaceNeighbor ? 1u : 0u;
    validCount += validSecondNeighbor ? 1u : 0u;
    validCount += validDiagonal ? 1u : 0u;

    // All four incident dual vertices are required: a partial polygon would
    // bridge cells that do not touch.
    if (validCount < 4u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_INTERSECTION_MISSING_VERTEX
        );
        return;
    }

    float3 polygonP0 =
        GetCellWorldPosition(
            currentLeaf,
            currentCell
        );

    float3 polygonP1 =
        GetCellWorldPosition(
            faceNeighborLeaf,
            faceNeighborCell
        );

    float3 polygonP2 =
        GetCellWorldPosition(
            diagonalLeaf,
            diagonalCell
        );

    float3 polygonP3 =
        GetCellWorldPosition(
            secondNeighborLeaf,
            secondNeighborCell
        );

    float3 expectedNormal =
        GetBoundaryExpectedNormal(
            p0,
            p1
        );

    bool reverseWinding =
        ShouldReverseBoundaryPolygonWinding(
            polygonP0,
            polygonP1,
            polygonP2,
            polygonP3,
            expectedNormal
        );

    InterlockedOr(
        MeshOverflowFlagsBuffer[0],
        MESH_DIAGNOSTIC_WRITE_INTERSECTION
    );

    AppendBoundaryPolygon(
        currentLeafSlot,
        currentVertex,
        faceNeighborVertex,
        diagonalVertex,
        secondNeighborVertex,
        validCurrent,
        validFaceNeighbor,
        validDiagonal,
        validSecondNeighbor,
        reverseWinding
    );
}


void BuildSameLodBoundaryEdge(
    uint currentLeafSlot,
    VoxelActiveLeaf currentLeaf,
    uint neighborLeafSlot,
    VoxelActiveLeaf neighborLeaf,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    float3 p0;
    float3 p1;

    GetBoundaryFaceEdgePoints(
        currentLeaf,
        face,
        orientation,
        edgeA,
        edgeB,
        p0,
        p1
    );

    float da =
        SampleDensity(p0);

    float db =
        SampleDensity(p1);

    if (!IsSignChange(
        da,
        db))
    {
        return;
    }

    int3 current0;
    int3 current1;
    int3 neighbor0;
    int3 neighbor1;

    GetSameLodBoundaryCells(
        face,
        orientation,
        edgeA,
        edgeB,
        current0,
        current1,
        neighbor0,
        neighbor1
    );

    // The neighbour can sit in another quadrant and other half of the face,
    // so map the two cells into the neighbour frame instead of reusing the
    // local indices. This is exact when both leaves share the same frame.
    neighbor0 =
        MapFineCellToCoarseCell(
            currentLeaf,
            current0,
            neighborLeaf
        );

    neighbor1 =
        MapFineCellToCoarseCell(
            currentLeaf,
            current1,
            neighborLeaf
        );

    float3 polygonP0 =
        GetCellWorldPosition(
            currentLeaf,
            current0
        );

    float3 polygonP1 =
        GetCellWorldPosition(
            currentLeaf,
            current1
        );

    float3 polygonP2 =
        GetCellWorldPosition(
            neighborLeaf,
            neighbor1
        );

    float3 polygonP3 =
        GetCellWorldPosition(
            neighborLeaf,
            neighbor0
        );

    float3 expectedNormal =
        GetBoundaryExpectedNormal(
            p0,
            p1
        );

    bool reverseWinding =
        ShouldReverseBoundaryPolygonWinding(
            polygonP0,
            polygonP1,
            polygonP2,
            polygonP3,
            expectedNormal
        );

    uint localCurrent0 =
        GetVertexIndex(
            current0.x,
            current0.y,
            current0.z
        );

    uint localCurrent1 =
        GetVertexIndex(
            current1.x,
            current1.y,
            current1.z
        );

    uint localNeighbor0 =
        GetVertexIndex(
            neighbor0.x,
            neighbor0.y,
            neighbor0.z
        );

    uint localNeighbor1 =
        GetVertexIndex(
            neighbor1.x,
            neighbor1.y,
            neighbor1.z
        );

    uint currentVertex0;
    uint currentVertex1;
    uint neighborVertex0;
    uint neighborVertex1;

    bool validCurrent0 =
        TryGetLeafVertex(
            currentLeafSlot,
            localCurrent0,
            currentVertex0
        );

    bool validCurrent1 =
        TryGetLeafVertex(
            currentLeafSlot,
            localCurrent1,
            currentVertex1
        );

    bool validNeighbor0 =
        TryGetLeafVertex(
            neighborLeafSlot,
            localNeighbor0,
            neighborVertex0
        );

    bool validNeighbor1 =
        TryGetLeafVertex(
            neighborLeafSlot,
            localNeighbor1,
            neighborVertex1
        );

    if (!validCurrent0 ||
        !validCurrent1 ||
        !validNeighbor0 ||
        !validNeighbor1)
    {
        return;
    }

    InterlockedOr(
        MeshOverflowFlagsBuffer[0],
        MESH_DIAGNOSTIC_WRITE_SAME_LOD
    );

    AppendBoundaryPolygon(
        currentLeafSlot,
        currentVertex0,
        currentVertex1,
        neighborVertex1,
        neighborVertex0,
        true,
        true,
        true,
        true,
        reverseWinding
    );
}


void BuildCoarseFineTransitionEdge(
    uint coarseLeafSlot,
    VoxelActiveLeaf coarseLeaf,
    uint fineLeafSlot,
    VoxelActiveLeaf fineLeaf,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    if ((int) coarseLeaf.lod !=
        (int) fineLeaf.lod + 1)
    {
        return;
    }

    float3 p0;
    float3 p1;

    GetBoundaryFaceEdgePoints(
        fineLeaf,
        face ^ 1u,
        orientation,
        edgeA,
        edgeB,
        p0,
        p1
    );

    float da =
        SampleDensity(p0);

    float db =
        SampleDensity(p1);

    if (!IsSignChange(
        da,
        db))
    {
        return;
    }

    int3 fineCell0;
    int3 fineCell1;

    GetFineBoundaryCells(
        face ^ 1u,
        orientation,
        edgeA,
        edgeB,
        fineCell0,
        fineCell1
    );

    int3 coarseCell0 =
        MapFineCellToCoarseCell(
            fineLeaf,
            fineCell0,
            coarseLeaf
        );

    int3 coarseCell1 =
        MapFineCellToCoarseCell(
            fineLeaf,
            fineCell1,
            coarseLeaf
        );

    uint localFine0 =
        GetVertexIndex(
            fineCell0.x,
            fineCell0.y,
            fineCell0.z
        );

    uint localFine1 =
        GetVertexIndex(
            fineCell1.x,
            fineCell1.y,
            fineCell1.z
        );

    uint localCoarse0 =
        GetVertexIndex(
            coarseCell0.x,
            coarseCell0.y,
            coarseCell0.z
        );

    uint localCoarse1 =
        GetVertexIndex(
            coarseCell1.x,
            coarseCell1.y,
            coarseCell1.z
        );

    uint fineVertex0;
    uint fineVertex1;
    uint coarseVertex0;
    uint coarseVertex1;

    bool validFine0 =
        TryGetLeafVertex(
            fineLeafSlot,
            localFine0,
            fineVertex0
        );

    bool validFine1 =
        TryGetLeafVertex(
            fineLeafSlot,
            localFine1,
            fineVertex1
        );

    bool validCoarse0 =
        TryGetLeafVertex(
            coarseLeafSlot,
            localCoarse0,
            coarseVertex0
        );

    bool validCoarse1 =
        TryGetLeafVertex(
            coarseLeafSlot,
            localCoarse1,
            coarseVertex1
        );

    if (!validFine0 &&
        !validFine1 &&
        !validCoarse0 &&
        !validCoarse1)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_TRANSITION_MISSING_VERTICES
        );
        return;
    }

    uint v0 =
        coarseVertex0;

    uint v1 =
        coarseVertex1;

    uint v2 =
        fineVertex1;

    uint v3 =
        fineVertex0;

    bool val0 =
        validCoarse0;

    bool val1 =
        validCoarse1;

    bool val2 =
        validFine1;

    bool val3 =
        validFine0;

    uint validVertexCount = 0u;
    validVertexCount += val0 ? 1u : 0u;
    validVertexCount += val1 ? 1u : 0u;
    validVertexCount += val2 ? 1u : 0u;
    validVertexCount += val3 ? 1u : 0u;

    if (validVertexCount < 3u)
    {
        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_TRANSITION_MISSING_VERTICES
        );
    }

    bool baseNormalMatchesPositiveEdge = false;

    if (face == 0u)
        baseNormalMatchesPositiveEdge = (orientation == 0u);
    else if (face == 1u)
        baseNormalMatchesPositiveEdge = (orientation == 1u);
    else if (face == 2u)
        baseNormalMatchesPositiveEdge = (orientation == 1u);
    else if (face == 3u)
        baseNormalMatchesPositiveEdge = (orientation == 0u);
    else if (face == 4u)
        baseNormalMatchesPositiveEdge = (orientation == 0u);
    else if (face == 5u)
        baseNormalMatchesPositiveEdge = (orientation == 1u);
    else
        return;

    bool insideToOutside = (da < 0.0f) && (db >= 0.0f);
    bool reverseWinding =
        (insideToOutside == baseNormalMatchesPositiveEdge);

    AppendBoundaryPolygon(
        coarseLeafSlot,
        v0,
        v1,
        v2,
        v3,
        val0,
        val1,
        val2,
        val3,
        reverseWinding
    );
}


uint EvaluateMinimalBoundaryEdge(
    uint fineLeafSlot,
    VoxelActiveLeaf fineLeaf,
    uint coarseLeafSlot0,
    VoxelActiveLeaf coarseLeaf0,
    uint coarseLeafSlot1,
    VoxelActiveLeaf coarseLeaf1,
    uint fineFace,
    uint orientation,
    uint edgeA,
    uint edgeB,
    uint straddleHalf,
    out uint outTargetSlot,
    out uint outIndex0,
    out uint outIndex1,
    out uint outIndex2,
    out uint outIndex3)
{
    outTargetSlot = coarseLeafSlot0;
    outIndex0 = 0u;
    outIndex1 = 0u;
    outIndex2 = 0u;
    outIndex3 = 0u;

    // The fine leaf stitches towards any coarser neighbour, not only to the
    // next LOD up: 2:1 balance still leaves diagonal and unbalanced faces
    // that differ by two or more levels.  The two cells of the edge map to
    // their own quadrant, so they can belong to two different coarse leaves.
        // Which leaf writes this polygon?
    //  - The leaf with the smaller cells writes the usual 2:1 transition quad.
    //  - Equal-LOD neighbours tie-break on node index, so one of the two writes.
    //  - When this leaf has the bigger cells and the two neighbours across the
    //    face are DIFFERENT leaves, the seam runs along their common border.
    //    Only this leaf reaches both of them, so it writes that quad, otherwise
    //    the ring around the edge has no polygon at all.
    int minimalDelta0 =
        (int) fineLeaf.lod -
        (int) coarseLeaf0.lod;

    int minimalDelta1 =
        (int) fineLeaf.lod -
        (int) coarseLeaf1.lod;

    bool straddleSeam =
        coarseLeafSlot0 !=
        coarseLeafSlot1 &&
        minimalDelta0 > 0 &&
        minimalDelta1 > 0;

    if (!straddleSeam)
    {
        if (minimalDelta0 > 0 ||
            minimalDelta1 > 0)
        {
            return 0u;
        }

        if (minimalDelta0 == 0 &&
            coarseLeaf0.nodeIndex <
            fineLeaf.nodeIndex)
        {
            return 0u;
        }

        if (minimalDelta1 == 0 &&
            coarseLeaf1.nodeIndex <
            fineLeaf.nodeIndex)
        {
            return 0u;
        }
    }

    // A straddle seam is written in two halves: one quad per smaller cell on
    // the far side of the seam. Each half is its own polygon, so this call
    // returns at most one polygon.
    if (straddleHalf != 0u &&
        !straddleSeam)
    {
        return 0u;
    }

    float3 p0;
    float3 p1;

    GetBoundaryFaceEdgePoints(
        fineLeaf,
        fineFace,
        orientation,
        edgeA,
        edgeB,
        p0,
        p1
    );

    float densityA =
        SampleDensity(p0);

    float densityB =
        SampleDensity(p1);

    if (!IsFiniteFloat(densityA) ||
        !IsFiniteFloat(densityB))
    {
        return 0u;
    }

    if (!IsSignChange(
        densityA,
        densityB))
    {
        return 0u;
    }

    int3 fineCell0;
    int3 fineCell1;

        GetFineBoundaryCells(
        fineFace,
        orientation,
        edgeA,
        edgeB,
        fineCell0,
        fineCell1
    );

    int3 coarseCell0 =
        MapFineCellToCoarseCell(
            fineLeaf,
            fineCell0,
            coarseLeaf0
        );

    int3 coarseCell1 =
        MapFineCellToCoarseCell(
            fineLeaf,
            fineCell1,
            coarseLeaf1
        );

    // Two leaves touch face to face, so the neighbour cell that meets the seam
    // is the neighbour's OWN boundary cell. Force it: a mapped index lands on
    // the cell on the wrong side when the neighbour covers the seam inside its
    // own leaf, and that leaves a hole.
    int minimalNormalAxis =
        (int) (fineFace >> 1u);

    int minimalNeighborBoundary =
        ((fineFace & 1u) != 0u)
        ? 0
        : (int) CellCount - 1;

    // No dynamic component index here: it makes the dx12 compiler unroll a
    // loop it cannot unroll and the kernel fails to compile.
    if (minimalNormalAxis == 0)
    {
        coarseCell0.x = minimalNeighborBoundary;
        coarseCell1.x = minimalNeighborBoundary;
    }
    else if (minimalNormalAxis == 1)
    {
        coarseCell0.y = minimalNeighborBoundary;
        coarseCell1.y = minimalNeighborBoundary;
    }
    else
    {
        coarseCell0.z = minimalNeighborBoundary;
        coarseCell1.z = minimalNeighborBoundary;
    }

    if (straddleSeam)
    {
        // The neighbour cells are half the size of this leaf's cells, so the
        // cell that touches the seam edge is the far half of the lower cell.
        // One step in the neighbour frame is half a cell here.
        int straddleAxis = 2;

        if (fineCell0.x != fineCell1.x)
            straddleAxis = 0;
        else if (fineCell0.y != fineCell1.y)
            straddleAxis = 1;

        int straddleValue0 =
            straddleAxis == 0
            ? fineCell0.x
            : (straddleAxis == 1 ? fineCell0.y : fineCell0.z);

        int straddleValue1 =
            straddleAxis == 0
            ? fineCell1.x
            : (straddleAxis == 1 ? fineCell1.y : fineCell1.z);

        bool lowerIsFirst =
            straddleValue0 <
            straddleValue1;

        int lastFineCell =
            CellCount - 1;

        if (straddleAxis == 0)
        {
            if (lowerIsFirst)
                coarseCell0.x = min(coarseCell0.x + 1, lastFineCell);
            else
                coarseCell1.x = min(coarseCell1.x + 1, lastFineCell);
        }
        else if (straddleAxis == 1)
        {
            if (lowerIsFirst)
                coarseCell0.y = min(coarseCell0.y + 1, lastFineCell);
            else
                coarseCell1.y = min(coarseCell1.y + 1, lastFineCell);
        }
        else
        {
            if (lowerIsFirst)
                coarseCell0.z = min(coarseCell0.z + 1, lastFineCell);
            else
                coarseCell1.z = min(coarseCell1.z + 1, lastFineCell);
        }

        // The coarse cell covers two smaller cells along the third axis (the
        // one that is neither the seam axis nor the axis along the edge).
        // Half 0 writes the near one, half 1 the far one.
        if (straddleHalf != 0u)
        {
            int straddleThirdAxis =
                3 -
                minimalNormalAxis -
                straddleAxis;

            if (straddleThirdAxis == 0)
            {
                coarseCell0.x = min(coarseCell0.x + 1, lastFineCell);
                coarseCell1.x = min(coarseCell1.x + 1, lastFineCell);
            }
            else if (straddleThirdAxis == 1)
            {
                coarseCell0.y = min(coarseCell0.y + 1, lastFineCell);
                coarseCell1.y = min(coarseCell1.y + 1, lastFineCell);
            }
            else
            {
                coarseCell0.z = min(coarseCell0.z + 1, lastFineCell);
                coarseCell1.z = min(coarseCell1.z + 1, lastFineCell);
            }
        }
    }

    if (coarseCell0.x < 0 ||
        coarseCell0.y < 0 ||
        coarseCell0.z < 0 ||
        coarseCell1.x < 0 ||
        coarseCell1.y < 0 ||
        coarseCell1.z < 0)
    {
        return 0u;
    }

    uint lastCell =
        (uint) CellCount - 1u;

    if ((uint) coarseCell0.x > lastCell ||
        (uint) coarseCell0.y > lastCell ||
        (uint) coarseCell0.z > lastCell ||
        (uint) coarseCell1.x > lastCell ||
        (uint) coarseCell1.y > lastCell ||
        (uint) coarseCell1.z > lastCell)
    {
        return 0u;
    }

    uint localFine0 =
        GetVertexIndex(
            fineCell0.x,
            fineCell0.y,
            fineCell0.z
        );

    uint localFine1 =
        GetVertexIndex(
            fineCell1.x,
            fineCell1.y,
            fineCell1.z
        );

    uint localCoarse0 =
        GetVertexIndex(
            coarseCell0.x,
            coarseCell0.y,
            coarseCell0.z
        );

    uint localCoarse1 =
        GetVertexIndex(
            coarseCell1.x,
            coarseCell1.y,
            coarseCell1.z
        );

    uint fineVertex0;
    uint fineVertex1;
    uint coarseVertex0;
    uint coarseVertex1;

    bool validFine0 =
        TryGetLeafVertex(
            fineLeafSlot,
            localFine0,
            fineVertex0
        );

    bool validFine1 =
        TryGetLeafVertex(
            fineLeafSlot,
            localFine1,
            fineVertex1
        );

    bool validCoarse0 =
        TryGetLeafVertex(
            coarseLeafSlot0,
            localCoarse0,
            coarseVertex0
        );

    bool validCoarse1 =
        TryGetLeafVertex(
            coarseLeafSlot1,
            localCoarse1,
            coarseVertex1
        );

    // A transition polygon needs all four dual vertices. Three cells close the
    // ring with a chord across the missing one, and a measured run showed that
    // this chord leaves more holes than it closes, so the ring is dropped.
    if (!validFine0 ||
        !validFine1 ||
        !validCoarse0 ||
        !validCoarse1)
    {
        uint traceValidBits =
            (validFine0 ? 1u : 0u) |
            (validFine1 ? 2u : 0u) |
            (validCoarse0 ? 4u : 0u) |
            (validCoarse1 ? 8u : 0u);
        return 0u;
    }

    // Unique vertex dedup (a,b,c,d) -> (u0..uN)
    uint unique0 = 0u;
    uint unique1 = 0u;
    uint unique2 = 0u;
    uint unique3 = 0u;
    uint uniqueCount = 0u;

    // v0 = coarse0, v1 = coarse1, v2 = fine1, v3 = fine0.
    // Keep the first occurrence of each vertex, in order.
    if (validCoarse0)
    {
        unique0 = coarseVertex0;
        uniqueCount = 1u;
    }

    if (validCoarse1 &&
        !(validCoarse0 && coarseVertex1 == coarseVertex0))
    {
        if (uniqueCount == 0u)
        {
            unique0 = coarseVertex1;
            uniqueCount = 1u;
        }
        else
        {
            unique1 = coarseVertex1;
            uniqueCount = 2u;
        }
    }

    bool fine1Duplicate =
        (validCoarse0 && fineVertex1 == coarseVertex0) ||
        (validCoarse1 && fineVertex1 == coarseVertex1);

    if (validFine1 &&
        !fine1Duplicate)
    {
        if (uniqueCount == 0u)
        {
            unique0 = fineVertex1;
            uniqueCount = 1u;
        }
        else if (uniqueCount == 1u)
        {
            unique1 = fineVertex1;
            uniqueCount = 2u;
        }
        else
        {
            unique2 = fineVertex1;
            uniqueCount = 3u;
        }
    }

    bool fine0Duplicate =
        (validCoarse0 && fineVertex0 == coarseVertex0) ||
        (validCoarse1 && fineVertex0 == coarseVertex1) ||
        (validFine1 && fineVertex0 == fineVertex1);

    if (validFine0 &&
        !fine0Duplicate)
    {
        if (uniqueCount == 0u)
        {
            unique0 = fineVertex0;
            uniqueCount = 1u;
        }
        else if (uniqueCount == 1u)
        {
            unique1 = fineVertex0;
            uniqueCount = 2u;
        }
        else if (uniqueCount == 2u)
        {
            unique2 = fineVertex0;
            uniqueCount = 3u;
        }
        else
        {
            unique3 = fineVertex0;
            uniqueCount = 4u;
        }
    }

    if (uniqueCount < 3u)
    {
        return 0u;
    }

    float3 poly0 =
        GetCellWorldPosition(
            coarseLeaf0,
            coarseCell0
        );

    float3 poly1 =
        GetCellWorldPosition(
            coarseLeaf1,
            coarseCell1
        );

    float3 poly2 =
        GetCellWorldPosition(
            fineLeaf,
            fineCell1
        );

    float3 poly3 =
        GetCellWorldPosition(
            fineLeaf,
            fineCell0
        );

    float3 expectedNormal =
        GetBoundaryExpectedNormal(
            p0,
            p1
        );

    bool reverseWinding =
        ShouldReverseBoundaryPolygonWinding(
            poly0,
            poly1,
            poly2,
            poly3,
            expectedNormal
        );

    if (uniqueCount == 3u)
    {
        if (reverseWinding)
        {
            outIndex0 = unique0;
            outIndex1 = unique2;
            outIndex2 = unique1;
        }
        else
        {
            outIndex0 = unique0;
            outIndex1 = unique1;
            outIndex2 = unique2;
        }

        return 3u;
    }

    if (uniqueCount == 4u)
    {
        if (reverseWinding)
        {
            uint tmp = unique1;
            unique1 = unique3;
            unique3 = tmp;
        }

        outIndex0 = unique0;
        outIndex1 = unique1;
        outIndex2 = unique2;
        outIndex3 = unique3;

        return 6u;
    }

    return 0u;
}


void BuildMinimalEdgeQuad(
    uint fineLeafSlot,
    VoxelActiveLeaf fineLeaf,
    uint coarseLeafSlot0,
    VoxelActiveLeaf coarseLeaf0,
    uint coarseLeafSlot1,
    VoxelActiveLeaf coarseLeaf1,
    uint face,
    uint orientation,
    uint edgeA,
    uint edgeB)
{
    // Half 0 and half 1 cover the two smaller cells on the far side of a
    // straddle seam. A normal transition edge writes only half 0.
    for (uint minimalHalf = 0u; minimalHalf < 2u; minimalHalf++)
    {
        uint i0;
        uint i1;
        uint i2;
        uint i3;

        uint targetSlot;

        uint indexCount =
            EvaluateMinimalBoundaryEdge(
                fineLeafSlot,
                fineLeaf,
                coarseLeafSlot0,
                coarseLeaf0,
                coarseLeafSlot1,
                coarseLeaf1,
                face,
                orientation,
                edgeA,
                edgeB,
                minimalHalf,
                targetSlot,
                i0,
                i1,
                i2,
                i3
            );

        if (indexCount == 0u)
            continue;

        uint localOffset;

        InterlockedAdd(
            ActiveLeafMeshIndexCounterBuffer[
                targetSlot
            ],
            indexCount,
            localOffset
        );

        VoxelLeafMeshInfo info =
            ActiveLeafMeshInfoReadBuffer[
                targetSlot
            ];

        if (info.indexCapacity < indexCount)
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_INDEX_WRITE
            );
            continue;
        }

        if (localOffset >
            info.indexCapacity - indexCount)
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_INDEX_WRITE
            );
            continue;
        }

        InterlockedAdd(
            MeshOverflowFlagsBuffer[0],
            1u << 16
        );

        uint baseIndex =
            info.indexBase +
            localOffset;

        InterlockedOr(
            MeshOverflowFlagsBuffer[0],
            MESH_DIAGNOSTIC_WRITE_MINIMAL
        );

        if (indexCount == 3u)
        {
            WriteOutwardTriangle(
                baseIndex,
                i0,
                i1,
                i2
            );
        }
        else
        {
            WriteOutwardTriangle(
                baseIndex,
                i0,
                i1,
                i2
            );

            WriteOutwardTriangle(
                baseIndex + 3u,
                i0,
                i2,
                i3
            );
        }
    }
}



void CSBuildLeafBoundaryFacesImpl(
    uint3 groupId : SV_GroupID,
    uint3 groupThreadId : SV_GroupThreadID)
{
    uint currentLeafSlot =
        GetLeafSlot(
            groupId
        );

    if (currentLeafSlot >=
        (uint) MaxActiveLeaves)
    {
        return;
    }

    VoxelLeafMeshInfo currentInfo =
        ActiveLeafMeshInfoReadBuffer[
            currentLeafSlot
        ];

    if (currentInfo.nodeIndex ==
        VOXEL_INVALID_NODE_INDEX)
    {
        return;
    }

    VoxelActiveLeaf currentLeaf =
        ActiveLeafReadBuffer[
            currentLeafSlot
        ];

    VoxelActiveLeafNeighborTopology topology =
        ActiveLeafNeighborTopologyReadBuffer[
            currentLeaf.nodeIndex
        ];

    uint resolutionU =
        (uint) CellCount;

    uint minorResolutionU =
        resolutionU > 0u
        ? resolutionU - 1u
        : 0u;

    uint edgeCount =
        resolutionU *
        minorResolutionU;

    uint orientationCount =
        edgeCount *
        2u;

    uint quadrantCount =
        orientationCount *
        4u;

    // Replaced by the canonical boundary edge pipeline.
    uint totalWork =
        0u;

    uint threadIndex =
        groupThreadId.x;

    for (uint linearIndex = threadIndex;
         linearIndex < totalWork;
         linearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint face;
        uint quadrant;
        uint orientation;
        uint edgeA;
        uint edgeB;

        DecodeBoundaryWorkIndex(
            linearIndex,
            face,
            quadrant,
            orientation,
            edgeA,
            edgeB
        );

        // Each face edge belongs to exactly one quadrant. Handle it only in
        // that quadrant, so it is stitched against the leaf that really sits
        // across it: a coarse face can cover only part of this face.
        float3 edgePoint0;
        float3 edgePoint1;

        GetBoundaryFaceEdgePoints(
            currentLeaf,
            face,
            orientation,
            edgeA,
            edgeB,
            edgePoint0,
            edgePoint1
        );

        float3 edgeCenter =
            (edgePoint0 + edgePoint1) * 0.5f;

        float3 leafCenter =
            GetLeafOrigin(currentLeaf) +
            GetLeafStep(currentLeaf) *
            ((float) CellCount * 0.5f);

        uint edgeTangentU =
            face < 2u ? 1u : 0u;

        uint edgeTangentV =
            face < 4u ? 2u : 1u;

        uint edgeQuadrant =
            (edgeCenter[edgeTangentU] > leafCenter[edgeTangentU]
                ? 1u
                : 0u) +
            (edgeCenter[edgeTangentV] > leafCenter[edgeTangentV]
                ? 2u
                : 0u);

        if (edgeQuadrant != quadrant)
        {
            continue;
        }

        // Each of the two cells of the edge resolves its own neighbour leaf:
        // on the centre line of a face the two cells sit in two quadrants and
        // can touch two different coarse leaves.
        uint cellNeighborSlot0;
        uint cellNeighborSlot1;

        if (!TryResolveBoundaryCellNeighborSlots(
            currentLeaf,
            topology,
            face,
            orientation,
            edgeA,
            edgeB,
            cellNeighborSlot0,
            cellNeighborSlot1))
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],                MESH_DIAGNOSTIC_BOUNDARY_NEIGHBOR_SLOT
            );            continue;
        }

        VoxelActiveLeaf neighborLeaf0 =
            ActiveLeafReadBuffer[
                cellNeighborSlot0
            ];

        VoxelActiveLeaf neighborLeaf1 =
            ActiveLeafReadBuffer[
                cellNeighborSlot1
            ];

        int lodDelta0 =
            (int) currentLeaf.lod -
            (int) neighborLeaf0.lod;

        int lodDelta1 =
                        (int) currentLeaf.lod -
            (int) neighborLeaf1.lod;

        bool fineBothCoarser =
            lodDelta0 <= -1 &&
            lodDelta1 <= -1;

        // Same-LOD face belongs to one neighbour leaf. Do not skip it, but
        // build it exactly once per edge through the same-LOD path.
        if (lodDelta0 == 0 &&
            lodDelta1 == 0)
        {
            BuildSameLodBoundaryEdge(
                currentLeafSlot,
                currentLeaf,
                cellNeighborSlot0,
                neighborLeaf0,
                face,
                orientation,
                edgeA,
                edgeB
            );

            continue;
        }

        // The leaf with the bigger cells must not write the normal 2:1 quads,
        // but it is the only one that reaches both neighbours when the seam
        // runs along the border of two finer leaves. Keep that one case.
        bool straddleSeam =
            cellNeighborSlot0 !=
            cellNeighborSlot1 &&
            lodDelta0 >= 1 &&
            lodDelta1 >= 1;

        if (!straddleSeam &&
            (lodDelta0 >= 1 ||
             lodDelta1 >= 1))
        {
            continue;
        }

        // Build a minimal transition quad whenever either cell looks at a
        // coarser neighbour. Mixed cases (one same-LOD neighbour, one coarser
        // neighbour, or two different coarser neighbours) are closed here
        // instead of being dropped to the intersection pass.
        if (straddleSeam ||
            fineBothCoarser ||
            lodDelta0 <= -1 ||
            lodDelta1 <= -1)
        {
            BuildMinimalEdgeQuad(
                currentLeafSlot,
                currentLeaf,
                cellNeighborSlot0,
                neighborLeaf0,
                cellNeighborSlot1,
                neighborLeaf1,
                face,
                orientation,
                edgeA,
                edgeB
            );
        }
    }

    // The same-LOD pass and the 2:1 transition pass already write every seam
    // ring. The corner pass would write the same ring a second time, and a
    // doubled ring is not watertight, so it stays off. Keep the loop for both
    // passes so Count and Build still agree exactly.
    // Corner seams are owned by the canonical boundary edge pipeline.
    uint intersectionWorkCount =
        0u;

    for (uint intersectionLinearIndex = threadIndex;
         intersectionLinearIndex < intersectionWorkCount;
         intersectionLinearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint intersectionFace;
        uint intersectionOrientation;
        uint intersectionEdgeA;
        uint intersectionEdgeB;

        DecodeBoundaryIntersectionWorkIndex(
            intersectionLinearIndex,
            resolutionU,
            intersectionFace,
            intersectionOrientation,
            intersectionEdgeA,
            intersectionEdgeB
        );

        BuildBoundaryIntersectionEdge(
            currentLeafSlot,
            currentLeaf,
            topology,
            intersectionFace,
            intersectionOrientation,
            intersectionEdgeA,
            intersectionEdgeB
        );
    }
}


#endif
