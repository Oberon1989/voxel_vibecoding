#ifndef VOXEL_DENSITY_MESH_INTERNAL_FACES_INCLUDED
#define VOXEL_DENSITY_MESH_INTERNAL_FACES_INCLUDED

#include "VoxelDensityTypes.hlsl"
#include "VoxelDensityMeshCommon.hlsl"
#include "VoxelDensityMeshBoundary.hlsl"


// Returns the number of distinct vertices (0..4).
uint CountBoundaryUniqueVertices(
    uint a,
    uint b,
    uint c,
    uint d,
    bool validA,
    bool validB,
    bool validC,
    bool validD)
{
    uint unique0 = 0u;
    uint unique1 = 0u;
    uint unique2 = 0u;
    uint unique3 = 0u;

    uint uniqueCount = 0u;

    if (validA)
    {
        unique0 = a;
        uniqueCount = 1u;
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
                unique0 = b;
                uniqueCount = 1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 = b;
                uniqueCount = 2u;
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
                unique0 = c;
                uniqueCount = 1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 = c;
                uniqueCount = 2u;
            }
            else if (uniqueCount == 2u)
            {
                unique2 = c;
                uniqueCount = 3u;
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
                unique0 = d;
                uniqueCount = 1u;
            }
            else if (uniqueCount == 1u)
            {
                unique1 = d;
                uniqueCount = 2u;
            }
            else if (uniqueCount == 2u)
            {
                unique2 = d;
                uniqueCount = 3u;
            }
            else if (uniqueCount == 3u)
            {
                unique3 = d;
                uniqueCount = 4u;
            }
        }
    }

    return uniqueCount;
}


// Returns the exact index count (0, 3 or 6) so the count pass and the build
// pass reserve the same number of slots.
uint BoundaryIndexCount(uint uniqueCount)
{
    if (uniqueCount >= 4u)
        return 6u;

    if (uniqueCount == 3u)
        return 3u;

    return 0u;
}


