using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    public sealed class MultiRegionRegionStats
    {
        public int region;
        public int rx;
        public int rz;
        public int lod;
        public float h;
        public int activeVertices;
        public int interiorTriangles;
        public int boundaryTriangles;
        public int degenerateTriangles;
        public int duplicateTriangles;
        public int invalidRefs;
        public int internalOpenEdges;
        public int nonManifoldEdges;
        public int inconsistentWindingEdges;
        public bool undersampled;
    }

    public sealed class MultiRegionBoundaryStats
    {
        public string id;
        public string kind;
        public int[] regions;
        public int[] lods;
        public int transitionTriangles;
        public int openEdges;
        public int nonManifoldEdges;
        public int inconsistentWindingEdges;
        public int vertexMismatches;
    }

    public sealed class MultiRegionNonManifoldEdge
    {
        public int regionLo;
        public int regionHi;
        public int count;
        public Vector3 p0;
        public Vector3 p1;
        public string classification;
        public string evidence;
    }

    public sealed class MultiRegionDiagnosticResult
    {
        public string scenarioName;
        public string scenarioDescription;
        public int noisePreset;
        public string noisePresetName;
        public string noisePresetDescription;
        public float presetMaxNoiseFrequency;
        public float effectiveMinFeatureSize;
        public bool generationMeasured;
        public float generationMsAvg;
        public float generationMsMin;
        public float generationMsMax;
        public int generationSamples;
        public float radiusMean;
        public float radiusStdDev;
        public string nonManifoldAnalysis;
        public List<MultiRegionNonManifoldEdge> nonManifoldEdgeList = new List<MultiRegionNonManifoldEdge>();
        public string configId;
        public string configName;
        public int scenario;
        public int configIndex;
        public int[] regionLods;
        public int cellVertices;
        public int faceVertices;
        public int splitVertices;
        public int ambiguousFaces;
        public int facePoolCapacity;
        public bool facePoolOverflow;
        public string nonManifoldClassCounts;
        public int totalVertices;
        public int totalTriangles;
        public int indexCount;
        public int indexCapacity;
        public int invalidIndices;
        public int inactiveVertexRefs;
        public int degenerateTriangles;
        public int duplicateTriangles;
        public int boundaryEdges;
        public int externalBoundaryEdges;
        public int internalBoundaryEdges;
        public int nonManifoldEdges;
        public int inconsistentWindingEdges;
        public bool overflow;
        public int sharedBoundaryVertexMismatches;
        public int sharedBoundaryPositionMismatches;
        public int unmatchedBoundaryTriangles;
        public int unmatchedInternalOpenEdges;
        public string positionHash;
        public string normalHash;
        public string indexHash;
        public string counterHash;
        public string combinedHash;
        public string samplingNote;
        public string[] undersampledRegions;
        public MultiRegionRegionStats[] regions;
        public MultiRegionBoundaryStats[] boundaries;
        public string notes;
        public string nonManifoldSamples;

        /// <summary>Hard boundary/crack criteria for the multi-region extension.</summary>
        public bool BoundaryCrackFree
        {
            get
            {
                return !overflow && invalidIndices == 0 && inactiveVertexRefs == 0 &&
                       degenerateTriangles == 0 && duplicateTriangles == 0 &&
                       internalBoundaryEdges == 0 && inconsistentWindingEdges == 0 &&
                       sharedBoundaryVertexMismatches == 0 && sharedBoundaryPositionMismatches == 0 &&
                       unmatchedBoundaryTriangles == 0 && unmatchedInternalOpenEdges == 0 &&
                       !facePoolOverflow;
            }
        }

        /// <summary>Full manifold acceptance. Non-manifold edges are reported separately as a known surface-nets limitation.</summary>
        public bool TopologyAccepted
        {
            get { return BoundaryCrackFree && nonManifoldEdges == 0; }
        }

        public string ToReportText()
        {
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            sb.AppendLine("SCENARIO: " + scenarioName + " (id=" + scenario + ")");
            sb.AppendLine("DESCRIPTION: " + scenarioDescription);
            sb.AppendLine("NOISE_PRESET: " + noisePresetName + " (id=" + noisePreset + ")");
            sb.AppendLine("NOISE_PRESET_DESCRIPTION: " + noisePresetDescription);
            sb.AppendLine("PRESET_MAX_NOISE_FREQUENCY_CYCLES_PER_UNIT: " + presetMaxNoiseFrequency.ToString("F3", inv));
            sb.AppendLine("EFFECTIVE_MIN_FEATURE: " + effectiveMinFeatureSize.ToString("F4", inv));
            sb.AppendLine(string.Format(inv, "MAX_REPRESENTABLE_FREQUENCY_CYCLES_PER_UNIT: LOD0={0:F3} LOD1={1:F3} LOD2={2:F3}",
                MultiRegionNoisePresets.MaxRepresentableFrequency(0), MultiRegionNoisePresets.MaxRepresentableFrequency(1), MultiRegionNoisePresets.MaxRepresentableFrequency(2)));
            if (generationMeasured)
                sb.AppendLine(string.Format(inv, "GENERATION_TIME_MS: avg={0:F3} min={1:F3} max={2:F3} samples={3} (dispatch + GPU sync via counter readback)", generationMsAvg, generationMsMin, generationMsMax, generationSamples));
            else
                sb.AppendLine("GENERATION_TIME_MS: not measured");
            sb.AppendLine("RADIUS_MEAN: " + radiusMean.ToString("F4", inv));
            sb.AppendLine("RADIUS_STDDEV: " + radiusStdDev.ToString("F4", inv));
            sb.AppendLine("CONFIG: " + configName + " (id=" + configId + ")");
            sb.AppendLine("REGION_LODS: [" + string.Join(",", regionLods) + "]");
            sb.AppendLine("SAMPLING_NOTE: " + samplingNote);
            sb.AppendLine("UNDERSAMPLED_REGIONS: " + (undersampledRegions.Length == 0 ? "none" : string.Join(",", undersampledRegions)));
            sb.AppendLine("BOUNDARY_CRACK_FREE: " + (BoundaryCrackFree ? "YES" : "NO"));
            sb.AppendLine("MANIFOLD: " + (nonManifoldEdges == 0 ? "YES" : "NO"));
            sb.AppendLine("TOPOLOGY_ACCEPTED: " + (TopologyAccepted ? "YES" : "NO"));
            sb.AppendLine("CELL_VERTICES: " + cellVertices);
            sb.AppendLine("FACE_VERTICES: " + faceVertices);
            sb.AppendLine("SPLIT_VERTICES: " + splitVertices);
            sb.AppendLine("TOTAL_VERTICES: " + totalVertices);
            int unresolvedCheckerboard = 0;
            if (nonManifoldEdgeList != null)
                for (int i = 0; i < nonManifoldEdgeList.Count; i++)
                    if (nonManifoldEdgeList[i].classification == "CHECKERBOARD_FACE_AMBIGUITY") unresolvedCheckerboard++;
            int resolvedCheckerboard = facePoolOverflow ? 0 : Math.Max(0, ambiguousFaces - unresolvedCheckerboard);
            sb.AppendLine("CHECKERBOARD_FACES_RESOLVED: " + resolvedCheckerboard + " (ambiguous faces total=" + ambiguousFaces + ", unresolved checkerboard edges=" + unresolvedCheckerboard + ")");
            sb.AppendLine("FACE_POOL_CAPACITY: " + facePoolCapacity + " faces");
            sb.AppendLine("FACE_POOL_OVERFLOW: " + (facePoolOverflow ? "YES" : "NO"));
            sb.AppendLine("TOTAL_TRIANGLES: " + totalTriangles);
            sb.AppendLine("INDEX_COUNT: " + indexCount + " / " + indexCapacity);
            sb.AppendLine("OVERFLOW: " + (overflow ? "YES" : "NO"));
            sb.AppendLine("INVALID_INDICES: " + invalidIndices);
            sb.AppendLine("INACTIVE_VERTEX_REFS: " + inactiveVertexRefs);
            sb.AppendLine("DEGENERATE_TRIANGLES: " + degenerateTriangles);
            sb.AppendLine("DUPLICATE_TRIANGLES: " + duplicateTriangles);
            sb.AppendLine("BOUNDARY_EDGES_TOTAL: " + boundaryEdges);
            sb.AppendLine("EXTERNAL_DOMAIN_BOUNDARY_EDGES: " + externalBoundaryEdges);
            sb.AppendLine("INTERNAL_REGION_BOUNDARY_EDGES: " + internalBoundaryEdges);
            sb.AppendLine("NON_MANIFOLD_EDGES: " + nonManifoldEdges);
            if (!string.IsNullOrEmpty(nonManifoldClassCounts)) sb.AppendLine("NON_MANIFOLD_CLASS_COUNTS: " + nonManifoldClassCounts);
            sb.AppendLine("INCONSISTENT_WINDING_EDGES: " + inconsistentWindingEdges);
            sb.AppendLine("SHARED_BOUNDARY_VERTEX_MISMATCHES: " + sharedBoundaryVertexMismatches);
            sb.AppendLine("SHARED_BOUNDARY_POSITION_MISMATCHES: " + sharedBoundaryPositionMismatches);
            sb.AppendLine("UNMATCHED_BOUNDARY_TRIANGLES: " + unmatchedBoundaryTriangles);
            sb.AppendLine("UNMATCHED_INTERNAL_OPEN_EDGES: " + unmatchedInternalOpenEdges);
            sb.AppendLine("HASH_POSITIONS: " + positionHash);
            sb.AppendLine("HASH_NORMALS: " + normalHash);
            sb.AppendLine("HASH_INDICES: " + indexHash);
            sb.AppendLine("HASH_COUNTERS: " + counterHash);
            sb.AppendLine("HASH_COMBINED: " + combinedHash);
            if (!string.IsNullOrEmpty(notes)) sb.AppendLine("NOTES: " + notes);
            sb.AppendLine();
            if (!string.IsNullOrEmpty(nonManifoldSamples)) sb.AppendLine("NON_MANIFOLD_SAMPLES: " + nonManifoldSamples);
            if (!string.IsNullOrEmpty(nonManifoldAnalysis))
            {
                sb.AppendLine("NON_MANIFOLD_ANALYSIS:");
                sb.AppendLine(nonManifoldAnalysis);
            }
            sb.AppendLine("PER_REGION:");
            sb.AppendLine("region rx rz lod h activeVertices interiorTriangles boundaryTriangles degenerate duplicate invalidRefs internalOpenEdges nonManifoldEdges inconsistentWindingEdges undersampled");
            foreach (var r in regions)
            {
                sb.AppendLine(string.Format(inv,
                    "R{0} {1} {2} L{3} {4:F2} {5} {6} {7} {8} {9} {10} {11} {12} {13} {14}",
                    r.region, r.rx, r.rz, r.lod, r.h, r.activeVertices, r.interiorTriangles, r.boundaryTriangles,
                    r.degenerateTriangles, r.duplicateTriangles, r.invalidRefs, r.internalOpenEdges, r.nonManifoldEdges, r.inconsistentWindingEdges, r.undersampled ? "YES" : "NO"));
            }
            sb.AppendLine();
            sb.AppendLine("PER_BOUNDARY:");
            sb.AppendLine("boundary kind regions lods transitionTriangles openEdges nonManifoldEdges inconsistentWindingEdges vertexMismatches");
            foreach (var b in boundaries)
            {
                sb.AppendLine(string.Format(inv,
                    "{0} {1} [{2}] [{3}] {4} {5} {6} {7} {8}",
                    b.id, b.kind, string.Join(",", b.regions), string.Join(",", b.lods),
                    b.transitionTriangles, b.openEdges, b.nonManifoldEdges, b.inconsistentWindingEdges, b.vertexMismatches));
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Targeted diagnostic readback of the actual generated GPU mesh. This class
    /// is never called by the production renderer; it is used only by tests and
    /// diagnostic reports after generation.
    /// </summary>
    public static class MultiRegionDiagnostics
    {
        struct TriKey : IEquatable<TriKey>
        {
            public uint a, b, c;
            public bool Equals(TriKey other) { return a == other.a && b == other.b && c == other.c; }
            public override bool Equals(object obj) { return obj is TriKey && Equals((TriKey)obj); }
            public override int GetHashCode()
            {
                unchecked { return (int)(a * 73856093u ^ b * 19349663u ^ c * 83492791u); }
            }
        }

        struct EdgeInfo
        {
            public int count;
            public int orientation;
            public int triCount;
            public uint tri0, tri1, tri2, tri3;
        }

        public static MultiRegionDiagnosticResult Run(MultiRegionTerrainRenderer renderer)
        {
            if (renderer == null || !renderer.IsBuilt) throw new InvalidOperationException("Renderer is not built.");
            int scenarioId = renderer.Scenario;
            MultiRegionScenario scenario = MultiRegionScenarios.Get(scenarioId);
            MultiRegionNoisePreset preset = MultiRegionNoisePresets.Get(renderer.NoisePreset);
            float effectiveMinFeature = MultiRegionNoisePresets.EffectiveMinFeatureSize(scenarioId, preset.id);
            MultiRegionConfig config = renderer.CurrentConfiguration;
            int[] lods = MultiRegionConfigurations.CloneLods(renderer.RegionLods);

            var result = new MultiRegionDiagnosticResult
            {
                scenarioName = scenario.name,
                scenarioDescription = scenario.description,
                noisePreset = preset.id,
                noisePresetName = preset.name,
                noisePresetDescription = preset.description,
                presetMaxNoiseFrequency = preset.maxNoiseFrequency,
                effectiveMinFeatureSize = effectiveMinFeature,
                configId = config.id,
                configName = config.name,
                scenario = scenarioId,
                configIndex = renderer.CurrentConfigurationIndex,
                regionLods = lods,
                indexCapacity = MultiRegionTerrainRenderer.IndexCapacity,
                samplingNote = scenario.samplingNote
            };

            uint[] counters = new uint[4];
            renderer.CounterBuffer.GetData(counters);
            int indexCount = (int)Math.Min(counters[0], (uint)MultiRegionTerrainRenderer.IndexCapacity);
            result.indexCount = indexCount;
            result.overflow = counters[0] > (uint)MultiRegionTerrainRenderer.IndexCapacity || (counters[0] % 3u) != 0u;
            result.ambiguousFaces = (int)counters[2];
            result.facePoolCapacity = MultiRegionTerrainRenderer.FacePoolFaces;
            result.facePoolOverflow = counters[2] > (uint)MultiRegionTerrainRenderer.FacePoolFaces;
            int activeFaceCount = (int)Math.Min(counters[2], (uint)MultiRegionTerrainRenderer.FacePoolFaces);
            int activeFaceVertexSlots = activeFaceCount * 2;
            int splitBase = MultiRegionTerrainRenderer.TotalCellSlots + activeFaceVertexSlots;
            int maxSplitFit = MultiRegionTerrainRenderer.TotalVertexSlots - splitBase;
            int splitCount = (int)Math.Min(counters[3], (uint)Math.Min(MultiRegionTerrainRenderer.MaxSplitVertices, Math.Max(0, maxSplitFit)));
            uint[] splitAux = new uint[8];
            renderer.SplitAuxBuffer.GetData(splitAux);
            result.overflow = result.overflow || counters[3] > (uint)MultiRegionTerrainRenderer.MaxSplitVertices || splitAux[2] != 0u;
            int readSlots = splitBase + splitCount;

            Vector4[] positions = new Vector4[readSlots];
            Vector4[] normals = new Vector4[readSlots];
            renderer.PositionBuffer.GetData(positions);
            renderer.NormalBuffer.GetData(normals);
            uint[] faceMeta = new uint[activeFaceCount];
            if (activeFaceCount > 0) renderer.FaceVertexMetaBuffer.GetData(faceMeta);
            uint[] splitMeta = new uint[splitCount];
            if (splitCount > 0) renderer.SplitVertexMetaBuffer.GetData(splitMeta, 0, 0, splitCount);
            uint[] signMasks = new uint[MultiRegionTerrainRenderer.TotalCellSlots];
            renderer.CellSignMaskBuffer.GetData(signMasks);
            uint[] indices = new uint[indexCount];
            if (indexCount > 0) renderer.IndexBuffer.GetData(indices, 0, 0, indexCount);

            result.positionHash = HashVector4(positions);
            result.normalHash = HashVector4(normals);
            result.indexHash = HashUInt(indices);
            // Keep the legacy counter hash on the two edge counters so the
            // Original mesh hash stays byte-identical when topology is unchanged.
            result.counterHash = HashUInt(new uint[] { counters[0], counters[1] });
            result.combinedHash = HashString(result.positionHash + "|" + result.normalHash + "|" + result.indexHash + "|" + result.counterHash);

            int regionCount = MultiRegionTerrainRenderer.RegionCount;
            var regionStats = new MultiRegionRegionStats[regionCount];
            var undersampled = new List<string>();
            for (int r = 0; r < regionCount; r++)
            {
                int lod = lods[r];
                regionStats[r] = new MultiRegionRegionStats
                {
                    region = r,
                    rx = MultiRegionConfigurations.RegionRx(r),
                    rz = MultiRegionConfigurations.RegionRz(r),
                    lod = lod,
                    h = MultiRegionConfigurations.LodStep(lod),
                    undersampled = MultiRegionConfigurations.LodStep(lod) > effectiveMinFeature * 0.5f + 1e-5f
                };
                if (regionStats[r].undersampled) undersampled.Add("R" + r);
            }
            result.regions = regionStats;
            result.undersampledRegions = undersampled.ToArray();

            int totalSlots = readSlots;
            int[] vertexRegion = new int[totalSlots];
            int[] vertexI = new int[totalSlots];
            int[] vertexJ = new int[totalSlots];
            int[] vertexK = new int[totalSlots];
            for (int i = 0; i < totalSlots; i++) { vertexRegion[i] = -1; vertexI[i] = -1; vertexJ[i] = -1; vertexK[i] = -1; }

            int cellVertices = 0;
            int faceVertices = 0;
            double radiusSum = 0.0;
            double radiusSumSq = 0.0;
            for (int r = 0; r < regionCount; r++)
            {
                int lod = lods[r];
                int nx = 32 >> lod;
                int ny = 64 >> lod;
                int nz = 32 >> lod;
                int baseSlot = r * MultiRegionTerrainRenderer.MaxCellsPerRegion;
                int count = nx * ny * nz;
                for (int local = 0; local < count; local++)
                {
                    int slot = baseSlot + local;
                    if (positions[slot].w > 0.5f)
                    {
                        vertexRegion[slot] = r;
                        int i = local % nx;
                        int j = (local / nx) % ny;
                        int k = local / (nx * ny);
                        vertexI[slot] = i;
                        vertexJ[slot] = j;
                        vertexK[slot] = k;
                        regionStats[r].activeVertices++;
                        cellVertices++;
                        double rr = Math.Sqrt((double)positions[slot].x * positions[slot].x + (double)positions[slot].y * positions[slot].y + (double)positions[slot].z * positions[slot].z);
                        radiusSum += rr;
                        radiusSumSq += rr * rr;
                    }
                }
            }
            // Appended canonical face vertices (checkerboard faces).
            for (int f = 0; f < activeFaceCount; f++)
            {
                int fr = (int)(faceMeta[f] & 0xFFu);
                if (fr < 0 || fr >= regionCount) continue;
                for (int b = 0; b < 2; b++)
                {
                    int slot = MultiRegionTerrainRenderer.TotalCellSlots + f * 2 + b;
                    if (slot >= readSlots) break;
                    if (positions[slot].w > 0.5f)
                    {
                        vertexRegion[slot] = fr;
                        regionStats[fr].activeVertices++;
                        faceVertices++;
                        double rr = Math.Sqrt((double)positions[slot].x * positions[slot].x + (double)positions[slot].y * positions[slot].y + (double)positions[slot].z * positions[slot].z);
                        radiusSum += rr;
                        radiusSumSq += rr * rr;
                    }
                }
            }
            int splitVertices = 0;
            for (int s = 0; s < splitCount; s++)
            {
                int slot = splitBase + s;
                uint src = splitMeta[s] & 0x00FFFFFFu;
                if (src >= (uint)readSlots) continue;
                if (positions[slot].w <= 0.5f) continue;
                int sr = vertexRegion[src];
                if (sr < 0) continue;
                vertexRegion[slot] = sr;
                vertexI[slot] = vertexI[src];
                vertexJ[slot] = vertexJ[src];
                vertexK[slot] = vertexK[src];
                regionStats[sr].activeVertices++;
                splitVertices++;
                double rr = Math.Sqrt((double)positions[slot].x * positions[slot].x + (double)positions[slot].y * positions[slot].y + (double)positions[slot].z * positions[slot].z);
                radiusSum += rr;
                radiusSumSq += rr * rr;
            }
            result.cellVertices = cellVertices;
            result.faceVertices = faceVertices;
            result.splitVertices = splitVertices;
            int totalVertices = cellVertices + faceVertices + splitVertices;
            result.totalVertices = totalVertices;
            if (totalVertices > 0)
            {
                double meanR = radiusSum / totalVertices;
                double varR = Math.Max(0.0, radiusSumSq / totalVertices - meanR * meanR);
                result.radiusMean = (float)meanR;
                result.radiusStdDev = (float)Math.Sqrt(varR);
            }

            // Build boundary descriptors: 12 internal faces + 4 internal corner lines.
            var boundaries = new List<MultiRegionBoundaryStats>();
            for (int rx = 0; rx < 2; rx++)
            {
                for (int rz = 0; rz < 3; rz++)
                {
                    int r0 = MultiRegionConfigurations.RegionIndex(rx, rz);
                    int r1 = MultiRegionConfigurations.RegionIndex(rx + 1, rz);
                    boundaries.Add(new MultiRegionBoundaryStats
                    {
                        id = "X=" + (rx == 0 ? "-4" : "4") + ",rz=" + rz,
                        kind = "face",
                        regions = new[] { r0, r1 },
                        lods = new[] { lods[r0], lods[r1] }
                    });
                }
            }
            for (int rz = 0; rz < 2; rz++)
            {
                for (int rx = 0; rx < 3; rx++)
                {
                    int r0 = MultiRegionConfigurations.RegionIndex(rx, rz);
                    int r1 = MultiRegionConfigurations.RegionIndex(rx, rz + 1);
                    boundaries.Add(new MultiRegionBoundaryStats
                    {
                        id = "Z=" + (rz == 0 ? "-4" : "4") + ",rx=" + rx,
                        kind = "face",
                        regions = new[] { r0, r1 },
                        lods = new[] { lods[r0], lods[r1] }
                    });
                }
            }
            int[][] lineRegions =
            {
                new[] { 0, 1, 3, 4 },
                new[] { 1, 2, 4, 5 },
                new[] { 3, 4, 6, 7 },
                new[] { 4, 5, 7, 8 }
            };
            string[] lineNames = { "Line(x=-4,z=-4)", "Line(x=4,z=-4)", "Line(x=-4,z=4)", "Line(x=4,z=4)" };
            for (int i = 0; i < lineRegions.Length; i++)
            {
                int[] lr = lineRegions[i];
                boundaries.Add(new MultiRegionBoundaryStats
                {
                    id = lineNames[i],
                    kind = "line",
                    regions = lr,
                    lods = new[] { lods[lr[0]], lods[lr[1]], lods[lr[2]], lods[lr[3]] }
                });
            }
            result.boundaries = boundaries.ToArray();

            var edgeMap = new Dictionary<ulong, EdgeInfo>();
            var triSet = new HashSet<TriKey>();
            int invalidIndices = 0;
            int inactiveVertexRefs = 0;
            int degenerate = 0;
            int duplicate = 0;
            int sharedVertexMismatch = 0;
            int unmatchedBoundaryTriangles = 0;
            int triCount = indexCount / 3;
            var degenerateSamples = new StringBuilder();
            var openSamples = new StringBuilder();
            var posMismatchSamples = new StringBuilder();

            for (int t = 0; t < triCount; t++)
            {
                uint a = indices[t * 3];
                uint b = indices[t * 3 + 1];
                uint c = indices[t * 3 + 2];
                bool valid = true;
                if (a >= (uint)totalSlots || b >= (uint)totalSlots || c >= (uint)totalSlots)
                {
                    invalidIndices++;
                    valid = false;
                }
                if (!valid) continue;

                int ra = vertexRegion[a];
                int rb = vertexRegion[b];
                int rc = vertexRegion[c];
                if (ra < 0) inactiveVertexRefs++;
                if (rb < 0) inactiveVertexRefs++;
                if (rc < 0) inactiveVertexRefs++;

                int[] regs = UniqueRegions(ra, rb, rc);
                if (regs.Length == 1)
                {
                    regionStats[regs[0]].interiorTriangles++;
                }
                else
                {
                    for (int i = 0; i < regs.Length; i++) regionStats[regs[i]].boundaryTriangles++;
                }

                Vector3 pa = new Vector3(positions[a].x, positions[a].y, positions[a].z);
                Vector3 pb = new Vector3(positions[b].x, positions[b].y, positions[b].z);
                Vector3 pc = new Vector3(positions[c].x, positions[c].y, positions[c].z);
                float area2 = Vector3.Cross(pb - pa, pc - pa).magnitude;
                bool isDegenerate = a == b || b == c || a == c || area2 < 1e-10f;
                if (isDegenerate)
                {
                    degenerate++;
                    if (regs.Length == 1) regionStats[regs[0]].degenerateTriangles++;
                    if (degenerateSamples.Length < 1600)
                        degenerateSamples.Append("[t" + t + " " + SlotLabel(a, vertexRegion, vertexI, vertexJ, vertexK) + SlotLabel(b, vertexRegion, vertexI, vertexJ, vertexK) + SlotLabel(c, vertexRegion, vertexI, vertexJ, vertexK) + " p=" + Fmt(positions[a]) + "/" + Fmt(positions[b]) + "/" + Fmt(positions[c]) + "] ");
                }

                uint sa = a, sb = b, sc = c;
                if (sa > sb) { uint tmp = sa; sa = sb; sb = tmp; }
                if (sb > sc) { uint tmp = sb; sb = sc; sc = tmp; }
                if (sa > sb) { uint tmp = sa; sa = sb; sb = tmp; }
                var key = new TriKey { a = sa, b = sb, c = sc };
                if (!triSet.Add(key))
                {
                    duplicate++;
                    if (regs.Length == 1) regionStats[regs[0]].duplicateTriangles++;
                }

                if (regs.Length > 1)
                {
                    int bi = FindBoundary(boundaries, regs);
                    if (bi < 0)
                    {
                        unmatchedBoundaryTriangles++;
                    }
                    else
                    {
                        boundaries[bi].transitionTriangles++;
                        if (a >= (uint)totalSlots || b >= (uint)totalSlots || c >= (uint)totalSlots ||
                            !ContainsRegion(boundaries[bi].regions, ra) || !ContainsRegion(boundaries[bi].regions, rb) || !ContainsRegion(boundaries[bi].regions, rc))
                        {
                            sharedVertexMismatch++;
                            boundaries[bi].vertexMismatches++;
                        }
                    }
                }

                AddEdge(edgeMap, a, b, c);
                AddEdge(edgeMap, b, c, a);
                AddEdge(edgeMap, c, a, b);
            }

            int boundaryEdges = 0, externalEdges = 0, internalEdges = 0, nonManifold = 0, winding = 0;
            int unmatchedInternalOpen = 0;
            var nmSamples = new StringBuilder();
            foreach (var kv in edgeMap)
            {
                uint lo = (uint)(kv.Key >> 32);
                uint hi = (uint)(kv.Key & 0xffffffffu);
                EdgeInfo info = kv.Value;
                if (info.count == 1)
                {
                    boundaryEdges++;
                    bool external = ShareExternalFace(lo, hi, vertexRegion, vertexI, vertexJ, vertexK, lods);
                    if (external)
                    {
                        externalEdges++;
                    }
                    else
                    {
                        internalEdges++;
                        if (openSamples.Length < 1600)
                            openSamples.Append("[count=" + info.count + " " + SlotLabel(lo, vertexRegion, vertexI, vertexJ, vertexK) + SlotLabel(hi, vertexRegion, vertexI, vertexJ, vertexK) + " p=" + Fmt(positions[lo]) + "->" + Fmt(positions[hi]) + "] ");
                        int r1 = vertexRegion[lo];
                        int r2 = vertexRegion[hi];
                        int[] regs = UniqueRegions(r1, r2, -1);
                        if (regs.Length == 1)
                        {
                            regionStats[regs[0]].internalOpenEdges++;
                        }
                        else
                        {
                            int bi = FindBoundary(boundaries, regs);
                            if (bi >= 0) boundaries[bi].openEdges++;
                            else unmatchedInternalOpen++;
                        }
                    }
                }
                else if (info.count > 2)
                {
                    nonManifold++;
                    AttributeEdge(boundaries, regionStats, vertexRegion[lo], vertexRegion[hi], 0);
                    if (nmSamples.Length < 600)
                    {
                        nmSamples.Append("[r" + vertexRegion[lo] + "/r" + vertexRegion[hi] + " count=" + info.count + " p=" + Fmt(positions[lo]) + "->" + Fmt(positions[hi]) + "] ");
                    }
                    result.nonManifoldEdgeList.Add(BuildNonManifoldEdge(lo, hi, info, positions, vertexRegion, vertexI, vertexJ, vertexK, lods, scenarioId, preset.id, signMasks));
                }
                else if (info.count == 2 && info.orientation != 0)
                {
                    winding++;
                    AttributeEdge(boundaries, regionStats, vertexRegion[lo], vertexRegion[hi], 1);
                }
            }

            // Cross-region coincident active vertex positions (quantized 1 mm).
            int positionMismatch = 0;
            var posMap = new Dictionary<long, int>();
            for (int slot = 0; slot < readSlots; slot++)
            {
                int r = vertexRegion[slot];
                if (r < 0) continue;
                long qx = (long)Math.Round(positions[slot].x * 1000.0);
                long qy = (long)Math.Round(positions[slot].y * 1000.0);
                long qz = (long)Math.Round(positions[slot].z * 1000.0);
                long key = ((qx + 100000L) << 42) | ((qy + 100000L) << 21) | (qz + 100000L);
                int firstRegion;
                if (posMap.TryGetValue(key, out firstRegion))
                {
                    if (firstRegion != r)
                    {
                        positionMismatch++;
                        if (posMismatchSamples.Length < 1600)
                            posMismatchSamples.Append("[r" + firstRegion + "/r" + r + " slot=" + slot + " p=" + Fmt(positions[slot]) + "] ");
                    }
                }
                else
                {
                    posMap.Add(key, r);
                }
            }

            result.invalidIndices = invalidIndices;
            result.inactiveVertexRefs = inactiveVertexRefs;
            result.degenerateTriangles = degenerate;
            result.duplicateTriangles = duplicate;
            result.boundaryEdges = boundaryEdges;
            result.externalBoundaryEdges = externalEdges;
            result.internalBoundaryEdges = internalEdges;
            result.nonManifoldEdges = nonManifold;
            result.inconsistentWindingEdges = winding;
            result.sharedBoundaryVertexMismatches = sharedVertexMismatch;
            result.sharedBoundaryPositionMismatches = positionMismatch;
            result.unmatchedBoundaryTriangles = unmatchedBoundaryTriangles;
            result.unmatchedInternalOpenEdges = unmatchedInternalOpen;
            result.nonManifoldSamples = nmSamples.ToString();
            result.totalTriangles = triCount;
            if (result.nonManifoldEdgeList.Count > 0)
            {
                var nmAnalysis = new StringBuilder();
                var classCounts = new Dictionary<string, int>();
                for (int i = 0; i < result.nonManifoldEdgeList.Count; i++)
                {
                    MultiRegionNonManifoldEdge edge = result.nonManifoldEdgeList[i];
                    nmAnalysis.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "r{0}/r{1} count={2} p={3}->{4} | CLASS={5} | {6}",
                        edge.regionLo, edge.regionHi, edge.count, Fmt(edge.p0), Fmt(edge.p1), edge.classification, edge.evidence));
                    int cc;
                    classCounts.TryGetValue(edge.classification, out cc);
                    classCounts[edge.classification] = cc + 1;
                }
                result.nonManifoldAnalysis = nmAnalysis.ToString();
                var ccText = new StringBuilder();
                foreach (var kv in classCounts) ccText.Append(kv.Key + "=" + kv.Value + " ");
                result.nonManifoldClassCounts = ccText.ToString().Trim();
            }

            var notes = new StringBuilder();
            notes.Append("External domain boundary edges are open by design (domain box x[-12,12], y[14,30], z[-12,12]). ");
            notes.Append("Internal region boundary edges must be zero. ");
            notes.Append("Shared-boundary vertex mismatches check boundary-triangle vertex ownership; position mismatches check coincident active vertices across regions at 1 mm quantization.");
            if (result.undersampledRegions.Length > 0)
                notes.Append(" Undersampled regions: " + string.Join(",", result.undersampledRegions) + " — feature is below sampling resolution there; this is reported, not silently accepted.");
            if (degenerateSamples.Length > 0) notes.Append(" DEGENERATE_SAMPLES: " + degenerateSamples);
            if (openSamples.Length > 0) notes.Append(" INTERNAL_OPEN_EDGE_SAMPLES: " + openSamples);
            if (posMismatchSamples.Length > 0) notes.Append(" POSITION_MISMATCH_SAMPLES: " + posMismatchSamples);
            result.notes = notes.ToString();
            return result;
        }

        static char SignChar(float d) { return d < 0f ? '-' : '+'; }

        static string SlotLabel(uint slot, int[] vr, int[] vi, int[] vj, int[] vk)
        {
            if (slot >= (uint)MultiRegionTerrainRenderer.TotalCellSlots)
                return "(faceVertex:r" + vr[slot] + ")";
            return "(r" + vr[slot] + ":" + vi[slot] + "," + vj[slot] + "," + vk[slot] + ")";
        }

        static int CountMaskFaceSignChanges(uint mask, int c00, int c10, int c11, int c01)
        {
            uint s00 = (mask >> c00) & 1u;
            uint s10 = (mask >> c10) & 1u;
            uint s11 = (mask >> c11) & 1u;
            uint s01 = (mask >> c01) & 1u;
            int sc = 0;
            if (s00 != s10) sc++;
            if (s10 != s11) sc++;
            if (s11 != s01) sc++;
            if (s01 != s00) sc++;
            return sc;
        }

        static MultiRegionNonManifoldEdge BuildNonManifoldEdge(uint lo, uint hi, EdgeInfo info, Vector4[] positions,
            int[] vertexRegion, int[] vi, int[] vj, int[] vk, int[] lods, int scenarioId, int noisePreset, uint[] signMasks)
        {
            var e = new MultiRegionNonManifoldEdge
            {
                regionLo = vertexRegion[lo],
                regionHi = vertexRegion[hi],
                count = info.count,
                p0 = new Vector3(positions[lo].x, positions[lo].y, positions[lo].z),
                p1 = new Vector3(positions[hi].x, positions[hi].y, positions[hi].z)
            };
            if (e.regionLo < 0 || e.regionHi < 0)
            {
                e.classification = "INVALID_REGION";
                e.evidence = "Dual edge references an inactive cell.";
                return e;
            }
            string incident = " edgeCells=[" + SlotLabel(lo, vertexRegion, vi, vj, vk) + "," + SlotLabel(hi, vertexRegion, vi, vj, vk) + "] incidentTriangles=[";
            if (info.triCount > 0) incident += "(" + SlotLabel(lo, vertexRegion, vi, vj, vk) + "," + SlotLabel(hi, vertexRegion, vi, vj, vk) + "," + SlotLabel(info.tri0, vertexRegion, vi, vj, vk) + ")";
            if (info.triCount > 1) incident += ",(" + SlotLabel(lo, vertexRegion, vi, vj, vk) + "," + SlotLabel(hi, vertexRegion, vi, vj, vk) + "," + SlotLabel(info.tri1, vertexRegion, vi, vj, vk) + ")";
            if (info.triCount > 2) incident += ",(" + SlotLabel(lo, vertexRegion, vi, vj, vk) + "," + SlotLabel(hi, vertexRegion, vi, vj, vk) + "," + SlotLabel(info.tri2, vertexRegion, vi, vj, vk) + ")";
            if (info.triCount > 3) incident += ",(" + SlotLabel(lo, vertexRegion, vi, vj, vk) + "," + SlotLabel(hi, vertexRegion, vi, vj, vk) + "," + SlotLabel(info.tri3, vertexRegion, vi, vj, vk) + ")";
            incident += "]";
            if (lo >= (uint)MultiRegionTerrainRenderer.TotalCellSlots || hi >= (uint)MultiRegionTerrainRenderer.TotalCellSlots)
            {
                e.classification = "OTHER_TOPOLOGY_DEFECT";
                e.evidence = "dual edge touches a canonical face vertex" + incident + " -> non-manifold edge involving a face-resolver vertex; investigate polygon connectivity.";
                return e;
            }
            if (e.regionLo != e.regionHi)
            {
                // Shared region boundary dual edge: inspect the finer boundary face for ambiguity.
                int rFine = lods[e.regionLo] <= lods[e.regionHi] ? e.regionLo : e.regionHi;
                uint slotFine = rFine == e.regionLo ? lo : hi;
                int rOther = rFine == e.regionLo ? e.regionHi : e.regionLo;
                int lodF = lods[rFine];
                float hF = MultiRegionConfigurations.LodStep(lodF);
                int rxF = MultiRegionConfigurations.RegionRx(rFine), rzF = MultiRegionConfigurations.RegionRz(rFine);
                int rxO = MultiRegionConfigurations.RegionRx(rOther), rzO = MultiRegionConfigurations.RegionRz(rOther);
                Vector3 originF = new Vector3(-12f + rxF * 8f, 14f, -12f + rzF * 8f);
                int fi = vi[slotFine], fj = vj[slotFine], fk = vk[slotFine];
                int nxF = 32 >> lodF, nyF = 64 >> lodF, nzF = 32 >> lodF;
                Vector3 bfBase, bfU, bfV;
                int bfAxis;
                if (rxF != rxO)
                {
                    bfAxis = 0;
                    float x = originF.x + (rxO > rxF ? nxF : 0) * hF;
                    bfBase = new Vector3(x, originF.y + fj * hF, originF.z + fk * hF);
                    bfU = new Vector3(0f, hF, 0f);
                    bfV = new Vector3(0f, 0f, hF);
                }
                else
                {
                    bfAxis = 2;
                    float z = originF.z + (rzO > rzF ? nzF : 0) * hF;
                    bfBase = new Vector3(originF.x + fi * hF, originF.y + fj * hF, z);
                    bfU = new Vector3(hF, 0f, 0f);
                    bfV = new Vector3(0f, hF, 0f);
                }
                Vector3 b00 = bfBase;
                Vector3 b10 = bfBase + bfU;
                Vector3 b11 = bfBase + bfU + bfV;
                Vector3 b01 = bfBase + bfV;
                float density00 = MultiRegionCollisionField.Density(scenarioId, b00, noisePreset);
                float density10 = MultiRegionCollisionField.Density(scenarioId, b10, noisePreset);
                float density11 = MultiRegionCollisionField.Density(scenarioId, b11, noisePreset);
                float density01 = MultiRegionCollisionField.Density(scenarioId, b01, noisePreset);
                float center = MultiRegionCollisionField.Density(scenarioId, bfBase + 0.5f * bfU + 0.5f * bfV, noisePreset);
                int sc = 0;
                if ((density00 < 0f) != (density10 < 0f)) sc++;
                if ((density10 < 0f) != (density11 < 0f)) sc++;
                if ((density11 < 0f) != (density01 < 0f)) sc++;
                if ((density01 < 0f) != (density00 < 0f)) sc++;
                // Sign changes from the actual GPU cell sign mask (authoritative).
                int gc00, gc10, gc11, gc01;
                if (rxF != rxO)
                {
                    if (rxO > rxF) { gc00 = 1; gc10 = 3; gc11 = 7; gc01 = 5; }
                    else { gc00 = 0; gc10 = 2; gc11 = 6; gc01 = 4; }
                }
                else
                {
                    if (rzO > rzF) { gc00 = 4; gc10 = 5; gc11 = 7; gc01 = 6; }
                    else { gc00 = 0; gc10 = 1; gc11 = 3; gc01 = 2; }
                }
                int gpuSC = CountMaskFaceSignChanges(signMasks[slotFine], gc00, gc10, gc11, gc01);
                string pat = "" + SignChar(density00) + SignChar(density10) + SignChar(density11) + SignChar(density01);
                e.evidence = string.Format(CultureInfo.InvariantCulture,
                    "boundary edge R{0}(LOD{1} h={2:F2})/R{3}(LOD{4}); finer boundary face axis{5} corners={6} d=[{7:F3},{8:F3},{9:F3},{10:F3}] centerD={11:F3} cpuSignChanges={12} gpuFaceSignChanges={13}",
                    rFine, lodF, hF, rOther, lods[rOther], bfAxis, pat, density00, density10, density11, density01, center, sc, gpuSC) + incident;
                if (lodF != lods[rOther])
                {
                    e.classification = "LOD_TRANSITION_DEFECT";
                    e.evidence += " -> cross-LOD boundary dual edge (finer R" + rFine + " LOD" + lodF + " vs R" + rOther + " LOD" + lods[rOther] + "); GPU finer boundary face has " + gpuSC + " sign changes" + (gpuSC == 4 ? " (checkerboard at an LOD transition; same-LOD canonical face resolver does not apply across unequal cell steps)." : " (shared transition topology puts extra triangles on the cross-LOD dual edge).");
                }
                else if (gpuSC == 4)
                {
                    e.classification = "CHECKERBOARD_FACE_AMBIGUITY";
                    e.evidence += " -> same-LOD cross-region checkerboard face still puts >2 triangles on the dual edge (resolver did not cover this face).";
                }
                else if (gpuSC == 2)
                {
                    e.classification = "CROSS_REGION_OWNERSHIP_DEFECT";
                    e.evidence += " -> same-LOD cross-region dual edge with unambiguous fine face (2 sign changes) yet >2 triangles share it; ownership/transition polygon defect.";
                }
                else
                {
                    e.classification = "INTRINSIC_SINGULARITY";
                    e.evidence += " -> boundary face has " + gpuSC + " GPU sign changes; near-zero/degenerate sampling or intrinsic singular field.";
                }
                return e;
            }
            int r = e.regionLo;
            int i1 = vi[lo], j1 = vj[lo], k1 = vk[lo];
            int i2 = vi[hi], j2 = vj[hi], k2 = vk[hi];
            int di = i2 - i1, dj = j2 - j1, dk = k2 - k1;
            int manhattan = Math.Abs(di) + Math.Abs(dj) + Math.Abs(dk);
            if (manhattan != 1)
            {
                e.classification = "NON_ADJACENT_CELL_DUAL_EDGE";
                e.evidence = string.Format(CultureInfo.InvariantCulture,
                    "Cells ({0},{1},{2}) and ({3},{4},{5}) in R{6} are not face-adjacent; investigate dual topology.",
                    i1, j1, k1, i2, j2, k2, r);
                return e;
            }
            int axis = Math.Abs(di) == 1 ? 0 : (Math.Abs(dj) == 1 ? 1 : 2);
            int lod = lods[r];
            float h = MultiRegionConfigurations.LodStep(lod);
            int rx = MultiRegionConfigurations.RegionRx(r), rz = MultiRegionConfigurations.RegionRz(r);
            Vector3 origin = new Vector3(-12f + rx * 8f, 14f, -12f + rz * 8f);
            int ci = Math.Min(i1, i2), cj = Math.Min(j1, j2), ck = Math.Min(k1, k2);
            Vector3 corner = origin + new Vector3(ci * h, cj * h, ck * h);
            Vector3 faceBase, uAxis, vAxis;
            if (axis == 0)
            {
                faceBase = new Vector3(origin.x + Math.Max(i1, i2) * h, corner.y, corner.z);
                uAxis = new Vector3(0f, h, 0f);
                vAxis = new Vector3(0f, 0f, h);
            }
            else if (axis == 1)
            {
                faceBase = new Vector3(corner.x, origin.y + Math.Max(j1, j2) * h, corner.z);
                uAxis = new Vector3(h, 0f, 0f);
                vAxis = new Vector3(0f, 0f, h);
            }
            else
            {
                faceBase = new Vector3(corner.x, corner.y, origin.z + Math.Max(k1, k2) * h);
                uAxis = new Vector3(h, 0f, 0f);
                vAxis = new Vector3(0f, h, 0f);
            }
            Vector3 p00 = faceBase;
            Vector3 p10 = faceBase + uAxis;
            Vector3 p11 = faceBase + uAxis + vAxis;
            Vector3 p01 = faceBase + vAxis;
            float d00 = MultiRegionCollisionField.Density(scenarioId, p00, noisePreset);
            float d10 = MultiRegionCollisionField.Density(scenarioId, p10, noisePreset);
            float d11 = MultiRegionCollisionField.Density(scenarioId, p11, noisePreset);
            float d01 = MultiRegionCollisionField.Density(scenarioId, p01, noisePreset);
            float dCenter = MultiRegionCollisionField.Density(scenarioId, faceBase + 0.5f * uAxis + 0.5f * vAxis, noisePreset);
            int signChanges = 0;
            if ((d00 < 0f) != (d10 < 0f)) signChanges++;
            if ((d10 < 0f) != (d11 < 0f)) signChanges++;
            if ((d11 < 0f) != (d01 < 0f)) signChanges++;
            if ((d01 < 0f) != (d00 < 0f)) signChanges++;
            string pattern = "" + SignChar(d00) + SignChar(d10) + SignChar(d11) + SignChar(d01);

            Vector3[] crossings = new Vector3[4];
            int nCross = 0;
            AddFaceCrossing(crossings, ref nCross, p00, p10, d00, d10);
            AddFaceCrossing(crossings, ref nCross, p10, p11, d10, d11);
            AddFaceCrossing(crossings, ref nCross, p11, p01, d11, d01);
            AddFaceCrossing(crossings, ref nCross, p01, p00, d01, d00);
            float minCrossDist = float.MaxValue;
            for (int a = 0; a < nCross; a++)
            {
                for (int b = a + 1; b < nCross; b++)
                {
                    float dist = Vector3.Distance(crossings[a], crossings[b]);
                    if (dist < minCrossDist) minCrossDist = dist;
                }
            }
            if (nCross < 2) minCrossDist = 0f;

            uint ownerSlot = axis == 0 ? (i1 < i2 ? lo : hi) : (axis == 1 ? (j1 < j2 ? lo : hi) : (k1 < k2 ? lo : hi));
            uint ownerMask = signMasks[ownerSlot];
            int gpuFaceSC;
            if (axis == 0) gpuFaceSC = CountMaskFaceSignChanges(ownerMask, 1, 3, 7, 5);
            else if (axis == 1) gpuFaceSC = CountMaskFaceSignChanges(ownerMask, 2, 3, 7, 6);
            else gpuFaceSC = CountMaskFaceSignChanges(ownerMask, 4, 5, 7, 6);
            e.evidence = string.Format(CultureInfo.InvariantCulture,
                "region=R{0} lod={1} h={2:F2} sharedFace=axis{3} corners={4} d=[{5:F3},{6:F3},{7:F3},{8:F3}] centerD={9:F3} cpuSignChanges={10} gpuFaceSignChanges={11} minCrossingDistance={12:F3}",
                r, lod, h, axis, pattern, d00, d10, d11, d01, dCenter, signChanges, gpuFaceSC, minCrossDist) + incident;
            if (gpuFaceSC == 4)
            {
                e.classification = "CHECKERBOARD_FACE_AMBIGUITY";
                e.evidence += " -> GPU checkerboard cell face (4 sign changes): all four boundary edges emit quads sharing this dual edge. The existing surface-nets polygonizer does not resolve ambiguous faces here.";
            }
            else if (gpuFaceSC == 2)
            {
                bool neighborRegionIncident = false;
                if (info.triCount > 0 && vertexRegion[info.tri0] != r) neighborRegionIncident = true;
                if (info.triCount > 1 && vertexRegion[info.tri1] != r) neighborRegionIncident = true;
                if (info.triCount > 2 && vertexRegion[info.tri2] != r) neighborRegionIncident = true;
                if (info.triCount > 3 && vertexRegion[info.tri3] != r) neighborRegionIncident = true;
                if (neighborRegionIncident)
                {
                    e.classification = "LOD_TRANSITION_DEFECT";
                    e.evidence += " -> GPU face is unambiguous (2 sign changes) yet extra triangles share the dual edge; incident third cells belong to another region/LOD, so fine/coarse transition polygons duplicate this coarse cell-pair edge. LOD transition topology defect, not a checkerboard face.";
                }
                else
                {
                    e.classification = "OTHER_TOPOLOGY_DEFECT";
                    e.evidence += " -> GPU face is unambiguous (2 sign changes) yet >2 interior triangles share the dual edge; dual polygon topology defect.";
                }
            }
            else
            {
                e.classification = "INTRINSIC_SINGULARITY";
                e.evidence += " -> GPU face has " + gpuFaceSC + " sign changes with >2 incident triangles; near-zero/degenerate sampling or intrinsic singular field.";
            }
            return e;
        }

        static void AddFaceCrossing(Vector3[] crossings, ref int count, Vector3 p0, Vector3 p1, float d0, float d1)
        {
            if ((d0 < 0f) == (d1 < 0f)) return;
            float t = d0 / (d0 - d1);
            if (count < crossings.Length) crossings[count++] = Vector3.Lerp(p0, p1, t);
        }

        static void AddEdge(Dictionary<ulong, EdgeInfo> map, uint a, uint b, uint third)
        {
            uint lo = a < b ? a : b;
            uint hi = a < b ? b : a;
            int orient = a < b ? 1 : -1;
            ulong key = ((ulong)lo << 32) | hi;
            EdgeInfo info;
            if (map.TryGetValue(key, out info))
            {
                info.count++;
                info.orientation += orient;
                if (info.triCount == 0) info.tri0 = third;
                else if (info.triCount == 1) info.tri1 = third;
                else if (info.triCount == 2) info.tri2 = third;
                else if (info.triCount == 3) info.tri3 = third;
                info.triCount++;
                map[key] = info;
            }
            else
            {
                map.Add(key, new EdgeInfo { count = 1, orientation = orient, triCount = 1, tri0 = third });
            }
        }

        static int[] UniqueRegions(int a, int b, int c)
        {
            int[] tmp = new int[3];
            int n = 0;
            if (a >= 0) tmp[n++] = a;
            if (b >= 0 && !Contains(tmp, n, b)) tmp[n++] = b;
            if (c >= 0 && !Contains(tmp, n, c)) tmp[n++] = c;
            int[] res = new int[n];
            Array.Copy(tmp, res, n);
            return res;
        }

        static bool Contains(int[] arr, int count, int value)
        {
            for (int i = 0; i < count; i++) if (arr[i] == value) return true;
            return false;
        }

        static bool ContainsRegion(int[] arr, int value)
        {
            if (value < 0) return false;
            for (int i = 0; i < arr.Length; i++) if (arr[i] == value) return true;
            return false;
        }

        static int FindBoundary(List<MultiRegionBoundaryStats> boundaries, int[] regs)
        {
            // A face transition triangle references two regions. A line transition
            // quad references four regions, so each of its two triangles references
            // three of those four regions.
            if (regs.Length == 2)
            {
                for (int i = 0; i < boundaries.Count; i++)
                {
                    var b = boundaries[i];
                    if (b.kind != "face" || b.regions.Length != 2) continue;
                    if (ContainsRegion(b.regions, regs[0]) && ContainsRegion(b.regions, regs[1])) return i;
                }
            }
            else if (regs.Length >= 3)
            {
                for (int i = 0; i < boundaries.Count; i++)
                {
                    var b = boundaries[i];
                    if (b.kind != "line" || b.regions.Length < regs.Length) continue;
                    bool all = true;
                    for (int j = 0; j < regs.Length; j++)
                    {
                        if (!ContainsRegion(b.regions, regs[j])) { all = false; break; }
                    }
                    if (all) return i;
                }
            }
            return -1;
        }

        static void AttributeEdge(List<MultiRegionBoundaryStats> boundaries, MultiRegionRegionStats[] regions, int r1, int r2, int field)
        {
            int[] regs = UniqueRegions(r1, r2, -1);
            if (regs.Length == 0) return;
            if (regs.Length == 1)
            {
                if (field == 0) regions[regs[0]].nonManifoldEdges++;
                else regions[regs[0]].inconsistentWindingEdges++;
                return;
            }
            int bi = FindBoundary(boundaries, regs);
            if (bi < 0) return;
            if (field == 0) boundaries[bi].nonManifoldEdges++;
            else boundaries[bi].inconsistentWindingEdges++;
        }

        static string Fmt(Vector4 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);
        }

        static bool ShareExternalFace(uint lo, uint hi, int[] vertexRegion, int[] vi, int[] vj, int[] vk, int[] lods)
        {
            int r1 = vertexRegion[lo];
            int r2 = vertexRegion[hi];
            if (r1 < 0 || r2 < 0) return false;
            int nx1 = 32 >> lods[r1], ny1 = 64 >> lods[r1], nz1 = 32 >> lods[r1];
            int nx2 = 32 >> lods[r2], ny2 = 64 >> lods[r2], nz2 = 32 >> lods[r2];
            int rx1 = MultiRegionConfigurations.RegionRx(r1), rz1 = MultiRegionConfigurations.RegionRz(r1);
            int rx2 = MultiRegionConfigurations.RegionRx(r2), rz2 = MultiRegionConfigurations.RegionRz(r2);
            bool xmin1 = rx1 == 0 && vi[lo] == 0, xmin2 = rx2 == 0 && vi[hi] == 0;
            bool xmax1 = rx1 == 2 && vi[lo] == nx1 - 1, xmax2 = rx2 == 2 && vi[hi] == nx2 - 1;
            bool zmin1 = rz1 == 0 && vk[lo] == 0, zmin2 = rz2 == 0 && vk[hi] == 0;
            bool zmax1 = rz1 == 2 && vk[lo] == nz1 - 1, zmax2 = rz2 == 2 && vk[hi] == nz2 - 1;
            bool ymin1 = vj[lo] == 0, ymin2 = vj[hi] == 0;
            bool ymax1 = vj[lo] == ny1 - 1, ymax2 = vj[hi] == ny2 - 1;
            return (xmin1 && xmin2) || (xmax1 && xmax2) || (zmin1 && zmin2) || (zmax1 && zmax2) || (ymin1 && ymin2) || (ymax1 && ymax2);
        }

        static string HashVector4(Vector4[] data)
        {
            byte[] bytes = new byte[data.Length * 16];
            for (int i = 0; i < data.Length; i++)
            {
                int o = i * 16;
                Buffer.BlockCopy(BitConverter.GetBytes(data[i].x), 0, bytes, o, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(data[i].y), 0, bytes, o + 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(data[i].z), 0, bytes, o + 8, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(data[i].w), 0, bytes, o + 12, 4);
            }
            return HashBytes(bytes);
        }

        static string HashUInt(uint[] data)
        {
            byte[] bytes = new byte[data.Length * 4];
            Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
            return HashBytes(bytes);
        }

        static string HashBytes(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static string HashString(string text)
        {
            return HashBytes(Encoding.UTF8.GetBytes(text));
        }
    }
}
