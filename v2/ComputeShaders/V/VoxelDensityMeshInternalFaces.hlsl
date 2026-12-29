#ifndef VOXEL_DENSITY_MESH_INTERNAL_FACES_INCLUDED
#define VOXEL_DENSITY_MESH_INTERNAL_FACES_INCLUDED

#include "VoxelDensityTypes.hlsl"
#include "VoxelDensityMeshCommon.hlsl"
#include "VoxelDensityMeshBoundary.hlsl"


bool CountBoundaryUniqueVertices(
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
        }
    }

    return uniqueCount >= 3u;
}


bool CanCountSameLodBoundaryEdge(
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

    return
        validCurrent0 &&
        validCurrent1 &&
        validNeighbor0 &&
        validNeighbor1;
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

    return CountBoundaryUniqueVertices(
        coarseVertex0,
        coarseVertex1,
        fineVertex1,
        fineVertex0,
        validCoarse0,
        validCoarse1,
        validFine1,
        validFine0
    );
}


bool CanCountBoundaryIntersection(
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

    int3 faceNeighborCell = MapFineCellToCoarseCell(
        leaf,
        currentCell,
        faceNeighborLeaf
    );

    int3 secondNeighborCell = MapFineCellToCoarseCell(
        leaf,
        currentCell,
        secondNeighborLeaf
    );

    int3 diagonalCell = MapFineCellToCoarseCell(
        leaf,
        currentCell,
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

    return CountBoundaryUniqueVertices(
        currentVertex,
        faceNeighborVertex,
        diagonalVertex,
        secondNeighborVertex,
        validCurrent,
        validFaceNeighbor,
        validDiagonal,
        validSecondNeighbor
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

    uint boundaryWorkCount =
        boundaryQuadrantCount *
        6u;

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

        uint neighborNodeIndex =
            GetBoundaryNeighborNodeIndex(
                topology,
                face,
                quadrant
            );

        if (neighborNodeIndex ==
            VOXEL_INVALID_NODE_INDEX)
        {
            continue;
        }

        if (neighborNodeIndex >=
            (uint) MaxOctreeNodes)
        {
            continue;
        }

        if (IsDuplicateBoundaryNeighbor(
            topology,
            face,
            quadrant,
            neighborNodeIndex))
        {
            continue;
        }

        uint neighborLeafSlot;

        if (!TryResolveBoundaryNeighborSlot(
            neighborNodeIndex,
            neighborLeafSlot))
        {
            continue;
        }

        VoxelActiveLeaf neighborLeaf =
            ActiveLeafReadBuffer[
                neighborLeafSlot
            ];

        int lodDelta =
            (int) leaf.lod -
            (int) neighborLeaf.lod;


        if (lodDelta == 0)
        {
            if ((face & 1u) == 0u)
            {
                continue;
            }

            if (CanCountSameLodBoundaryEdge(
                leafSlot,
                leaf,
                neighborLeafSlot,
                neighborLeaf,
                face,
                orientation,
                edgeA,
                edgeB))
            {
                localIndexCount += 6u;
            }

            continue;
        }


        if (lodDelta == 1)
        {
            if (CanCountCoarseFineTransitionEdge(
                leafSlot,
                leaf,
                neighborLeafSlot,
                neighborLeaf,
                face,
                orientation,
                edgeA,
                edgeB))
            {
                localIndexCount += 6u;
            }

            continue;
        }
    }


    uint intersectionWorkCount =
        resolutionU *
        12u;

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

        if (CanCountBoundaryIntersection(
            leafSlot,
            leaf,
            topology,
            intersectionFace,
            intersectionOrientation,
            intersectionEdgeA,
            intersectionEdgeB))
        {
            localIndexCount += 6u;
        }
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
            (reservedCapacity / 6u) *
            6u;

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


void AddLeafQuad(
    uint leafSlot,
    uint a,
    uint b,
    uint c,
    uint d,
    float densityA,
    float densityB,
    bool positiveAxis)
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

    uint globalIndexBase =
        info.indexBase +
        localIndexOffset;

    bool densityAscending =
        densityA < densityB;

    if (positiveAxis)
    {
        if (densityAscending)
        {
            IndexBuffer[
                globalIndexBase + 0u
            ] = a;

            IndexBuffer[
                globalIndexBase + 1u
            ] = b;

            IndexBuffer[
                globalIndexBase + 2u
            ] = c;

            IndexBuffer[
                globalIndexBase + 3u
            ] = a;

            IndexBuffer[
                globalIndexBase + 4u
            ] = c;

            IndexBuffer[
                globalIndexBase + 5u
            ] = d;
        }
        else
        {
            IndexBuffer[
                globalIndexBase + 0u
            ] = a;

            IndexBuffer[
                globalIndexBase + 1u
            ] = d;

            IndexBuffer[
                globalIndexBase + 2u
            ] = c;

            IndexBuffer[
                globalIndexBase + 3u
            ] = a;

            IndexBuffer[
                globalIndexBase + 4u
            ] = c;

            IndexBuffer[
                globalIndexBase + 5u
            ] = b;
        }
    }
    else
    {
        if (densityAscending)
        {
            IndexBuffer[
                globalIndexBase + 0u
            ] = a;

            IndexBuffer[
                globalIndexBase + 1u
            ] = d;

            IndexBuffer[
                globalIndexBase + 2u
            ] = c;

            IndexBuffer[
                globalIndexBase + 3u
            ] = a;

            IndexBuffer[
                globalIndexBase + 4u
            ] = c;

            IndexBuffer[
                globalIndexBase + 5u
            ] = b;
        }
        else
        {
            IndexBuffer[
                globalIndexBase + 0u
            ] = a;

            IndexBuffer[
                globalIndexBase + 1u
            ] = b;

            IndexBuffer[
                globalIndexBase + 2u
            ] = c;

            IndexBuffer[
                globalIndexBase + 3u
            ] = a;

            IndexBuffer[
                globalIndexBase + 4u
            ] = c;

            IndexBuffer[
                globalIndexBase + 5u
            ] = d;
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
            densityA,
            densityB,
            axis != 1u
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