uint CanCountSameLodBoundaryEdge(
    uint leafSlot,
    VoxelActiveLeaf leaf,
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
        leaf,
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

    if (!IsFiniteFloat(da) ||
        !IsFiniteFloat(db))
    {
        return false;
    }

    if (!IsSignChange(da, db))
    {
        return false;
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

    // Must match the build pass: map the cells into the neighbour frame.
    neighbor0 =
        MapFineCellToCoarseCell(
            leaf,
            current0,
            neighborLeaf
        );

    neighbor1 =
        MapFineCellToCoarseCell(
            leaf,
            current1,
            neighborLeaf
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
            leafSlot,
            localCurrent0,
            currentVertex0
        );

    bool validCurrent1 =
        TryGetLeafVertex(
            leafSlot,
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
        return 0u;
    }

    // The build pass writes a quad or a triangle, so return the exact index
    // count. A fixed 6 would shift the leaf cursor and open holes.
    {
        uint traceUnique = CountBoundaryUniqueVertices(
            currentVertex0, currentVertex1, neighborVertex1, neighborVertex0,
            true, true, true, true);
    }

    return BoundaryIndexCount(
        CountBoundaryUniqueVertices(
            currentVertex0,
            currentVertex1,
            neighborVertex1,
            neighborVertex0,
            true,
            true,
            true,
            true
        )
    );
}


bool CanCountCoarseFineTransitionEdge(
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
        return false;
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

    if (!IsFiniteFloat(da) ||
        !IsFiniteFloat(db))
    {
        return false;
    }

    if (!IsSignChange(da, db))
    {
        return false;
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

    if (coarseCell0.x < 0 ||
        coarseCell0.y < 0 ||
        coarseCell0.z < 0 ||
        coarseCell1.x < 0 ||
        coarseCell1.y < 0 ||
        coarseCell1.z < 0)
    {
        return false;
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

    return BoundaryIndexCount(
        CountBoundaryUniqueVertices(
            coarseVertex0,
            coarseVertex1,
            fineVertex1,
            fineVertex0,
            validCoarse0,
            validCoarse1,
            validFine1,
            validFine0
        )
    );
}


uint CanCountBoundaryIntersection(
    uint leafSlot,
    VoxelActiveLeaf leaf,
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
        leaf,
        topology,
        face,
        orientation,
        edgeA,
        edgeB,
        faceNeighborSlot,
        secondNeighborSlot,
        diagonalSlot))
    {
        return false;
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
        leaf,
        faceNeighborLeaf,
        secondNeighborLeaf,
        diagonalLeaf))
    {
        return false;
    }

    float3 p0;
    float3 p1;

    GetBoundaryFaceEdgePoints(
        leaf,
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

    if (!IsFiniteFloat(da) ||
        !IsFiniteFloat(db))
    {
        return false;
    }

    if (!IsSignChange(da, db))
    {
        return false;
    }

    int3 currentCell =
        GetBoundaryIntersectionCurrentCell(
        face,
        orientation,
        edgeA,
        edgeB
    );

    // Must match the build pass: only the seam axis moves for the face
    // neighbour, both axes move for the second and diagonal cells.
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
        leaf,
        faceMapCell,
        faceNeighborLeaf
    );

    int3 secondNeighborCell = MapFineCellToCoarseCell(
        leaf,
        cornerMapCell,
        secondNeighborLeaf
    );

    int3 diagonalCell = MapFineCellToCoarseCell(
        leaf,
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
            leafSlot,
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

    // Must match the build pass: a partial polygon would bridge cells that do
    // not touch, so all four incident vertices must exist.
    if (!validCurrent ||
        !validFaceNeighbor ||
        !validSecondNeighbor ||
        !validDiagonal)
    {
        return 0u;
    }

    {
        uint traceUnique = CountBoundaryUniqueVertices(
            currentVertex, faceNeighborVertex, diagonalVertex, secondNeighborVertex,
            validCurrent, validFaceNeighbor, validDiagonal, true);
    }

    return BoundaryIndexCount(
        CountBoundaryUniqueVertices(
            currentVertex,
            faceNeighborVertex,
            diagonalVertex,
            secondNeighborVertex,
            validCurrent,
            validFaceNeighbor,
            validDiagonal,
            validSecondNeighbor
        )
    );
}


void CSCountLeafMeshIndicesImpl(
    uint3 groupId : SV_GroupID,
    uint3 groupThreadId : SV_GroupThreadID)
{
    uint leafSlot =
        GetLeafSlot(groupId);

    if (!IsActiveLeafSlot(leafSlot))
        return;

    int resolution =
        CellCount;

    if (resolution < 2)
        return;

    VoxelActiveLeaf leaf =
        ActiveLeafReadBuffer[
            leafSlot
        ];

    float leafStep =
        GetLeafStep(leaf);

    float3 leafOrigin =
        GetLeafOrigin(leaf);

    uint resolutionU =
        (uint) resolution;

    uint minorResolution =
        resolutionU - 1u;

    uint edgesPerAxis =
        resolutionU *
        minorResolution *
        minorResolution;

    uint totalEdges =
        edgesPerAxis *
        3u;

    uint localIndexCount =
        0u;

    uint threadIndex =
        groupThreadId.x;


    for (uint linearIndex = threadIndex;
         linearIndex < totalEdges;
         linearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint orientation =
            linearIndex /
            edgesPerAxis;

        uint edgeIndex =
            linearIndex -
            orientation *
            edgesPerAxis;

        int x;
        int y;
        int z;

        if (orientation == 0u)
        {
            uint xU =
                edgeIndex %
                resolutionU;

            uint yz =
                edgeIndex /
                resolutionU;

            uint yU =
                yz %
                minorResolution;

            uint zU =
                yz /
                minorResolution;

            x = (int) xU;
            y = (int) yU + 1;
            z = (int) zU + 1;
        }
        else if (orientation == 1u)
        {
            uint yU =
                edgeIndex %
                resolutionU;

            uint xz =
                edgeIndex /
                resolutionU;

            uint xOffset =
                xz %
                minorResolution;

            uint zU =
                xz /
                minorResolution;

            x = (int) xOffset + 1;
            y = (int) yU;
            z = (int) zU + 1;
        }
        else
        {
            uint zU =
                edgeIndex %
                resolutionU;

            uint xy =
                edgeIndex /
                resolutionU;

            uint xOffset =
                xy %
                minorResolution;

            uint yOffset =
                xy /
                minorResolution;

            x = (int) xOffset + 1;
            y = (int) yOffset + 1;
            z = (int) zU;
        }

        float3 sampleA =
            leafOrigin +
            float3(
                x,
                y,
                z
            ) *
            leafStep;

        float3 sampleB;

        if (orientation == 0u)
        {
            sampleB =
                sampleA +
                float3(
                    leafStep,
                    0.0f,
                    0.0f
                );
        }
        else if (orientation == 1u)
        {
            sampleB =
                sampleA +
                float3(
                    0.0f,
                    leafStep,
                    0.0f
                );
        }
        else
        {
            sampleB =
                sampleA +
                float3(
                    0.0f,
                    0.0f,
                    leafStep
                );
        }

        float da =
            SampleDensity(sampleA);

        float db =
            SampleDensity(sampleB);

        if (!IsFiniteFloat(da) ||
            !IsFiniteFloat(db))
        {
            continue;
        }

        if (IsSignChange(
            da,
            db))
        {
            localIndexCount += 6u;
        }
    }


    VoxelActiveLeafNeighborTopology topology =
        ActiveLeafNeighborTopologyReadBuffer[
            leaf.nodeIndex
        ];

    uint boundaryEdgeCount =
        resolutionU *
        minorResolution;

    uint boundaryOrientationCount =
        boundaryEdgeCount *
        2u;

    uint boundaryQuadrantCount =
        boundaryOrientationCount *
        4u;

    // The canonical boundary edge pipeline replaces the leaf-local seam
    // passes. This count loop stays disabled so Count and Build cannot
    // double count a seam polygon.
    uint boundaryWorkCount =
        0u;

    for (uint boundaryLinearIndex = threadIndex;
         boundaryLinearIndex < boundaryWorkCount;
         boundaryLinearIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        uint face;
        uint quadrant;
        uint orientation;
        uint edgeA;
        uint edgeB;

        DecodeBoundaryWorkIndex(
            boundaryLinearIndex,
            face,
            quadrant,
            orientation,
            edgeA,
            edgeB
        );

        // Must match the build pass: each face edge is handled only in the
        // quadrant that contains it.
        float3 edgePoint0;
        float3 edgePoint1;

        GetBoundaryFaceEdgePoints(
            leaf,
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
            GetLeafOrigin(leaf) +
            GetLeafStep(leaf) *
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

        // Must match the build pass: each of the two cells of the edge
        // resolves its own neighbour leaf.
        uint cellNeighborSlot0;
        uint cellNeighborSlot1;

        if (!TryResolveBoundaryCellNeighborSlots(
            leaf,
            topology,
            face,
            orientation,
            edgeA,
            edgeB,
            cellNeighborSlot0,
            cellNeighborSlot1))
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],                MESH_DIAGNOSTIC_COUNT_CELL_NEIGHBOR_MISSING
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
            (int) leaf.lod -
            (int) neighborLeaf0.lod;

        int lodDelta1 =
            (int) leaf.lod -
            (int) neighborLeaf1.lod;


        bool fineBothCoarser =
            lodDelta0 <= -1 &&
            lodDelta1 <= -1;

        // Same-LOD face belongs to one neighbour leaf. Do not skip it, but
        // build/count it exactly once per edge through the same-LOD path.
        if (lodDelta0 == 0 &&
            lodDelta1 == 0)
        {
            localIndexCount +=
                CanCountSameLodBoundaryEdge(
                    leafSlot,
                    leaf,
                    cellNeighborSlot0,
                    neighborLeaf0,
                    face,
                    orientation,
                    edgeA,
                    edgeB);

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

        // Count a minimal transition quad whenever either cell looks at a
        // coarser neighbour. Mixed cases (one same-LOD neighbour, one coarser
        // neighbour, or two different coarser neighbours) are closed here
        // instead of being dropped to the intersection pass.
        if (straddleSeam ||
            fineBothCoarser ||
            lodDelta0 <= -1 ||
            lodDelta1 <= -1)
        {
            uint ie0;
            uint ie1;
            uint ie2;
            uint ie3;

            // Must match the build pass: a straddle seam reserves one polygon
            // per half.
            for (uint minimalHalf = 0u; minimalHalf < 2u; minimalHalf++)
            {
                uint targetSlot;

                uint minimalCount =
                    EvaluateMinimalBoundaryEdge(
                        leafSlot,
                        leaf,
                        cellNeighborSlot0,
                        neighborLeaf0,
                        cellNeighborSlot1,
                        neighborLeaf1,
                        face,
                        orientation,
                        edgeA,
                        edgeB,
                        minimalHalf,
                        targetSlot,
                        ie0,
                        ie1,
                        ie2,
                        ie3
                    );

                if (minimalCount > 0u)
                {
                    InterlockedAdd(
                        ActiveLeafMeshIndexCounterBuffer[
                            targetSlot
                        ],
                        minimalCount
                    );
                }
            }

            continue;
        }
    }


    // Must match the build pass: the same-LOD and 2:1 transition passes write
    // every seam ring, so the corner pass writes nothing.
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

        localIndexCount +=
            CanCountBoundaryIntersection(
                leafSlot,
                leaf,
                topology,
                intersectionFace,
                intersectionOrientation,
                intersectionEdgeA,
                intersectionEdgeB
            );
    }


    if (localIndexCount > 0u)
    {
        InterlockedAdd(
            ActiveLeafMeshIndexCounterBuffer[
                leafSlot
            ],
            localIndexCount
        );
    }
}


void CSScanLeafMeshIndexOffsetsImpl(
    uint3 id : SV_DispatchThreadID)
{
    if (id.x != 0u)
        return;

    uint activeCount =
        ActiveLeafCountBuffer[0];

    uint safeActiveCount =
        min(
            activeCount,
            (uint) MaxActiveLeaves
        );

    uint arenaCursor =
        0u;

    uint arenaCapacity =
        (uint) MeshIndexArenaCapacity;

    for (uint leafSlot = 0u;
         leafSlot < safeActiveCount;
         ++leafSlot)
    {
        // Reserve extra index slots for LOD-transition (boundary) polygons,
        // which are appended after the primary mesh and were overflowing
        // the tightly-packed per-leaf capacity.
        uint requestedCapacity =
            ActiveLeafMeshIndexCounterBuffer[
                leafSlot
            ];

        VoxelLeafMeshInfo info =
            ActiveLeafMeshInfoBuffer[
                leafSlot
            ];

        info.indexBase =
            arenaCursor;

        info.indexCount =
            0u;

        uint available =
            0u;

        if (arenaCursor <
            arenaCapacity)
        {
            available =
                arenaCapacity -
                arenaCursor;
        }

        uint reservedCapacity =
            min(
                requestedCapacity,
                available
            );

        reservedCapacity =
            (reservedCapacity / 3u) *
            3u;

        info.indexCapacity =
            reservedCapacity;

        if (reservedCapacity <
            requestedCapacity)
        {
            InterlockedOr(
                MeshOverflowFlagsBuffer[0],
                MESH_OVERFLOW_INDEX_ARENA
            );
        }

        ActiveLeafMeshInfoBuffer[
            leafSlot
        ] =
            info;

        ActiveLeafMeshIndexCounterBuffer[
            leafSlot
        ] =
            0u;

        arenaCursor +=
            reservedCapacity;
    }

    IndexCountBuffer[0] =
        0u;
}


// One polygon gets one orientation for the whole quad. The expected outward
// direction comes from the density gradient along the primal edge, so
// neighbouring polygons agree on the shared edge instead of being flipped
// triangle by triangle.
void AddLeafQuad(
    uint leafSlot,
    uint a,
    uint b,
    uint c,
    uint d,
    float3 expected)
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

    uint baseIndex =
        info.indexBase +
        localIndexOffset;

    float3 p0 = VertexBuffer[a];
    float3 p1 = VertexBuffer[b];
    float3 p2 = VertexBuffer[c];
    float3 p3 = VertexBuffer[d];

    float3 ac1 = cross(p1 - p0, p2 - p0);
    float3 ac2 = cross(p2 - p0, p3 - p0);
    float3 bd1 = cross(p1 - p0, p3 - p0);
    float3 bd2 = cross(p2 - p1, p3 - p1);

    float acMin = min(length(ac1), length(ac2));
    float bdMin = min(length(bd1), length(bd2));

    // Prefer the diagonal that keeps both triangles on the same side of the
    // surface, then the one with more area in both triangles.
    bool acForward =
        dot(ac1, expected) > 0.0f && dot(ac2, expected) > 0.0f;
    bool bdForward =
        dot(bd1, expected) > 0.0f && dot(bd2, expected) > 0.0f;

    bool useAc = acForward != bdForward
        ? acForward
        : acMin >= bdMin;

    if (useAc)
    {
        if (dot(ac1 + ac2, expected) < 0.0f)
        {
            IndexBuffer[baseIndex + 0u] = a;
            IndexBuffer[baseIndex + 1u] = c;
            IndexBuffer[baseIndex + 2u] = b;
            IndexBuffer[baseIndex + 3u] = a;
            IndexBuffer[baseIndex + 4u] = d;
            IndexBuffer[baseIndex + 5u] = c;
        }
        else
        {
            IndexBuffer[baseIndex + 0u] = a;
            IndexBuffer[baseIndex + 1u] = b;
            IndexBuffer[baseIndex + 2u] = c;
            IndexBuffer[baseIndex + 3u] = a;
            IndexBuffer[baseIndex + 4u] = c;
            IndexBuffer[baseIndex + 5u] = d;
        }
    }
    else
    {
        if (dot(bd1 + bd2, expected) < 0.0f)
        {
            IndexBuffer[baseIndex + 0u] = a;
            IndexBuffer[baseIndex + 1u] = d;
            IndexBuffer[baseIndex + 2u] = b;
            IndexBuffer[baseIndex + 3u] = b;
            IndexBuffer[baseIndex + 4u] = d;
            IndexBuffer[baseIndex + 5u] = c;
        }
        else
        {
            IndexBuffer[baseIndex + 0u] = a;
            IndexBuffer[baseIndex + 1u] = b;
            IndexBuffer[baseIndex + 2u] = d;
            IndexBuffer[baseIndex + 3u] = b;
            IndexBuffer[baseIndex + 4u] = c;
            IndexBuffer[baseIndex + 5u] = d;
        }
    }
}


