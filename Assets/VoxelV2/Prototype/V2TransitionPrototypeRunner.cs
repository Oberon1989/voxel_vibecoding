#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using VoxelV2;

namespace VoxelV2.Prototype
{
    // Isolated GPU transition-topology prototype.
    //
    // This runner reads the production octree and QEF buffers through reflection
    // and through public diagnostic accessors. It never calls production
    // dispatches, never writes production buffers, and allocates only its own
    // prototype buffers.
    public static class V2TransitionPrototypeRunner
    {
        public const string ShaderPath =
            "Assets/VoxelV2/ComputeShaders/Prototype/VoxelTransitionPrototype.compute";

        public const int SeamCapacity = 262144;
        public const int PolygonCapacity = 262144;
        public const int EdgeCapacity = 262144;
        public const int IndexCapacity = 1 << 20;

        const int CellCount = 32;
        const float BaseLatticeSize = 0.5f;
        const uint MetaWords = 12u;
        const uint SeamBit = 0x80000000u;

        public sealed class Report
        {
            public string Label;

            public uint SeamCount;
            public uint SeamHashOverflow;
            public uint PolygonOverflow;
            public uint IndexOverflow;
            public uint TransitionEdgesFound;
            public uint TransitionEdgesEmitted;
            public uint Ring3Polygons;
            public uint Ring4Polygons;
            public uint SeamReferences;
            public uint CoarseFaceMissing;
            public uint KeyPackOverflow;
            public uint MissingProductionVertex;
            public uint FoldedQuads;
            public uint RepeatedCoarseCells;
            public uint UnsupportedRingCount;
            public uint InvalidRingCells;

            public uint EdgeRecords;
            public uint PolygonCount;
            public uint IndexCount;
            public uint TriangleCount;

            public uint DuplicateSeamKeys;
            public uint MissingRingEntries;
            public uint InvalidIndices;
            public uint DegenerateTriangles;
            public uint DuplicateTriangles;
            public uint SeamFaceErrors;

            public uint PrototypeSharedEdges;
            public uint PrototypeSharedOpposite;
            public uint PrototypeSharedSame;
            public uint PrototypeNonManifoldEdges;

            public uint PrototypeProductionSharedEdges;
            public uint PrototypeProductionOpposite;
            public uint PrototypeProductionSame;

            public uint FlippedTriangles;
            public uint TotalTriangles;

            public string FoldedExample;
            public string DegenerateExample;
            public readonly List<string> SameEdgeExamples = new List<string>();

            public int ActiveLeaves;
            public int ProductionVertices;
            public int ProductionTriangles;

            public readonly List<string> Examples = new List<string>();

            public bool HardFailure
            {
                get
                {
                    return SeamHashOverflow != 0 ||
                           PolygonOverflow != 0 ||
                           IndexOverflow != 0 ||
                           CoarseFaceMissing != 0 ||
                           KeyPackOverflow != 0 ||
                           MissingProductionVertex != 0 ||
                           UnsupportedRingCount != 0 ||
                           InvalidRingCells != 0 ||
                           DuplicateSeamKeys != 0 ||
                           MissingRingEntries != 0 ||
                           InvalidIndices != 0 ||
                           DegenerateTriangles != 0 ||
                           DuplicateTriangles != 0 ||
                           SeamFaceErrors != 0 ||
                           PrototypeSharedSame != 0 ||
                           PrototypeNonManifoldEdges != 0;
                }
            }

            public string ToLog()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"[V2TransitionProto] === {Label} ===");
                sb.AppendLine($"[V2TransitionProto] ActiveLeaves={ActiveLeaves} " +
                              $"ProductionVertices={ProductionVertices} " +
                              $"ProductionTriangles={ProductionTriangles}");
                sb.AppendLine($"[V2TransitionProto] Seams: allocated={SeamCount} " +
                              $"hashOverflow={SeamHashOverflow} " +
                              $"keyPackOverflow={KeyPackOverflow} " +
                              $"duplicateKeys={DuplicateSeamKeys} " +
                              $"seamFaceErrors={SeamFaceErrors} " +
                              $"seamRefsInPolygons={SeamReferences}");
                sb.AppendLine($"[V2TransitionProto] Edges: found={TransitionEdgesFound} " +
                              $"emitted={TransitionEdgesEmitted} " +
                              $"ring3={Ring3Polygons} ring4={Ring4Polygons} " +
                              $"unsupportedRing={UnsupportedRingCount} " +
                              $"invalidRingCells={InvalidRingCells} " +
                              $"repeatedCoarseCells={RepeatedCoarseCells}");
                sb.AppendLine($"[V2TransitionProto] Polygons: count={PolygonCount} " +
                              $"indices={IndexCount} triangles={TriangleCount} " +
                              $"polygonOverflow={PolygonOverflow} " +
                              $"indexOverflow={IndexOverflow} " +
                              $"coarseFaceMissing={CoarseFaceMissing} " +
                              $"missingProductionVertex={MissingProductionVertex} " +
                              $"foldedQuads={FoldedQuads}");
                sb.AppendLine($"[V2TransitionProto] Topology: " +
                              $"invalidIndices={InvalidIndices} " +
                              $"missingRingEntries={MissingRingEntries} " +
                              $"degenerate={DegenerateTriangles} " +
                              $"duplicateTris={DuplicateTriangles} " +
                              $"flipped={FlippedTriangles}/{TotalTriangles}");
                sb.AppendLine($"[V2TransitionProto] Shared edges: " +
                              $"proto-proto={PrototypeSharedEdges} " +
                              $"opposite={PrototypeSharedOpposite} " +
                              $"same={PrototypeSharedSame} " +
                              $"nonManifold={PrototypeNonManifoldEdges}");
                sb.AppendLine($"[V2TransitionProto] Production shared edges: " +
                              $"matched={PrototypeProductionSharedEdges} " +
                              $"opposite={PrototypeProductionOpposite} " +
                              $"same={PrototypeProductionSame}");
                sb.AppendLine($"[V2TransitionProto] HardFailure={HardFailure}");