void BuildLeafAxisFacesImpl(
    uint3 groupId,
    uint3 groupThreadId,
    uint axis)
{
    uint leafSlot =
        GetLeafSlot(groupId);

    if (!IsActiveLeafSlot(leafSlot))
        return;

    VoxelActiveLeaf leaf =
        ActiveLeafReadBuffer[
            leafSlot
        ];

    int resolution =
        CellCount;

    if (resolution < 2)
        return;

    float leafStep =
        GetLeafStep(leaf);

    float3 leafOrigin =
        GetLeafOrigin(leaf);

    uint resolutionU =
        (uint) resolution;

    uint minorResolution =
        resolutionU - 1u;

    uint edgesPerAxis =
        resolutionU *
        minorResolution *
        minorResolution;

    uint threadIndex =
        groupThreadId.x;

    for (uint edgeIndex = threadIndex;
         edgeIndex < edgesPerAxis;
         edgeIndex += LEAF_MESH_THREADS_PER_LEAF)
    {
        int x;
        int y;
        int z;

        float3 sampleA;
        float3 sampleB;

        if (axis == 0u)
        {
            uint xU =
                edgeIndex %
                resolutionU;

            uint yz =
                edgeIndex /
                resolutionU;

            uint yU =
                yz %
                minorResolution;

            uint zU =
                yz /
                minorResolution;

            x = (int) xU;
            y = (int) yU + 1;
            z = (int) zU + 1;

            sampleA =
                leafOrigin +
                float3(
                    (float) x,
                    (float) y,
                    (float) z
                ) *
                leafStep;

            sampleB =
                sampleA +
                float3(
                    leafStep,
                    0.0f,
                    0.0f
                );
        }
        else if (axis == 1u)
        {
            uint yU =
                edgeIndex %
                resolutionU;

            uint xz =
                edgeIndex /
                resolutionU;

            uint xU =
                xz %
                minorResolution;

            uint zU =
                xz /
                minorResolution;

            x = (int) xU + 1;
            y = (int) yU;
            z = (int) zU + 1;

            sampleA =
                leafOrigin +
                float3(
                    (float) x,
                    (float) y,
                    (float) z
                ) *
                leafStep;

            sampleB =
                sampleA +
                float3(
                    0.0f,
                    leafStep,
                    0.0f
                );
        }
        else
        {
            uint zU =
                edgeIndex %
                resolutionU;

            uint xy =
                edgeIndex /
                resolutionU;

            uint xU =
                xy %
                minorResolution;

            uint yU =
                xy /
                minorResolution;

            x = (int) xU + 1;
            y = (int) yU + 1;
            z = (int) zU;

            sampleA =
                leafOrigin +
                float3(
                    (float) x,
                    (float) y,
                    (float) z
                ) *
                leafStep;

            sampleB =
                sampleA +
                float3(
                    0.0f,
                    0.0f,
                    leafStep
                );
        }

        float densityA =
            SampleDensity(sampleA);

        float densityB =
            SampleDensity(sampleB);

        if (!IsFiniteFloat(densityA) ||
            !IsFiniteFloat(densityB))
        {
            continue;
        }

        if (!IsSignChange(
            densityA,
            densityB))
        {
            continue;
        }

        int3 cellA;
        int3 cellB;
        int3 cellC;
        int3 cellD;

        if (axis == 0u)
        {
            cellA =
                int3(
                    x,
                    y - 1,
                    z - 1
                );

            cellB =
                int3(
                    x,
                    y,
                    z - 1
                );

            cellC =
                int3(
                    x,
                    y,
                    z
                );

            cellD =
                int3(
                    x,
                    y - 1,
                    z
                );
        }
        else if (axis == 1u)
        {
            cellA =
                int3(
                    x - 1,
                    y,
                    z - 1
                );

            cellB =
                int3(
                    x,
                    y,
                    z - 1
                );

            cellC =
                int3(
                    x,
                    y,
                    z
                );

            cellD =
                int3(
                    x - 1,
                    y,
                    z
                );
        }
        else
        {
            cellA =
                int3(
                    x - 1,
                    y - 1,
                    z
                );

            cellB =
                int3(
                    x,
                    y - 1,
                    z
                );

            cellC =
                int3(
                    x,
                    y,
                    z
                );

            cellD =
                int3(
                    x - 1,
                    y,
                    z
                );
        }

        int lastCell =
            resolution - 1;

        if (cellA.x < 0 ||
            cellA.y < 0 ||
            cellA.z < 0 ||
            cellB.x < 0 ||
            cellB.y < 0 ||
            cellB.z < 0 ||
            cellC.x < 0 ||
            cellC.y < 0 ||
            cellC.z < 0 ||
            cellD.x < 0 ||
            cellD.y < 0 ||
            cellD.z < 0)
        {
            continue;
        }

        if (cellA.x > lastCell ||
            cellA.y > lastCell ||
            cellA.z > lastCell ||
            cellB.x > lastCell ||
            cellB.y > lastCell ||
            cellB.z > lastCell ||
            cellC.x > lastCell ||
            cellC.y > lastCell ||
            cellC.z > lastCell ||
            cellD.x > lastCell ||
            cellD.y > lastCell ||
            cellD.z > lastCell)
        {
            continue;
        }

        uint localA =
            GetVertexIndex(
                cellA.x,
                cellA.y,
                cellA.z
            );

        uint localB =
            GetVertexIndex(
                cellB.x,
                cellB.y,
                cellB.z
            );

        uint localC =
            GetVertexIndex(
                cellC.x,
                cellC.y,
                cellC.z
            );

        uint localD =
            GetVertexIndex(
                cellD.x,
                cellD.y,
                cellD.z
            );

        uint globalA;
        uint globalB;
        uint globalC;
        uint globalD;

        bool validA =
            TryGetLeafVertex(
                leafSlot,
                localA,
                globalA
            );

        bool validB =
            TryGetLeafVertex(
                leafSlot,
                localB,
                globalB
            );

        bool validC =
            TryGetLeafVertex(
                leafSlot,
                localC,
                globalC
            );

        bool validD =
            TryGetLeafVertex(
                leafSlot,
                localD,
                globalD
            );

        if (!validA ||
            !validB ||
            !validC ||
            !validD)
        {
            continue;
        }

        AddLeafQuad(
            leafSlot,
            globalA,
            globalB,
            globalC,
            globalD,
            EstimateNormal((sampleA + sampleB) * 0.5f)
        );
    }
}


void CSBuildXFacesImpl(
    uint3 groupId,
    uint3 groupThreadId)
{
    BuildLeafAxisFacesImpl(
        groupId,
        groupThreadId,
        0u
    );
}


void CSBuildYFacesImpl(
    uint3 groupId,
    uint3 groupThreadId)
{
    BuildLeafAxisFacesImpl(
        groupId,
        groupThreadId,
        1u
    );
}


void CSBuildZFacesImpl(
    uint3 groupId,
    uint3 groupThreadId)
{
    BuildLeafAxisFacesImpl(
        groupId,
        groupThreadId,
        2u
    );
}

#endif