                for (int i = 0; i < Examples.Count; i++)
                    sb.AppendLine($"[V2TransitionProto] Example[{i}] {Examples[i]}");

                if (!string.IsNullOrEmpty(FoldedExample))
                    sb.AppendLine($"[V2TransitionProto] FoldedCounterexample: {FoldedExample}");

                if (!string.IsNullOrEmpty(DegenerateExample))
                    sb.AppendLine($"[V2TransitionProto] DegenerateCounterexample: {DegenerateExample}");

                for (int i = 0; i < SameEdgeExamples.Count; i++)
                    sb.AppendLine($"[V2TransitionProto] SameDirectionExample[{i}]: {SameEdgeExamples[i]}");

                return sb.ToString();
            }
        }

        public static Report Run(VoxelGpuHierarchy hierarchy, string label)
        {
            if (hierarchy == null)
                throw new ArgumentNullException(nameof(hierarchy));

            ComputeShader shader =
                UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);

            if (shader == null)
                throw new InvalidOperationException("Prototype compute shader not found: " + ShaderPath);

            int resetKernel = shader.FindKernel("CSResetPrototype");
            int buildKernel = shader.FindKernel("CSBuildPrototypeTransitions");
            int polygonKernel = shader.FindKernel("CSBuildPrototypePolygons");

            if (resetKernel < 0 || buildKernel < 0 || polygonKernel < 0)
                throw new InvalidOperationException("Prototype compute shader failed to compile or is missing kernels.");

            GraphicsBuffer octreeNodeBuffer =
                GetPrivateField<GraphicsBuffer>(hierarchy, "octreeNodeBuffer");
            GraphicsBuffer vertexHashKeyBuffer =
                GetPrivateField<GraphicsBuffer>(hierarchy, "activeLeafMeshVertexHashKeyBuffer");
            GraphicsBuffer vertexHashValueBuffer =
                GetPrivateField<GraphicsBuffer>(hierarchy, "activeLeafMeshVertexHashValueBuffer");

            Vector3 planetCenter =
                GetPrivateField<Vector3>(hierarchy, "activePlanetCenter");
            float planetRadius =
                GetPrivateField<float>(hierarchy, "activePlanetRadius");
            int noiseSeed =
                GetPrivateField<int>(hierarchy, "activeNoiseSeed");
            float noiseFrequency =
                GetPrivateField<float>(hierarchy, "activeNoiseFrequency");
            float noiseHeight =
                GetPrivateField<float>(hierarchy, "activeNoiseHeight");
            int maxActiveLeaves =
                GetPrivateField<int>(hierarchy, "maxActiveLeaves");
            int maxOctreeNodes =
                GetPrivateField<int>(hierarchy, "maxOctreeNodes");
            int meshVertexHashCapacity =
                GetPrivateField<int>(hierarchy, "meshVertexHashCapacity");

            GraphicsBuffer densityEditBuffer =
                GetPrivateField<GraphicsBuffer>(hierarchy, "densityEditBuffer");
            int densityEditCount =
                GetPrivateField<int>(hierarchy, "densityEditCount");
            Vector3 densityEditBoundsMin =
                GetPrivateField<Vector3>(hierarchy, "densityEditBoundsMin");
            Vector3 densityEditBoundsMax =
                GetPrivateField<Vector3>(hierarchy, "densityEditBoundsMax");

            using var seamPositions = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                SeamCapacity,
                12
            );
            using var seamDebug = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                SeamCapacity * 9,
                16
            );
            using var seamKeys = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                SeamCapacity,
                4
            );
            using var indexBuffer = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                IndexCapacity,
                4
            );
            using var polygonMeta = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                PolygonCapacity * (int)MetaWords,
                4
            );
            using var polygonVertexData = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                PolygonCapacity * 4,
                16
            );
            using var edgeRecord = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                EdgeCapacity * 16,
                4
            );
            using var counters = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                24,
                4
            );

            BindKernel(
                shader, resetKernel, hierarchy, octreeNodeBuffer,
                vertexHashKeyBuffer, vertexHashValueBuffer,
                seamPositions, seamDebug, seamKeys,
                indexBuffer, polygonMeta, polygonVertexData, counters,
                edgeRecord,
                planetCenter, planetRadius, noiseSeed, noiseFrequency, noiseHeight,
                maxActiveLeaves, maxOctreeNodes, meshVertexHashCapacity,
                densityEditBuffer, densityEditCount,
                densityEditBoundsMin, densityEditBoundsMax
            );

            BindKernel(
                shader, buildKernel, hierarchy, octreeNodeBuffer,
                vertexHashKeyBuffer, vertexHashValueBuffer,
                seamPositions, seamDebug, seamKeys,
                indexBuffer, polygonMeta, polygonVertexData, counters,
                edgeRecord,
                planetCenter, planetRadius, noiseSeed, noiseFrequency, noiseHeight,
                maxActiveLeaves, maxOctreeNodes, meshVertexHashCapacity,
                densityEditBuffer, densityEditCount,
                densityEditBoundsMin, densityEditBoundsMax
            );

            BindKernel(
                shader, polygonKernel, hierarchy, octreeNodeBuffer,
                vertexHashKeyBuffer, vertexHashValueBuffer,
                seamPositions, seamDebug, seamKeys,
                indexBuffer, polygonMeta, polygonVertexData, counters,
                edgeRecord,
                planetCenter, planetRadius, noiseSeed, noiseFrequency, noiseHeight,
                maxActiveLeaves, maxOctreeNodes, meshVertexHashCapacity,
                densityEditBuffer, densityEditCount,
                densityEditBoundsMin, densityEditBoundsMax
            );

            int resetGroups = Mathf.Max(1, Mathf.CeilToInt(SeamCapacity / 128.0f));
            shader.Dispatch(resetKernel, resetGroups, 1, 1);

            int groupsX = Mathf.Min(maxActiveLeaves, 32768);
            int groupsY = Mathf.Max(1, Mathf.CeilToInt(maxActiveLeaves / 32768.0f));
            shader.Dispatch(buildKernel, groupsX, groupsY, 1);

            int polygonGroups = Mathf.Max(1, Mathf.CeilToInt(EdgeCapacity / 128.0f));
            shader.Dispatch(polygonKernel, polygonGroups, 1, 1);

            // Explicit test readback. Production code does not do this.
            uint[] counterData = new uint[24];
            counters.GetData(counterData);


            var report = new Report
            {
                Label = label,
                SeamCount = counterData[0],
                SeamHashOverflow = counterData[1],
                PolygonOverflow = counterData[2],
                IndexOverflow = counterData[3],
                TransitionEdgesFound = counterData[4],
                TransitionEdgesEmitted = counterData[5],
                Ring3Polygons = counterData[6],
                Ring4Polygons = counterData[7],
                SeamReferences = counterData[8],
                CoarseFaceMissing = counterData[9],
                KeyPackOverflow = counterData[10],
                MissingProductionVertex = counterData[11],
                FoldedQuads = counterData[12],
                RepeatedCoarseCells = counterData[13],
                UnsupportedRingCount = counterData[14],
                InvalidRingCells = counterData[15],
                PolygonCount = counterData[17],
                IndexCount = counterData[16],
                EdgeRecords = counterData[18]
            };

            uint activeLeafCount = ReadUInt(hierarchy.ActiveLeafCountBuffer);
            report.ActiveLeaves = (int)activeLeafCount;

            uint[] activeLeafWords = new uint[Mathf.Max(1, maxActiveLeaves) * 6];
            if (activeLeafCount > 0)
                hierarchy.ActiveLeafBuffer.GetData(activeLeafWords, 0, 0, (int)activeLeafCount * 6);

            uint[] seamKeyData = new uint[SeamCapacity];
            seamKeys.GetData(seamKeyData);

            Vector3[] seamPos = new Vector3[SeamCapacity];
            Vector3[] seamNrm = new Vector3[SeamCapacity];
            float[] seamDebugData = new float[SeamCapacity * 9 * 4];

            if (report.SeamCount > 0u)
            {
                float[] posData = new float[SeamCapacity * 3];
                seamPositions.GetData(posData);
                seamDebug.GetData(seamDebugData);

                for (int i = 0; i < SeamCapacity; i++)
                {
                    if (seamKeyData[i] == 0u)
                        continue;
                    seamPos[i] = new Vector3(posData[i * 3], posData[i * 3 + 1], posData[i * 3 + 2]);
                    int d = i * 36;
                    seamNrm[i] = new Vector3(seamDebugData[d], seamDebugData[d + 1], seamDebugData[d + 2]);
                }
            }

            ValidateSeamKeys(report, seamKeyData, seamPos, activeLeafWords, activeLeafCount, seamDebugData);

            int polygonCount = (int)Mathf.Min(report.PolygonCount, (uint)PolygonCapacity);
            int indexCount = (int)Mathf.Min(report.IndexCount, (uint)IndexCapacity);
            report.TriangleCount = (uint)(indexCount / 3);

            uint[] metaData = new uint[Mathf.Max(1, polygonCount) * (int)MetaWords];
            if (polygonCount > 0)
                polygonMeta.GetData(metaData, 0, 0, polygonCount * (int)MetaWords);

            float[] polygonVertexSamples = new float[Mathf.Max(1, polygonCount * 16)];
            if (polygonCount > 0)
                polygonVertexData.GetData(polygonVertexSamples, 0, 0, polygonCount * 16);

            int edgeRecordCount = (int)Mathf.Min(counterData[18], (uint)EdgeCapacity);
            uint[] edgeData = new uint[Mathf.Max(1, edgeRecordCount * 16)];
            if (edgeRecordCount > 0)
                edgeRecord.GetData(edgeData, 0, 0, edgeRecordCount * 16);

            uint[] protoIndices = new uint[Mathf.Max(1, indexCount)];
            if (indexCount > 0)
                indexBuffer.GetData(protoIndices, 0, 0, indexCount);

            uint[] prodIndexCountData = new uint[1];
            hierarchy.IndexCountBuffer.GetData(prodIndexCountData);
            int prodIndexCount = (int)prodIndexCountData[0];

            uint[] vertexCountData = new uint[1];
            hierarchy.VertexCountBuffer.GetData(vertexCountData);
            int prodVertexCount = (int)vertexCountData[0];

            report.ProductionVertices = prodVertexCount;
            report.ProductionTriangles = prodIndexCount / 3;

            float[] prodPositions = new float[Mathf.Max(1, prodVertexCount) * 3];
            float[] prodNormals = new float[Mathf.Max(1, prodVertexCount) * 3];

            if (prodVertexCount > 0)
            {
                hierarchy.VertexBuffer.GetData(prodPositions, 0, 0, prodVertexCount * 3);
                hierarchy.NormalBuffer.GetData(prodNormals, 0, 0, prodVertexCount * 3);
            }

            uint[] prodIndices = new uint[Mathf.Max(1, prodIndexCount)];
            if (prodIndexCount > 0)
                hierarchy.IndexBuffer.GetData(prodIndices, 0, 0, prodIndexCount);

            ValidateTopology(
                report,
                metaData,
                polygonCount,
                protoIndices,
                indexCount,
                seamKeyData,
                seamPos,
                seamNrm,
                seamDebugData,
                polygonVertexSamples,
                edgeData,
                edgeRecordCount,
                activeLeafWords,
                activeLeafCount,
                prodPositions,
                prodNormals,
                prodVertexCount,
                prodIndices,
                prodIndexCount
            );

            return report;
        }

        static void BindKernel(
            ComputeShader shader,
            int kernel,
            VoxelGpuHierarchy hierarchy,
            GraphicsBuffer octreeNodeBuffer,
            GraphicsBuffer vertexHashKeyBuffer,
            GraphicsBuffer vertexHashValueBuffer,
            GraphicsBuffer seamPositions,
            GraphicsBuffer seamDebug,
            GraphicsBuffer seamKeys,
            GraphicsBuffer indexBuffer,
            GraphicsBuffer polygonMeta,
            GraphicsBuffer polygonVertexData,
            GraphicsBuffer counters,
            GraphicsBuffer edgeRecord,
            Vector3 planetCenter,
            float planetRadius,
            int noiseSeed,
            float noiseFrequency,
            float noiseHeight,
            int maxActiveLeaves,
            int maxOctreeNodes,
            int meshVertexHashCapacity,
            GraphicsBuffer densityEditBuffer,
            int densityEditCount,
            Vector3 densityEditBoundsMin,
            Vector3 densityEditBoundsMax)
        {
            shader.SetBuffer(kernel, "PrototypeSeamPositions", seamPositions);
            shader.SetBuffer(kernel, "PrototypeSeamDebug", seamDebug);
            shader.SetBuffer(kernel, "PrototypeSeamKeys", seamKeys);
            shader.SetBuffer(kernel, "PrototypeIndexBuffer", indexBuffer);
            shader.SetBuffer(kernel, "PrototypePolygonMeta", polygonMeta);
            shader.SetBuffer(kernel, "PrototypePolygonVertexData", polygonVertexData);
            shader.SetBuffer(kernel, "PrototypeCounters", counters);
            shader.SetBuffer(kernel, "PrototypeEdgeRecord", edgeRecord);

            shader.SetBuffer(kernel, "OctreeNodeReadBuffer", octreeNodeBuffer);
            shader.SetBuffer(kernel, "ActiveLeafReadBuffer", hierarchy.ActiveLeafBuffer);
            shader.SetBuffer(kernel, "ActiveLeafCountReadBuffer", hierarchy.ActiveLeafCountBuffer);
            shader.SetBuffer(kernel, "ActiveLeafMeshSlotReadBuffer", hierarchy.ActiveLeafMeshSlotBuffer);
            shader.SetBuffer(kernel, "ActiveLeafMeshInfoReadBuffer", hierarchy.ActiveLeafMeshInfoBuffer);
            shader.SetBuffer(kernel, "ProtoVertexRead", hierarchy.VertexBuffer);
            shader.SetBuffer(kernel, "ProtoVertexHashKeyRead", vertexHashKeyBuffer);
            shader.SetBuffer(kernel, "ProtoVertexHashValueRead", vertexHashValueBuffer);

            shader.SetInt("PrototypeSeamCapacity", SeamCapacity);
            shader.SetInt("PrototypePolygonCapacity", PolygonCapacity);
            shader.SetInt("PrototypeIndexCapacity", IndexCapacity);
            shader.SetInt("PrototypeEdgeCapacity", EdgeCapacity);

            shader.SetInt("MaxActiveLeaves", maxActiveLeaves);
            shader.SetInt("MaxOctreeNodes", maxOctreeNodes);
            shader.SetInt("MeshVertexHashCapacity", meshVertexHashCapacity);
            shader.SetInt("CellCount", CellCount);
            shader.SetFloat("Step", BaseLatticeSize);
            shader.SetVector("PlanetCenter", planetCenter);
            shader.SetFloat("PlanetRadius", planetRadius);
            shader.SetInt("NoiseSeed", noiseSeed);
            shader.SetFloat("NoiseFrequency", noiseFrequency);
            shader.SetFloat("NoiseHeight", noiseHeight);

            if (densityEditBuffer != null)
                shader.SetBuffer(kernel, "DensityEditBuffer", densityEditBuffer);

            shader.SetInt("DensityEditCount", densityEditCount);
            shader.SetVector("DensityEditBoundsMin", densityEditBoundsMin);
            shader.SetVector("DensityEditBoundsMax", densityEditBoundsMax);
        }

        static void ValidateSeamKeys(
            Report report,
            uint[] seamKeyData,
            Vector3[] seamPos,
            uint[] activeLeafWords,
            uint activeLeafCount,
            float[] seamDebugData)
        {
            var seen = new HashSet<uint>();
            int cellCount = CellCount;
            float baseSize = BaseLatticeSize;

            for (int slot = 0; slot < SeamCapacity; slot++)
            {
                uint key = seamKeyData[slot];
                if (key == 0u)
                    continue;

                if (!seen.Add(key))
                    report.DuplicateSeamKeys++;

                uint packed = key - 1u;
                uint fineLeafSlot = packed & 0x1FFFu;
                uint faceAxis = (packed >> 13) & 3u;
                uint faceSide = (packed >> 15) & 1u;
                uint localU = (packed >> 16) & 0x3Fu;
                uint localV = (packed >> 22) & 0x3Fu;

                if (fineLeafSlot >= activeLeafCount ||
                    faceAxis >= 3u || faceSide >= 2u ||
                    localU >= 64u || localV >= 64u)
                {
                    report.SeamFaceErrors++;
                    continue;
                }

                int debugBase = slot * 36 + 32;
                uint leafSlot = (uint)seamDebugData[debugBase];
                uint cellIndex = (uint)seamDebugData[debugBase + 1];
                uint face = (uint)seamDebugData[debugBase + 2];

                if (leafSlot >= activeLeafCount || face >= 6u)
                {
                    report.SeamFaceErrors++;
                    continue;
                }

                int leafBase = (int)leafSlot * 6;
                int lod = (int)activeLeafWords[leafBase + 1];
                int ox = (int)activeLeafWords[leafBase + 2];
                int oy = (int)activeLeafWords[leafBase + 3];
                int oz = (int)activeLeafWords[leafBase + 4];

                float step = baseSize * Mathf.Pow(2.0f, lod);
                int cx = (int)(cellIndex % (uint)cellCount);
                int cy = (int)((cellIndex / (uint)cellCount) % (uint)cellCount);
                int cz = (int)(cellIndex / (uint)(cellCount * cellCount));

                Vector3 cellMin = new Vector3(
                    ox * baseSize + cx * step,
                    oy * baseSize + cy * step,
                    oz * baseSize + cz * step);
                Vector3 cellMax = cellMin + new Vector3(step, step, step);

                Vector3 p = seamPos[slot];
                int axis = (int)(face >> 1);
                int side = (int)(face & 1u);
                float plane = side == 0 ? cellMin[axis] : cellMax[axis];
                float tolerance = Mathf.Max(1e-4f, step * 1e-4f);

                if (Mathf.Abs(p[axis] - plane) > tolerance)
                {
                    report.SeamFaceErrors++;
                    continue;
                }

                for (int a = 0; a < 3; a++)
                {
                    if (p[a] < cellMin[a] - tolerance || p[a] > cellMax[a] + tolerance)
                    {
                        report.SeamFaceErrors++;
                        break;
                    }
                }
            }
        }

        static void ValidateTopology(
            Report report,
            uint[] metaData,
            int polygonCount,
            uint[] protoIndices,
            int indexCount,
            uint[] seamKeyData,
            Vector3[] seamPos,
            Vector3[] seamNrm,
            float[] seamDebugData,
            float[] polygonVertexSamples,
            uint[] edgeData,
            int edgeRecordCount,
            uint[] activeLeafWords,
            uint activeLeafCount,
            float[] prodPositions,
            float[] prodNormals,
            int prodVertexCount,
            uint[] prodIndices,
            int prodIndexCount)
        {
            var protoEdgeMap = new Dictionary<ulong, List<ulong>>();
            var protoProductionOnlyEdges = new HashSet<ulong>();
            var triangleSet = new HashSet<(uint, uint, uint)>();
            int triangleCount = indexCount / 3;
            int[] trianglePolygon = new int[Mathf.Max(1, triangleCount)];

            for (int i = 0; i < triangleCount; i++)
                trianglePolygon[i] = -1;

            for (int p = 0; p < polygonCount; p++)
            {
                int b = p * (int)MetaWords;
                uint offset = metaData[b + 1];
                uint count = metaData[b + 2];

                for (uint k = 0u; k < count / 3u; k++)
                {
                    int t = (int)(offset / 3u + k);
                    if (t >= 0 && t < triangleCount)
                        trianglePolygon[t] = p;
                }
            }

            // Validate polygon metadata and index validity.
            for (int p = 0; p < polygonCount; p++)
            {
                int b = p * (int)MetaWords;
                uint indexOffset = metaData[b + 1];
                uint polygonIndexCount = metaData[b + 2];
                uint distinctCount = (metaData[b + 6] >> 2) & 15u;
                uint seamCount = (metaData[b + 6] >> 6) & 15u;
                uint flags = metaData[b + 7];

                if (distinctCount < 3u || distinctCount > 4u ||
                    polygonIndexCount != (distinctCount == 3u ? 3u : 6u) ||
                    indexOffset + polygonIndexCount > (uint)indexCount)
                {
                    report.MissingRingEntries++;
                    continue;
                }

                uint actualSeams = 0u;
                uint[] seamSlots = new uint[6];

                for (uint k = 0u; k < polygonIndexCount; k++)
                {
                    uint idx = protoIndices[indexOffset + k];
                    if ((idx & SeamBit) != 0u)
                    {
                        uint slot = idx & 0x7FFFFFFFu;
                        if (slot >= (uint)SeamCapacity || seamKeyData[slot] == 0u)
                            report.InvalidIndices++;

                        bool seenSeam = false;
                        for (uint s = 0u; s < actualSeams; s++)
                        {
                            if (seamSlots[s] == slot)
                            {
                                seenSeam = true;
                                break;
                            }
                        }

                        if (!seenSeam)
                            seamSlots[actualSeams++] = slot;
                    }
                    else if (idx >= (uint)prodVertexCount)
                    {
                        report.InvalidIndices++;
                    }
                }

                if (actualSeams != seamCount)
                    report.MissingRingEntries++;

                if ((flags & 1u) != 0u)
                    report.MissingRingEntries++;

                for (int c = 0; c < 4; c++)
                {
                    if (c < distinctCount)
                    {
                        uint cellIndex = metaData[b + 8 + c];
                        if (cellIndex >= (uint)(CellCount * CellCount * CellCount))
                            report.MissingRingEntries++;
                    }
                }
            }

            // Triangle checks and edge maps.
            for (int t = 0; t < triangleCount; t++)
            {
                uint a = protoIndices[t * 3];
                uint b = protoIndices[t * 3 + 1];
                uint c = protoIndices[t * 3 + 2];

                if (!ValidProtoIndex(a, seamKeyData, prodVertexCount) ||
                    !ValidProtoIndex(b, seamKeyData, prodVertexCount) ||
                    !ValidProtoIndex(c, seamKeyData, prodVertexCount))
                {
                    report.InvalidIndices++;
                    continue;
                }

                Vector3 pa = ProtoPosition(a, seamPos, prodPositions);
                Vector3 pb = ProtoPosition(b, seamPos, prodPositions);
                Vector3 pc = ProtoPosition(c, seamPos, prodPositions);

                Vector3 cross = Vector3.Cross(pb - pa, pc - pa);
                if (cross.sqrMagnitude <= 1e-16f)
                {
                    report.DegenerateTriangles++;

                    if (string.IsNullOrEmpty(report.DegenerateExample))
                    {
                        var sb = new StringBuilder();
                        sb.Append($"triangle={t} indices=[{a},{b},{c}] " +
                                  $"p0={pa} p1={pb} p2={pc}");
                        AppendSeamDebug(sb, "a", a, seamKeyData, seamPos, seamDebugData);
                        AppendSeamDebug(sb, "b", b, seamKeyData, seamPos, seamDebugData);
                        AppendSeamDebug(sb, "c", c, seamKeyData, seamPos, seamDebugData);
                        report.DegenerateExample = sb.ToString();
                    }
                }

                Vector3 na = ProtoNormal(a, seamNrm, prodNormals);
                Vector3 nb = ProtoNormal(b, seamNrm, prodNormals);
                Vector3 nc = ProtoNormal(c, seamNrm, prodNormals);
                Vector3 avgNormal = (na + nb + nc).normalized;

                if (avgNormal.sqrMagnitude > 0.0f && Vector3.Dot(cross.normalized, avgNormal) < 0.0f)
                    report.FlippedTriangles++;

                report.TotalTriangles++;

                uint ta = a, tb = b, tc = c;
                Sort3(ref ta, ref tb, ref tc);
                if (!triangleSet.Add((ta, tb, tc)))
                    report.DuplicateTriangles++;

                AddProtoEdge(protoEdgeMap, protoProductionOnlyEdges, a, b);
                AddProtoEdge(protoEdgeMap, protoProductionOnlyEdges, b, c);
                AddProtoEdge(protoEdgeMap, protoProductionOnlyEdges, c, a);
            }

            // Prototype-to-prototype shared edges.
            foreach (var kv in protoEdgeMap)
            {
                var list = kv.Value;
                if (list.Count < 2)
                    continue;

                report.PrototypeSharedEdges++;

                if (list.Count > 2)
                    report.PrototypeNonManifoldEdges++;

                ulong d0 = list[0];
                bool allOpposite = true;
                for (int i = 1; i < list.Count; i++)
                {
                    ulong d1 = list[i];
                    bool opposite =
                        (d0 & 0xFFFFFFFFUL) == (d1 >> 32) &&
                        (d0 >> 32) == (d1 & 0xFFFFFFFFUL);
                    if (!opposite)
                        allOpposite = false;
                }

                if (allOpposite)
                {
                    report.PrototypeSharedOpposite++;
                }
                else
                {
                    report.PrototypeSharedSame++;

                    if (report.SameEdgeExamples.Count < 4)
                    {
                        var sb = new StringBuilder();
                        sb.Append($"edge=0x{kv.Key:X16} dirs=[{string.Join(",", list)}]");
                        int found = 0;

                        for (int t = 0; t < triangleCount && found < 2; t++)
                        {
                            uint a = protoIndices[t * 3];
                            uint b = protoIndices[t * 3 + 1];
                            uint c = protoIndices[t * 3 + 2];

                            if (EdgeKey(a, b) != kv.Key &&
                                EdgeKey(b, c) != kv.Key &&
                                EdgeKey(c, a) != kv.Key)
                                continue;

                            int poly = trianglePolygon[t];
                            sb.Append($" tri={t} poly={poly}");

                            if (poly >= 0)
                            {
                                int pb = poly * (int)MetaWords;
                                sb.Append($" owner={metaData[pb]} edge=({(int)metaData[pb + 3]},{metaData[pb + 4]},{metaData[pb + 5]}) " +
                                          $"axis={metaData[pb + 6] & 3u} stride={metaData[pb + 6] >> 10} " +
                                          $"cells=[{metaData[pb + 8]},{metaData[pb + 9]},{metaData[pb + 10]},{metaData[pb + 11]}]");
                            }

                            found++;
                        }

                        report.SameEdgeExamples.Add(sb.ToString());
                    }
                }
            }

            // Production edge direction for the subset of prototype edges that
            // contain only production vertex indices.
            var prodEdgeDirections = new Dictionary<ulong, List<ulong>>();

            for (int t = 0; t < prodIndexCount / 3; t++)
            {
                uint a = prodIndices[t * 3];
                uint b = prodIndices[t * 3 + 1];
                uint c = prodIndices[t * 3 + 2];

                AddProductionEdgeIfRelevant(prodEdgeDirections, protoProductionOnlyEdges, a, b);
                AddProductionEdgeIfRelevant(prodEdgeDirections, protoProductionOnlyEdges, b, c);
                AddProductionEdgeIfRelevant(prodEdgeDirections, protoProductionOnlyEdges, c, a);
            }

            foreach (var kv in protoEdgeMap)
            {
                if (!protoProductionOnlyEdges.Contains(kv.Key))
                    continue;

                if (!prodEdgeDirections.TryGetValue(kv.Key, out var prodList))
                    continue;

                report.PrototypeProductionSharedEdges++;

                ulong protoDir = kv.Value[0];
                bool allOpposite = true;

                for (int i = 0; i < prodList.Count; i++)
                {
                    ulong prodDir = prodList[i];
                    bool opposite =
                        (protoDir & 0xFFFFFFFFUL) == (prodDir >> 32) &&
                        (protoDir >> 32) == (prodDir & 0xFFFFFFFFUL);
                    if (!opposite)
                        allOpposite = false;
                }

                if (allOpposite)
                    report.PrototypeProductionOpposite++;
                else
                    report.PrototypeProductionSame++;
            }

            // Representative examples.
            int shown = 0;
            for (int p = 0; p < polygonCount && shown < 6; p++)
            {
                int b = p * (int)MetaWords;
                uint indexOffset = metaData[b + 1];
                uint polygonIndexCount = metaData[b + 2];
                uint distinctCount = (metaData[b + 6] >> 2) & 15u;
                uint seamCount = (metaData[b + 6] >> 6) & 15u;
                uint stride = metaData[b + 6] >> 10;
                uint flags = metaData[b + 7];

                if (seamCount == 0u || polygonIndexCount > 6u)
                    continue;

                var sb = new StringBuilder();
                sb.Append($"leaf={metaData[b]} edge=({(int)metaData[b + 3]},{metaData[b + 4]},{metaData[b + 5]}) ");
                sb.Append($"axis={metaData[b + 6] & 3u} stride={stride} ");
                sb.Append($"distinct={distinctCount} seams={seamCount} flags=0x{flags:X} ");
                sb.Append("ringCells=[");
                for (int k = 0; k < distinctCount; k++)
                {
                    if (k > 0) sb.Append(',');
                    sb.Append(metaData[b + 8 + k]);
                }
                sb.Append("] indices=[");
                for (uint k = 0u; k < polygonIndexCount; k++)
                {
                    if (k > 0u) sb.Append(',');
                    uint idx = protoIndices[indexOffset + k];
                    if ((idx & SeamBit) != 0u)
                    {
                        uint slot = idx & 0x7FFFFFFFu;
                        uint key = seamKeyData[slot] - 1u;
                        sb.Append($"S{slot}(L{key & 0x1FFFu},C{(key >> 13) & 0x7FFFu},F{(key >> 28) & 7u})");
                    }
                    else
                    {
                        sb.Append($"V{idx}");
                    }
                }
                sb.Append("]");

                report.Examples.Add(sb.ToString());
                shown++;
            }

            for (int p = 0; p < polygonCount; p++)
            {
                int b = p * (int)MetaWords;
                uint flags = metaData[b + 7];

                if ((flags & 0x40u) == 0u)
                    continue;

                uint indexOffset = metaData[b + 1];
                uint polygonIndexCount = metaData[b + 2];
                uint distinctCount = (metaData[b + 6] >> 2) & 15u;
                uint seamCount = (metaData[b + 6] >> 6) & 15u;
                uint stride = metaData[b + 6] >> 10;

                var sb = new StringBuilder();
                sb.Append($"leaf={metaData[b]} edge=({(int)metaData[b + 3]},{metaData[b + 4]},{metaData[b + 5]}) ");
                sb.Append($"axis={metaData[b + 6] & 3u} stride={stride} distinct={distinctCount} seams={seamCount} ");
                sb.Append("ringCells=[");
                for (int k = 0; k < distinctCount; k++)
                {
                    if (k > 0) sb.Append(',');
                    sb.Append(metaData[b + 8 + k]);
                }
                sb.Append("] indices=[");
                for (uint k = 0u; k < polygonIndexCount; k++)
                {
                    if (k > 0u) sb.Append(',');
                    uint idx = protoIndices[indexOffset + k];
                    if ((idx & SeamBit) != 0u)
                    {
                        uint slot = idx & 0x7FFFFFFFu;
                        uint key = seamKeyData[slot] - 1u;
                        sb.Append($"S{slot}(L{key & 0x1FFFu},C{(key >> 13) & 0x7FFFu},F{(key >> 28) & 7u})");
                    }
                    else
                    {
                        sb.Append($"V{idx}");
                    }
                }
                sb.Append("]");

                int owner = (int)metaData[b];
                int startX = (int)metaData[b + 3];
                int startY = (int)metaData[b + 4];
                int startZ = (int)metaData[b + 5];
                int foldAxis = (int)(metaData[b + 6] & 3u);
                int foldStride = (int)stride;

                int recordIndex = -1;
                for (int r = 0; r < edgeRecordCount; r++)
                {
                    int rb = r * 16;
                    if ((int)edgeData[rb + 0] == owner &&
                        (int)edgeData[rb + 1] == startX &&
                        (int)edgeData[rb + 2] == startY &&
                        (int)edgeData[rb + 3] == startZ &&
                        (int)(edgeData[rb + 4] & 3u) == foldAxis &&
                        (int)edgeData[rb + 5] == foldStride)
                    {
                        recordIndex = r;
                        break;
                    }
                }

                sb.Append(" cells=[");
                if (recordIndex >= 0)
                {
                    int rb = recordIndex * 16;
                    for (int k = 0; k < distinctCount; k++)
                    {
                        if (k > 0) sb.Append(',');
                        uint packedCell = edgeData[rb + 8 + k];
                        uint slot = packedCell & 0xFFFFu;
                        uint cellIndex = packedCell >> 16;
                        int cx = (int)(cellIndex % (uint)CellCount);
                        int cy = (int)((cellIndex / (uint)CellCount) % (uint)CellCount);
                        int cz = (int)(cellIndex / (uint)(CellCount * CellCount));
                        int lod = slot < activeLeafCount
                            ? (int)activeLeafWords[(int)slot * 6 + 1]
                            : -1;
                        sb.Append($"L{slot}/C{cellIndex}/cell({cx},{cy},{cz})/lod={lod}");
                    }
                }
                sb.Append("]");

                sb.Append(" ringPositions=[");
                var seenVerts = new HashSet<uint>();
                bool firstVert = true;
                for (uint k = 0u; k < polygonIndexCount; k++)
                {
                    uint idx = protoIndices[indexOffset + k];
                    if (!seenVerts.Add(idx))
                        continue;
                    if (!firstVert) sb.Append(',');
                    firstVert = false;
                    Vector3 vp = ProtoPosition(idx, seamPos, prodPositions);
                    string prefix = (idx & SeamBit) != 0u ? "S" : "V";
                    sb.Append($"{prefix}{idx & 0x7FFFFFFFu}={vp}");
                }
                sb.Append("]");

                sb.Append(" vertexSamples=[");
                for (int k = 0; k < 4; k++)
                {
                    if (k > 0) sb.Append(',');
                    int f = p * 16 + k * 4;
                    sb.Append($"d{k}={polygonVertexSamples[f]} " +
                              $"g{k}=({polygonVertexSamples[f + 1]},{polygonVertexSamples[f + 2]},{polygonVertexSamples[f + 3]})");
                }
                sb.Append("]");

                report.FoldedExample = sb.ToString();
                break;
            }
        }

        static bool ValidProtoIndex(uint idx, uint[] seamKeyData, int prodVertexCount)
        {
            if ((idx & SeamBit) != 0u)
            {
                uint slot = idx & 0x7FFFFFFFu;
                return slot < (uint)SeamCapacity && seamKeyData[slot] != 0u;
            }
            return idx < (uint)prodVertexCount;
        }

        static Vector3 ProtoPosition(uint idx, Vector3[] seamPos, float[] prodPositions)
        {
            if ((idx & SeamBit) != 0u)
                return seamPos[idx & 0x7FFFFFFFu];

            int i = (int)idx * 3;
            return new Vector3(prodPositions[i], prodPositions[i + 1], prodPositions[i + 2]);
        }

        static void AppendSeamDebug(
            StringBuilder sb,
            string tag,
            uint idx,
            uint[] seamKeyData,
            Vector3[] seamPos,
            float[] seamDebugData)
        {
            if ((idx & SeamBit) == 0u)
                return;

            uint slot = idx & 0x7FFFFFFFu;
            uint raw = seamKeyData[slot];
            if (raw == 0u)
                return;

            uint key = raw - 1u;
            uint fineLeaf = key & 0x1FFFu;
            uint faceAxis = (key >> 13) & 3u;
            uint faceSide = (key >> 15) & 1u;
            uint localU = (key >> 16) & 0x3Fu;
            uint localV = (key >> 22) & 0x3Fu;
            int d = (int)(slot * 36);
            uint coarseLeaf = (uint)seamDebugData[d + 32];
            uint coarseCell = (uint)seamDebugData[d + 33];
            uint coarseFace = (uint)seamDebugData[d + 34];
            uint fineLeafFromDebug = (uint)seamDebugData[d + 35];

            sb.Append($" {tag}:S{slot} key=0x{raw:X8} fineLeaf={fineLeaf} axis={faceAxis} side={faceSide} local=({localU},{localV}) " +
                      $"coarseLeaf={coarseLeaf} coarseCell={coarseCell} coarseFace={coarseFace} debugFineLeaf={fineLeafFromDebug} " +
                      $"pos={seamPos[slot]} " +
                      $"normal=({seamDebugData[d]},{seamDebugData[d + 1]},{seamDebugData[d + 2]}) " +
                      $"faceCenter=({seamDebugData[d + 4]},{seamDebugData[d + 5]},{seamDebugData[d + 6]}) " +
                      $"plane={seamDebugData[d + 7]} " +
                      $"qef=({seamDebugData[d + 8]},{seamDebugData[d + 9]},{seamDebugData[d + 10]})");

            for (int i = 0; i < 4; i++)
            {
                int f = d + 12 + i * 4;
                sb.Append($" iter{i}=({seamDebugData[f]},{seamDebugData[f + 1]},{seamDebugData[f + 2]};d={seamDebugData[f + 3]})");
            }

            sb.Append($" finalPos=({seamDebugData[d + 28]},{seamDebugData[d + 29]},{seamDebugData[d + 30]}) " +
                      $"finalD={seamDebugData[d + 31]}");
        }


        static Vector3 ProtoNormal(uint idx, Vector3[] seamNrm, float[] prodNormals)
        {
            if ((idx & SeamBit) != 0u)
                return seamNrm[idx & 0x7FFFFFFFu];

            int i = (int)idx * 3;
            return new Vector3(prodNormals[i], prodNormals[i + 1], prodNormals[i + 2]);
        }

        static void AddProtoEdge(
            Dictionary<ulong, List<ulong>> map,
            HashSet<ulong> productionOnlyEdges,
            uint from,
            uint to)
        {
            uint lo = from < to ? from : to;
            uint hi = from > to ? from : to;
            ulong key = ((ulong)lo << 32) | hi;
            ulong dir = ((ulong)from << 32) | to;

            if (!map.TryGetValue(key, out var list))
            {
                list = new List<ulong>(2);
                map.Add(key, list);
            }
            list.Add(dir);

            if ((from & SeamBit) == 0u && (to & SeamBit) == 0u)
                productionOnlyEdges.Add(key);
        }

        static void AddProductionEdgeIfRelevant(
            Dictionary<ulong, List<ulong>> map,
            HashSet<ulong> relevant,
            uint from,
            uint to)
        {
            uint lo = from < to ? from : to;
            uint hi = from > to ? from : to;
            ulong key = ((ulong)lo << 32) | hi;

            if (!relevant.Contains(key))
                return;

            if (!map.TryGetValue(key, out var list))
            {
                list = new List<ulong>(2);
                map.Add(key, list);
            }
            list.Add(((ulong)from << 32) | to);
        }

        static ulong EdgeKey(uint a, uint b)
        {
            uint lo = a < b ? a : b;
            uint hi = a > b ? a : b;
            return ((ulong)lo << 32) | hi;
        }


        static void Sort3(ref uint a, ref uint b, ref uint c)
        {
            if (a > b) { uint t = a; a = b; b = t; }
            if (b > c) { uint t = b; b = c; c = t; }
            if (a > b) { uint t = a; a = b; b = t; }
        }

        static T GetPrivateField<T>(VoxelGpuHierarchy hierarchy, string name)
        {
            FieldInfo field = typeof(VoxelGpuHierarchy).GetField(
                name,
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (field == null)
                throw new MissingFieldException("VoxelGpuHierarchy", name);

            object value = field.GetValue(hierarchy);
            if (value is T typed)
                return typed;

            throw new InvalidCastException(
                $"Field {name} is not {typeof(T).Name}.");
        }

        static uint ReadUInt(GraphicsBuffer buffer)
        {
            if (buffer == null) return 0u;
            uint[] tmp = new uint[1];
            buffer.GetData(tmp, 0, 0, 1);
            return tmp[0];
        }
    }
}
#endif
