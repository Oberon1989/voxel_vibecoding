using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>
    /// Extended diagnostic readback for geometry orientation, shading normals and
    /// field under-resolution. Never used by the production renderer.
    /// Triangle orientation and expected outward normals are computed on the GPU
    /// by CSDiagnoseGeometry / CSDiagnoseVertices from the actual mesh buffers.
    /// The CPU copy of the density field is used only for independent parity and
    /// fine-probe sampling checks.
    /// </summary>
    public sealed class MultiRegionGeometryResult
    {
        public string label;
        public string presetName;
        public int presetId;
        public string configId;
        public int scenarioId;
        public int totalVertices;
        public int cellVertices;
        public int faceVertices;
        public int splitVertices;
        public int totalTriangles;

        // Geometric orientation vs expected outward density gradient (GPU records).
        public int inwardTriangles;
        public int outwardTriangles;
        public int grazingTriangles;
        public float minDotGeoExpected = 1f;
        public float maxDotGeoExpected = -1f;
        public double sumDotGeoExpected;
        public double areaInward;
        public double areaTotal;
        public int dotGeoExpectedNegative;
        public int dotGeoExpectedBelowHalf;
        public int inwardWithFaceVertex;
        public int inwardCellOnly;
        public int geoShadeOppositeWithFaceVertex;
        public readonly int[] inwardByRegion = new int[MultiRegionTerrainRenderer.RegionCount];
        public readonly int[] shadingInwardByRegion = new int[MultiRegionTerrainRenderer.RegionCount];

        // Shading normals (interpolated vertex normals) vs expected outward.
        public int shadingInwardTriangles;
        public float minDotShadingExpected = 1f;
        public double sumDotShadingExpected;
        public int dotShadingExpectedNegative;
        public int dotShadingExpectedBelowHalf;

        // Geometric vs shading normal agreement.
        public int geoShadingOpposite;
        public int geoShadingBelowHalf;
        public int geoShadingBelowPointNine;
        public float minDotGeoShading = 1f;
        public double sumDotGeoShading;

        // Vertex normals vs incident emitted geometry (authoritative for shading).
        public int vertexNormalGeometryChecked;
        public int vertexNormalOppositeGeometry;
        public int vertexNormalBelowHalfGeometry;
        public float vertexNormalVsGeometryMinDot = 1f;
        public float vertexNormalVsGeometryMeanDot;

        // Vertex normals vs GPU analytic gradient at the same vertex position (informational).
        public int vertexNormalLengthErrors;
        public int vertexNormalMismatchVsAnalytic;
        public int vertexNormalNegativeVsAnalytic;
        public int vertexNormalMismatchCell;
        public int vertexNormalMismatchFace;
        public float minVertexNormalDot = 1f;
        public float maxVertexNormalAngleDeg;
        public int activeUnreferencedVertices;
        public string vertexNormalMismatchSamples = "";

        // Vertex-link connectivity (bow-tie / disconnected incident triangle fans).
        public int checkedVerticesLink;
        public int disconnectedVertexLinks;
        public int maxVertexLinkComponents = 1;
        public string vertexLinkSamples = "";

        // Shared-position normal consistency.
        public int sharedPositionGroups;
        public int sharedPositionMultiVertexGroups;
        public int sharedNormalMismatchGroups;
        public float maxSharedNormalAngleDeg;

        // CPU/GPU density parity audit at all cell corners.
        public int cornerSignMismatches;
        public int cornersChecked;
        public string cornerSignMismatchSamples = "";

        // Cell activity consistency and field under-resolution.
        public int signChangeCells;
        public int signChangeCellsInactive;
        public int activeBoundaryCellsWithUniformCorners;
        public int cellsProbed;
        public int probeMode;
        public int probePointsPerCell;
        public int missedFeatureCells;
        public int missedFeatureCellsLod0;
        public int missedFeatureCellsLod1;
        public int missedFeatureCellsLod2;
        public int missedSamples;
        public int probedInactiveCells;
        public int cellsSkippedFilterTransition;
        public readonly int[] missedFeatureCellsByRegion = new int[MultiRegionTerrainRenderer.RegionCount];
        public readonly int[] missedFeatureSamplesByRegion = new int[MultiRegionTerrainRenderer.RegionCount];
        public string probeSamples = "";

        // Checkerboard face resolver pairing check (canonical face vertices vs asymptotic decider).
        public int ambiguousFacesFound;
        public int ambiguousFacesNegCorner00;
        public int ambiguousFacesLegacyDecisionDiffersFromCorrect;
        public int ambiguousFaceVerticesMatchCorrectArcPairing;
        public int ambiguousFaceVerticesMatchSwappedArcPairing;
        public int ambiguousFaceVertexDistanceAmbiguous;
        public int ambiguousFaceVertexSlotsMissing;
        public float maxFaceArcPositionError = -1f;
        public string faceResolverSamples = "";

        // Suspicious triangles (any orientation/normal disagreement).
        public int suspiciousCount;
        public string suspiciousTriangles = "";
        public bool hasWorstTriangle;
        public Vector3 worstTriangleCentroid;
        public Vector3 worstTriangleExpectedNormal;
        public Vector3 worstTriangleShadingNormal;
        public float worstTriangleDotGeoExpected = 1f;
        public float worstTriangleDotGeoShading = 1f;

        public string ToReportText()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("GEOMETRY_DIAGNOSTICS: " + label);
            sb.AppendLine("PRESET: " + presetName + " (id=" + presetId + ")");
            sb.AppendLine("CONFIG: " + configId + " SCENARIO: " + scenarioId);
            sb.AppendLine("DIAGNOSTIC_PATH: GPU CSDiagnoseGeometry/CSDiagnoseVertices (expected normal = GPU DensityNormal at triangle centroid)");
            sb.AppendLine("VERTICES: total=" + totalVertices + " cell=" + cellVertices + " face=" + faceVertices + " split=" + splitVertices);
            sb.AppendLine("TRIANGLES: " + totalTriangles);
            sb.AppendLine("SEPARATE_COUNTERS: topology_failures=see_base_diagnostics geometry_failures=" + (inwardTriangles + geoShadingOpposite + shadingInwardTriangles) + " undersampling_missed_cells=" + missedFeatureCells);
            sb.AppendLine(string.Format(inv, "  geometry_orientation: inward_geo_vs_expected={0} shading_inward_vs_expected={1} geo_vs_shading_opposite={2}", inwardTriangles, shadingInwardTriangles, geoShadingOpposite));
            sb.AppendLine(string.Format(inv, "  inward_split: face_vertex_involved={0} cell_only={1} geoShadeOppositeWithFaceVertex={2}", inwardWithFaceVertex, inwardCellOnly, geoShadeOppositeWithFaceVertex));
            sb.AppendLine("INWARD_BY_REGION: " + FormatRegionCounts(inwardByRegion));
            sb.AppendLine("SHADING_INWARD_BY_REGION: " + FormatRegionCounts(shadingInwardByRegion));
            sb.AppendLine(string.Format(inv, "  shading_agreement: geo_vs_shading_below_0.9={0} below_0.5={1} opposite={2}", geoShadingBelowPointNine, geoShadingBelowHalf, geoShadingOpposite));
            sb.AppendLine(string.Format(inv, "  vertex_normals_vs_geometry: checked={0} min_dot={1:F5} mean_dot={2:F5} opposite={3} dot<0.5={4}", vertexNormalGeometryChecked, vertexNormalVsGeometryMinDot, vertexNormalVsGeometryMeanDot, vertexNormalOppositeGeometry, vertexNormalBelowHalfGeometry));
            sb.AppendLine(string.Format(inv, "  vertex_normals_vs_analytic_field: length_errors={0} mismatch(dot<0.99)={1} negative={2} min_dot={3:F5} max_angle_deg={4:F3}", vertexNormalLengthErrors, vertexNormalMismatchVsAnalytic, vertexNormalNegativeVsAnalytic, minVertexNormalDot, maxVertexNormalAngleDeg));
            sb.AppendLine(string.Format(inv, "  vertex_normal_mismatch_split: cell_slots={0} face_slots={1}", vertexNormalMismatchCell, vertexNormalMismatchFace));
            if (!string.IsNullOrEmpty(vertexNormalMismatchSamples)) sb.AppendLine("  vertex_normal_mismatch_samples: " + vertexNormalMismatchSamples);
            sb.AppendLine(string.Format(inv, "  shared_positions: groups={0} multi_vertex_groups={1} normal_mismatch_groups(>1deg)={2} max_normal_angle_deg={3:F3}", sharedPositionGroups, sharedPositionMultiVertexGroups, sharedNormalMismatchGroups, maxSharedNormalAngleDeg));
            sb.AppendLine(string.Format(inv, "  active_vertices: unreferenced={0}", activeUnreferencedVertices));
            sb.AppendLine(string.Format(inv, "  vertex_links: checked={0} disconnected_fans(bowtie)={1} max_components={2}", checkedVerticesLink, disconnectedVertexLinks, maxVertexLinkComponents));
            if (!string.IsNullOrEmpty(vertexLinkSamples)) sb.AppendLine("  vertex_link_samples: " + vertexLinkSamples);
            sb.AppendLine(string.Format(inv, "  cell_activity: sign_change_cells={0} sign_change_but_inactive={1} boundary_active_uniform_corners={2}", signChangeCells, signChangeCellsInactive, activeBoundaryCellsWithUniformCorners));
            sb.AppendLine(string.Format(inv, "  cpu_gpu_parity: corners_checked={0} corner_sign_mismatches={1}", cornersChecked, cornerSignMismatches));
            if (!string.IsNullOrEmpty(cornerSignMismatchSamples)) sb.AppendLine("  cpu_gpu_parity_samples: " + cornerSignMismatchSamples);
            sb.AppendLine(string.Format(inv, "ORIENTATION_METRICS: geo_vs_expected min={0:F5} mean={1:F5} max={2:F5} dot<0={3} dot<0.5={4} area_inward={5:F4} area_total={6:F4}", minDotGeoExpected, totalTriangles > 0 ? sumDotGeoExpected / totalTriangles : 0.0, maxDotGeoExpected, dotGeoExpectedNegative, dotGeoExpectedBelowHalf, areaInward, areaTotal));
            sb.AppendLine(string.Format(inv, "SHADING_METRICS: shading_vs_expected min={0:F5} mean={1:F5} dot<0={2} dot<0.5={3}", minDotShadingExpected, totalTriangles > 0 ? sumDotShadingExpected / totalTriangles : 0.0, dotShadingExpectedNegative, dotShadingExpectedBelowHalf));
            sb.AppendLine(string.Format(inv, "GEOSHADING_METRICS: geo_vs_shading min={0:F5} mean={1:F5} dot<0.9={2} dot<0.5={3} dot<0={4}", minDotGeoShading, totalTriangles > 0 ? sumDotGeoShading / totalTriangles : 0.0, geoShadingBelowPointNine, geoShadingBelowHalf, geoShadingOpposite));
            sb.AppendLine(string.Format(inv, "UNDERSAMPLING_PROBE: point_mode={0} points_per_cell={1} band=Chebyshev1_around_active_or_mixed probed_uniform_cells={2} cells_probed={3} skipped_filter_transition_cells={4} missed_feature_cells={5} (LOD0={6} LOD1={7} LOD2={8}) missed_interior_samples={9}",
                probeMode, probePointsPerCell, probedInactiveCells, cellsProbed, cellsSkippedFilterTransition, missedFeatureCells, missedFeatureCellsLod0, missedFeatureCellsLod1, missedFeatureCellsLod2, missedSamples));
            sb.AppendLine("FILTER_POLICY: non-Original presets keep bands with >= " + MultiRegionCollisionField.FilterMinSamplesPerWavelength.ToString("F1", inv) + " samples per lattice wavelength per region LOD; shared boundary nodes use coarsest adjacent LOD; Original preset unfiltered.");
            sb.AppendLine("MISSED_FEATURE_CELLS_BY_REGION: " + FormatRegionCounts(missedFeatureCellsByRegion));
            sb.AppendLine("MISSED_FEATURE_SAMPLES_BY_REGION: " + FormatRegionCounts(missedFeatureSamplesByRegion));
            if (!string.IsNullOrEmpty(probeSamples)) sb.AppendLine("PROBE_SAMPLES: " + probeSamples);
            sb.AppendLine(string.Format(inv, "FACE_RESOLVER_CHECK: ambiguous_faces={0} corner00_negative={1} legacy_decision_differs_from_correct={2} stored_pairing_correct={3} stored_pairing_swapped={4} stored_pairing_ambiguous={5} missing_face_vertex_slots={6} max_arc_position_error_vs_cpu_density={7:F6}",
                ambiguousFacesFound, ambiguousFacesNegCorner00, ambiguousFacesLegacyDecisionDiffersFromCorrect,
                ambiguousFaceVerticesMatchCorrectArcPairing, ambiguousFaceVerticesMatchSwappedArcPairing, ambiguousFaceVertexDistanceAmbiguous,
                ambiguousFaceVertexSlotsMissing, maxFaceArcPositionError));
            if (!string.IsNullOrEmpty(faceResolverSamples)) sb.AppendLine("FACE_RESOLVER_SAMPLES: " + faceResolverSamples);
            sb.AppendLine("SUSPICIOUS_TRIANGLES_COUNT: " + suspiciousCount);
            if (!string.IsNullOrEmpty(suspiciousTriangles))
            {
                sb.AppendLine("SUSPICIOUS_TRIANGLES_COLUMNS: triId vertexIds(region,lod,coord) positions geoNormal avgVertexNormal expectedOutward dGeoExpected dShadingExpected dGeoShading isFaceVertex area");
                sb.AppendLine(suspiciousTriangles);
            }
            return sb.ToString();
        }

        static string FormatRegionCounts(int[] counts)
        {
            var sb = new StringBuilder();
            for (int r = 0; r < counts.Length; r++)
            {
                if (r > 0) sb.Append(' ');
                sb.Append("R" + r + "=" + counts[r]);
            }
            return sb.ToString();
        }
    }

    public static class MultiRegionGeometryDiagnostics
    {
        static readonly Vector3[] InteriorOffsets19 =
        {
            new Vector3(0.5f,0f,0f), new Vector3(0.5f,1f,0f), new Vector3(0.5f,0f,1f), new Vector3(0.5f,1f,1f),
            new Vector3(0f,0.5f,0f), new Vector3(1f,0.5f,0f), new Vector3(0f,0.5f,1f), new Vector3(1f,0.5f,1f),
            new Vector3(0f,0f,0.5f), new Vector3(1f,0f,0.5f), new Vector3(0f,1f,0.5f), new Vector3(1f,1f,0.5f),
            new Vector3(0.5f,0.5f,0f), new Vector3(0.5f,0.5f,1f), new Vector3(0.5f,0f,0.5f), new Vector3(0.5f,1f,0.5f),
            new Vector3(0f,0.5f,0.5f), new Vector3(1f,0.5f,0.5f),
            new Vector3(0.5f,0.5f,0.5f)
        };

        static readonly Vector3[] InteriorOffsets7 =
        {
            new Vector3(0.5f,0.5f,0f), new Vector3(0.5f,0.5f,1f), new Vector3(0.5f,0f,0.5f), new Vector3(0.5f,1f,0.5f),
            new Vector3(0f,0.5f,0.5f), new Vector3(1f,0.5f,0.5f),
            new Vector3(0.5f,0.5f,0.5f)
        };

        static string F(float v) { return v.ToString("F5", CultureInfo.InvariantCulture); }

        static string FmtV(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);
        }

        static string FmtV5(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F5},{1:F5},{2:F5})", v.x, v.y, v.z);
        }

        public static MultiRegionGeometryResult Run(MultiRegionTerrainRenderer renderer, string label, int probeMode = 2)
        {
            if (renderer == null || !renderer.IsBuilt) throw new InvalidOperationException("Renderer is not built.");
            int scenarioId = renderer.Scenario;
            MultiRegionNoisePreset preset = MultiRegionNoisePresets.Get(renderer.NoisePreset);
            MultiRegionConfig config = renderer.CurrentConfiguration;
            int[] lods = MultiRegionConfigurations.CloneLods(renderer.RegionLods);
            int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;

            var res = new MultiRegionGeometryResult
            {
                label = label,
                presetName = preset.name,
                presetId = preset.id,
                configId = config.id,
                scenarioId = scenarioId,
                probeMode = probeMode
            };

            uint[] counters = new uint[4];
            renderer.CounterBuffer.GetData(counters);
            int indexCount = (int)Math.Min(counters[0], (uint)MultiRegionTerrainRenderer.IndexCapacity);
            int activeFaceCount = (int)Math.Min(counters[2], (uint)MultiRegionTerrainRenderer.FacePoolFaces);
            int activeFaceVertexSlots = activeFaceCount * 2;
            int splitBase = MultiRegionTerrainRenderer.TotalCellSlots + activeFaceVertexSlots;
            int maxSplitFit = MultiRegionTerrainRenderer.TotalVertexSlots - splitBase;
            int splitCount = (int)Math.Min(counters[3], (uint)Math.Min(MultiRegionTerrainRenderer.MaxSplitVertices, Math.Max(0, maxSplitFit)));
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
            int cornerCount = Math.Min(indexCount, MultiRegionTerrainRenderer.CornerNormalCapacity);
            Vector4[] cornerNormals = new Vector4[cornerCount];
            if (cornerCount > 0 && renderer.CornerNormalBuffer != null)
                renderer.CornerNormalBuffer.GetData(cornerNormals, 0, 0, cornerCount);

            // GPU-side orientation and normal diagnostics for the current buffers.
            renderer.DispatchGeometryDiagnostics();
            int triCount = indexCount / 3;
            int stride = MultiRegionTerrainRenderer.GeometryDiagnosticStrideFloat4;
            Vector4[] gpuTri = new Vector4[triCount * stride];
            if (triCount > 0) renderer.GeometryDiagnosticBuffer.GetData(gpuTri, 0, 0, triCount * stride);
            Vector4[] gpuVert = new Vector4[readSlots];
            renderer.VertexDiagnosticBuffer.GetData(gpuVert, 0, 0, readSlots);
            uint[] faceBase = new uint[MultiRegionTerrainRenderer.FaceCandidateCount];
            renderer.FaceBaseBuffer.GetData(faceBase);

            int[] vertexRegion = new int[readSlots];
            int[] vertexLod = new int[readSlots];
            int[] vertexI = new int[readSlots];
            int[] vertexJ = new int[readSlots];
            int[] vertexK = new int[readSlots];
            for (int i = 0; i < readSlots; i++)
            {
                vertexRegion[i] = -1; vertexLod[i] = -1; vertexI[i] = -1; vertexJ[i] = -1; vertexK[i] = -1;
            }

            int cellVertices = 0, faceVertices = 0;
            for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
            {
                int lod = lods[r];
                int nx = 32 >> lod, ny = 64 >> lod, nz = 32 >> lod;
                int baseSlot = r * kMax;
                int count = nx * ny * nz;
                for (int local = 0; local < count; local++)
                {
                    int slot = baseSlot + local;
                    if (positions[slot].w > 0.5f)
                    {
                        vertexRegion[slot] = r;
                        vertexLod[slot] = lod;
                        int i = local % nx;
                        int j = (local / nx) % ny;
                        int k = local / (nx * ny);
                        vertexI[slot] = i; vertexJ[slot] = j; vertexK[slot] = k;
                        cellVertices++;
                    }
                }
            }
            for (int f = 0; f < activeFaceCount; f++)
            {
                int fr = (int)(faceMeta[f] & 0xFFu);
                int flod = (int)((faceMeta[f] >> 8) & 0xFFu);
                if (fr < 0 || fr >= MultiRegionTerrainRenderer.RegionCount) continue;
                for (int b = 0; b < 2; b++)
                {
                    int slot = MultiRegionTerrainRenderer.TotalCellSlots + f * 2 + b;
                    if (slot >= readSlots) break;
                    if (positions[slot].w > 0.5f)
                    {
                        vertexRegion[slot] = fr;
                        vertexLod[slot] = flod;
                        faceVertices++;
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
                vertexLod[slot] = vertexLod[src];
                vertexI[slot] = vertexI[src];
                vertexJ[slot] = vertexJ[src];
                vertexK[slot] = vertexK[src];
                splitVertices++;
            }
            res.cellVertices = cellVertices;
            res.faceVertices = faceVertices;
            res.splitVertices = splitVertices;
            res.totalVertices = cellVertices + faceVertices + splitVertices;
            res.totalTriangles = triCount;

            bool[] referenced = new bool[readSlots];
            Vector3[] geometryNormalAccum = new Vector3[readSlots];
            var suspicious = new StringBuilder();
            var vnSamples = new StringBuilder();
            int vnSampleLimit = 16;

            for (int t = 0; t < triCount; t++)
            {
                int o = t * stride;
                Vector4 r0 = gpuTri[o + 0];
                Vector4 r1 = gpuTri[o + 1];
                Vector4 r2 = gpuTri[o + 2];
                Vector4 r3 = gpuTri[o + 3];
                Vector4 r4 = gpuTri[o + 4];
                Vector4 r5 = gpuTri[o + 5];
                Vector4 r6 = gpuTri[o + 6];
                Vector4 r7 = gpuTri[o + 7];
                Vector4 r8 = gpuTri[o + 8];
                Vector4 r9 = gpuTri[o + 9];
                uint a = (uint)r0.y, b = (uint)r0.z, c = (uint)r0.w;
                if (a >= (uint)readSlots || b >= (uint)readSlots || c >= (uint)readSlots) continue;
                referenced[a] = true; referenced[b] = true; referenced[c] = true;

                Vector3 pa = new Vector3(r1.x, r1.y, r1.z);
                Vector3 pb = new Vector3(r2.x, r2.y, r2.z);
                Vector3 pc = new Vector3(r3.x, r3.y, r3.z);
                Vector3 geo = new Vector3(r4.x, r4.y, r4.z);
                Vector3 vertexShading = new Vector3(r5.x, r5.y, r5.z);
                Vector3 shading = vertexShading;
                int cornerBase = t * 3;
                if (cornerBase + 2 < cornerNormals.Length)
                {
                    Vector3 c0 = new Vector3(cornerNormals[cornerBase].x, cornerNormals[cornerBase].y, cornerNormals[cornerBase].z);
                    Vector3 c1 = new Vector3(cornerNormals[cornerBase + 1].x, cornerNormals[cornerBase + 1].y, cornerNormals[cornerBase + 1].z);
                    Vector3 c2 = new Vector3(cornerNormals[cornerBase + 2].x, cornerNormals[cornerBase + 2].y, cornerNormals[cornerBase + 2].z);
                    Vector3 csum = c0 + c1 + c2;
                    if (csum.sqrMagnitude > 1e-12f) shading = csum.normalized;
                }
                Vector3 expected = new Vector3(r6.x, r6.y, r6.z);
                Vector3 centroid = (pa + pb + pc) / 3f;
                float area2 = r1.w;
                double area = 0.5 * area2;
                float dGeoExp = r2.w;
                float dShadeExp = Vector3.Dot(shading, expected);
                float dGeoShade = Vector3.Dot(geo, shading);
                if (area2 < 1e-12f) continue;
                Vector3 crossAcc = geo * area2;
                geometryNormalAccum[a] += crossAcc;
                geometryNormalAccum[b] += crossAcc;
                geometryNormalAccum[c] += crossAcc;

                res.areaTotal += area;
                res.sumDotGeoExpected += dGeoExp;
                res.sumDotShadingExpected += dShadeExp;
                res.sumDotGeoShading += dGeoShade;
                if (dGeoExp < res.minDotGeoExpected) res.minDotGeoExpected = dGeoExp;
                if (dGeoExp > res.maxDotGeoExpected) res.maxDotGeoExpected = dGeoExp;
                if (dShadeExp < res.minDotShadingExpected) res.minDotShadingExpected = dShadeExp;
                if (dGeoShade < res.minDotGeoShading) res.minDotGeoShading = dGeoShade;
                if (dGeoExp < 0f) res.dotGeoExpectedNegative++;
                if (dGeoExp < 0.5f) res.dotGeoExpectedBelowHalf++;
                if (dShadeExp < 0f) res.dotShadingExpectedNegative++;
                if (dShadeExp < 0.5f) res.dotShadingExpectedBelowHalf++;
                if (dGeoShade < 0.9f) res.geoShadingBelowPointNine++;
                if (dGeoShade < 0.5f) res.geoShadingBelowHalf++;
                if (dGeoShade < 0f) res.geoShadingOpposite++;

                bool involvesFaceVertex = r8.z > 0.5f || r8.w > 0.5f || r9.w > 0.5f;
                int pr = (int)r7.x;
                if (dGeoExp < -0.05f)
                {
                    res.inwardTriangles++; res.areaInward += area;
                    if (involvesFaceVertex) res.inwardWithFaceVertex++; else res.inwardCellOnly++;
                    if (pr >= 0 && pr < res.inwardByRegion.Length) res.inwardByRegion[pr]++;
                }
                else if (dGeoExp > 0.05f) res.outwardTriangles++;
                else res.grazingTriangles++;
                if (dShadeExp < 0f)
                {
                    res.shadingInwardTriangles++;
                    if (pr >= 0 && pr < res.shadingInwardByRegion.Length) res.shadingInwardByRegion[pr]++;
                }
                if (dGeoShade < 0f && involvesFaceVertex) res.geoShadeOppositeWithFaceVertex++;

                if (dGeoExp < 0f || dShadeExp < 0f || dGeoShade < 0f)
                {
                    res.suspiciousCount++;
                    if (!res.hasWorstTriangle || dGeoShade < res.worstTriangleDotGeoShading - 1e-6f ||
                        (Mathf.Abs(dGeoShade - res.worstTriangleDotGeoShading) <= 1e-6f && dGeoExp < res.worstTriangleDotGeoExpected))
                    {
                        res.hasWorstTriangle = true;
                        res.worstTriangleCentroid = centroid;
                        res.worstTriangleExpectedNormal = expected;
                        res.worstTriangleShadingNormal = shading;
                        res.worstTriangleDotGeoExpected = dGeoExp;
                        res.worstTriangleDotGeoShading = dGeoShade;
                    }
                    suspicious.Append("t" + t + " [" + SlotLabel(a, vertexRegion, vertexLod, vertexI, vertexJ, vertexK) + "," +
                        SlotLabel(b, vertexRegion, vertexLod, vertexI, vertexJ, vertexK) + "," +
                        SlotLabel(c, vertexRegion, vertexLod, vertexI, vertexJ, vertexK) + "] p=[" + FmtV(pa) + "," + FmtV(pb) + "," + FmtV(pc) + "] geo=" + FmtV5(geo) +
                        " shadingN=" + FmtV5(shading) + " expectedOut=" + FmtV5(expected) +
                        " dotGeoExpected=" + dGeoExp.ToString("F5", CultureInfo.InvariantCulture) +
                        " dotShadingExpected=" + dShadeExp.ToString("F5", CultureInfo.InvariantCulture) +
                        " dotGeoShading=" + dGeoShade.ToString("F5", CultureInfo.InvariantCulture) +
                        " isFaceVertex=" + (involvesFaceVertex ? "1" : "0") +
                        " area=" + area.ToString("F6", CultureInfo.InvariantCulture) + "\n");
                }
            }
            res.suspiciousTriangles = suspicious.ToString();

            // Vertex normals vs the incident emitted geometry (area-weighted).
            double geoDotSum = 0.0;
            for (int slot = 0; slot < readSlots; slot++)
            {
                if (vertexRegion[slot] < 0) continue;
                Vector3 acc = geometryNormalAccum[slot];
                if (acc.sqrMagnitude < 1e-20f) continue;
                Vector3 accN = acc.normalized;
                Vector3 sn = new Vector3(normals[slot].x, normals[slot].y, normals[slot].z);
                if (sn.sqrMagnitude < 1e-12f) continue;
                sn.Normalize();
                float dg = Mathf.Clamp(Vector3.Dot(sn, accN), -1f, 1f);
                res.vertexNormalGeometryChecked++;
                geoDotSum += dg;
                if (dg < res.vertexNormalVsGeometryMinDot) res.vertexNormalVsGeometryMinDot = dg;
                if (dg < 0f) res.vertexNormalOppositeGeometry++;
                if (dg < 0.5f) res.vertexNormalBelowHalfGeometry++;
            }
            res.vertexNormalVsGeometryMeanDot = res.vertexNormalGeometryChecked > 0 ? (float)(geoDotSum / res.vertexNormalGeometryChecked) : 0f;

            // Vertex normal checks against GPU analytic normals at the same vertex positions.
            var posMap = new Dictionary<long, int>();
            for (int slot = 0; slot < readSlots; slot++)
            {
                int r = vertexRegion[slot];
                if (r < 0) continue;
                Vector3 p = new Vector3(positions[slot].x, positions[slot].y, positions[slot].z);
                Vector3 n = new Vector3(normals[slot].x, normals[slot].y, normals[slot].z);
                float len = n.magnitude;
                if (Mathf.Abs(len - 1f) > 1e-3f) res.vertexNormalLengthErrors++;
                if (len > 1e-6f) n /= len;
                Vector3 analytic = new Vector3(gpuVert[slot].x, gpuVert[slot].y, gpuVert[slot].z);
                float d = gpuVert[slot].w;
                if (d < res.minVertexNormalDot) res.minVertexNormalDot = d;
                if (d < 0.99f)
                {
                    res.vertexNormalMismatchVsAnalytic++;
                    bool isFaceSlot = slot >= MultiRegionTerrainRenderer.TotalCellSlots;
                    if (isFaceSlot) res.vertexNormalMismatchFace++; else res.vertexNormalMismatchCell++;
                    if (vnSampleLimit > 0)
                    {
                        vnSampleLimit--;
                        vnSamples.Append("[slot=" + slot + " " + SlotLabel((uint)slot, vertexRegion, vertexLod, vertexI, vertexJ, vertexK) + " p=" + FmtV(p) +
                            " storedN=" + FmtV5(n) + " gpuAnalyticN=" + FmtV5(analytic) + " dot=" + d.ToString("F5", CultureInfo.InvariantCulture) + "] ");
                    }
                }
                if (d < 0f) res.vertexNormalNegativeVsAnalytic++;
                float ang = Mathf.Acos(Mathf.Clamp(d, -1f, 1f)) * Mathf.Rad2Deg;
                if (ang > res.maxVertexNormalAngleDeg) res.maxVertexNormalAngleDeg = ang;

                long qx = (long)Math.Round(p.x * 1000.0);
                long qy = (long)Math.Round(p.y * 1000.0);
                long qz = (long)Math.Round(p.z * 1000.0);
                long key = ((qx + 100000L) << 42) | ((qy + 100000L) << 21) | (qz + 100000L);
                int first;
                if (posMap.TryGetValue(key, out first))
                {
                    Vector3 fn = new Vector3(normals[first].x, normals[first].y, normals[first].z);
                    if (fn.sqrMagnitude > 1e-12f) fn.Normalize();
                    float dd = Mathf.Clamp(Vector3.Dot(fn, n), -1f, 1f);
                    float ang2 = Mathf.Acos(dd) * Mathf.Rad2Deg;
                    if (ang2 > res.maxSharedNormalAngleDeg) res.maxSharedNormalAngleDeg = ang2;
                    if (ang2 > 1f)
                    {
                        res.sharedNormalMismatchGroups++;
                        res.sharedPositionMultiVertexGroups++;
                    }
                }
                else
                {
                    posMap.Add(key, slot);
                    res.sharedPositionGroups++;
                }
            }
            for (int slot = 0; slot < readSlots; slot++)
            {
                if (vertexRegion[slot] >= 0 && !referenced[slot]) res.activeUnreferencedVertices++;
            }
            res.vertexNormalMismatchSamples = vnSamples.ToString();

            // Cell activity consistency, CPU/GPU parity audit and undersampling probe.
            var paritySamples = new StringBuilder();
            int paritySampleLimit = 12;
            Vector3[] offsets = probeMode >= 2 ? InteriorOffsets19 : (probeMode == 1 ? InteriorOffsets7 : null);
            res.probePointsPerCell = offsets != null ? offsets.Length : 0;
            var probeSamples = new StringBuilder();
            int probeSampleLimit = 60;
            for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
            {
                int lod = lods[r];
                int nx = 32 >> lod, ny = 64 >> lod, nz = 32 >> lod;
                float h = MultiRegionConfigurations.LodStep(lod);
                Vector3 origin = renderer.GetRegionOrigin(r);
                int baseSlot = r * kMax;
                int cellCount = nx * ny * nz;
                bool[] nearSurface = new bool[cellCount];
                for (int local = 0; local < cellCount; local++)
                {
                    int slot = baseSlot + local;
                    uint m = signMasks[slot];
                    bool mixed = m != 0u && m != 255u;
                    bool active = positions[slot].w > 0.5f;
                    nearSurface[local] = mixed || active;
                    if (mixed) res.signChangeCells++;
                    if (mixed && !active) res.signChangeCellsInactive++;
                    if (!mixed && active) res.activeBoundaryCellsWithUniformCorners++;
                }
                for (int k = 0; k < nz; k++)
                {
                    for (int j = 0; j < ny; j++)
                    {
                        for (int i = 0; i < nx; i++)
                        {
                            int local = i + nx * (j + ny * k);
                            int slot = baseSlot + local;
                            uint mask = signMasks[slot];
                            bool mixed = mask != 0u && mask != 255u;
                            bool active = positions[slot].w > 0.5f;
                            Vector3 cornerBase = origin + new Vector3(i * h, j * h, k * h);
                            // Targeted CPU/GPU parity audit: all mixed/active cells plus a
                            // deterministic 1/23 sample of uniform inactive cells.
                            bool auditCell = probeMode >= 2 && (mixed || active || ((local % 23) == 0));
                            if (auditCell)
                            {
                                for (int c = 0; c < 8; c++)
                                {
                                    Vector3 cp = cornerBase + new Vector3((c & 1) * h, ((c >> 1) & 1) * h, ((c >> 2) & 1) * h);
                                    int fl = MultiRegionCollisionField.FilterLodForNode(lods, cp, lod, preset.id);
                                    float cd = MultiRegionCollisionField.Density(scenarioId, cp, preset.id, fl);
                                    bool cpuNeg = cd < 0f;
                                    bool gpuNeg = ((mask >> c) & 1u) != 0u;
                                    res.cornersChecked++;
                                    if (cpuNeg != gpuNeg)
                                    {
                                        res.cornerSignMismatches++;
                                        if (paritySampleLimit > 0)
                                        {
                                            paritySampleLimit--;
                                            paritySamples.Append("[r" + r + " L" + lod + " cell=" + i + "," + j + "," + k + " corner=" + c + " filterLod=" + fl + " cpuD=" + cd.ToString("F5", CultureInfo.InvariantCulture) + " gpuNeg=" + (gpuNeg ? "1" : "0") + " p=" + FmtV(cp) + "] ");
                                        }
                                    }
                                }
                            }
                            if (offsets == null || mixed) continue;
                            // Surface-band probe: uniform cells within Chebyshev distance 1 of an active or mixed cell.
                            bool inBand = false;
                            for (int dk = -1; dk <= 1 && !inBand; dk++)
                            {
                                int kk = k + dk; if (kk < 0 || kk >= nz) continue;
                                for (int dj = -1; dj <= 1 && !inBand; dj++)
                                {
                                    int jj = j + dj; if (jj < 0 || jj >= ny) continue;
                                    for (int di = -1; di <= 1; di++)
                                    {
                                        int ii = i + di; if (ii < 0 || ii >= nx) continue;
                                        if (nearSurface[ii + nx * (jj + ny * kk)]) { inBand = true; break; }
                                    }
                                }
                            }
                            if (!inBand) continue;
                            res.probedInactiveCells++;
                            int cellFilterLod = -1;
                            bool mixedFilter = false;
                            for (int c = 0; c < 8; c++)
                            {
                                Vector3 cp = cornerBase + new Vector3((c & 1) * h, ((c >> 1) & 1) * h, ((c >> 2) & 1) * h);
                                int fl = MultiRegionCollisionField.FilterLodForNode(lods, cp, lod, preset.id);
                                if (cellFilterLod < 0) cellFilterLod = fl;
                                else if (fl != cellFilterLod) mixedFilter = true;
                            }
                            if (mixedFilter) { res.cellsSkippedFilterTransition++; continue; }
                            if (cellFilterLod < 0) cellFilterLod = lod;
                            res.cellsProbed++;
                            bool cornerNeg = (mask == 255u);
                            bool missedCell = false;
                            for (int o = 0; o < offsets.Length && o < res.probePointsPerCell; o++)
                            {
                                Vector3 q = cornerBase + new Vector3(offsets[o].x * h, offsets[o].y * h, offsets[o].z * h);
                                float d = MultiRegionCollisionField.Density(scenarioId, q, preset.id, cellFilterLod);
                                bool neg = d < 0f;
                                if (neg != cornerNeg)
                                {
                                    res.missedSamples++;
                                    res.missedFeatureSamplesByRegion[r]++;
                                    if (!missedCell)
                                    {
                                        missedCell = true;
                                        res.missedFeatureCells++;
                                        if (lod == 0) res.missedFeatureCellsLod0++;
                                        else if (lod == 1) res.missedFeatureCellsLod1++;
                                        else res.missedFeatureCellsLod2++;
                                        res.missedFeatureCellsByRegion[r]++;
                                        if (probeSamples.Length < 4000 && probeSampleLimit > 0)
                                        {
                                            probeSampleLimit--;
                                            probeSamples.Append("[r" + r + " L" + lod + " cell=" + i + "," + j + "," + k + " cornerSign=" + (cornerNeg ? "-" : "+") +
                                                " offset=" + FmtV(offsets[o]) + " d=" + F(d) + " p=" + FmtV(q) + "] ");
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            res.probeSamples = probeSamples.ToString();
            res.cornerSignMismatchSamples = paritySamples.ToString();

            if (probeMode >= 0) CheckFaceResolver(renderer, res, signMasks, faceBase, positions, lods, activeFaceCount, scenarioId, preset.id);
            CheckVertexLinks(res, gpuTri, triCount, stride, vertexRegion, readSlots);
            return res;
        }

        static void CheckVertexLinks(MultiRegionGeometryResult res, Vector4[] gpuTri, int triCount, int stride, int[] vertexRegion, int readSlots)
        {
            var incident = new Dictionary<int, List<int>>();
            int[] triV = new int[triCount * 3];
            for (int t = 0; t < triCount; t++)
            {
                int o = t * stride;
                int a = (int)gpuTri[o + 0].y, b = (int)gpuTri[o + 0].z, c = (int)gpuTri[o + 0].w;
                if (a < 0 || b < 0 || c < 0 || a >= readSlots || b >= readSlots || c >= readSlots) continue;
                triV[t * 3] = a; triV[t * 3 + 1] = b; triV[t * 3 + 2] = c;
                AddIncident(incident, a, t); AddIncident(incident, b, t); AddIncident(incident, c, t);
            }
            var samples = new StringBuilder();
            int sampleLimit = 12;
            var parent = new int[64];
            var neighborFirst = new Dictionary<int, int>();
            foreach (var kv in incident)
            {
                int v = kv.Key;
                var tris = kv.Value;
                if (tris.Count < 2) continue;
                res.checkedVerticesLink++;
                int n = tris.Count;
                if (n > parent.Length) parent = new int[n * 2];
                for (int q = 0; q < n; q++) parent[q] = q;
                neighborFirst.Clear();
                for (int q = 0; q < n; q++)
                {
                    int t = tris[q];
                    int a = triV[t * 3], b = triV[t * 3 + 1], c = triV[t * 3 + 2];
                    int u0, u1;
                    if (a == v) { u0 = b; u1 = c; }
                    else if (b == v) { u0 = a; u1 = c; }
                    else { u0 = a; u1 = b; }
                    int other;
                    if (neighborFirst.TryGetValue(u0, out other)) Union(parent, q, other); else neighborFirst[u0] = q;
                    if (neighborFirst.TryGetValue(u1, out other)) Union(parent, q, other); else neighborFirst[u1] = q;
                }
                int comps = 0;
                for (int q = 0; q < n; q++) if (Find(parent, q) == q) comps++;
                if (comps > res.maxVertexLinkComponents) res.maxVertexLinkComponents = comps;
                if (comps > 1)
                {
                    res.disconnectedVertexLinks++;
                    if (sampleLimit > 0)
                    {
                        sampleLimit--;
                        samples.Append("[slot=" + v + " region=" + vertexRegion[v] + " incidentTris=" + n + " linkComponents=" + comps + "] ");
                    }
                }
            }
            res.vertexLinkSamples = samples.ToString();
        }

        static void AddIncident(Dictionary<int, List<int>> map, int v, int t)
        {
            List<int> list;
            if (!map.TryGetValue(v, out list)) { list = new List<int>(); map[v] = list; }
            list.Add(t);
        }

        static int Find(int[] parent, int x)
        {
            while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
            return x;
        }

        static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra != rb) parent[rb] = ra;
        }

        static void CheckFaceResolver(MultiRegionTerrainRenderer renderer, MultiRegionGeometryResult res, uint[] signMasks,
            uint[] faceBase, Vector4[] positions, int[] lods, int activeFaceCount, int scenarioId, int presetId)
        {
            int[] faceResLods = lods;
            RunFaceResolverCheck(renderer, res, signMasks, faceBase, positions, faceResLods, activeFaceCount, scenarioId, presetId);
        }

        static void RunFaceResolverCheck(MultiRegionTerrainRenderer renderer, MultiRegionGeometryResult res, uint[] signMasks,
            uint[] faceBase, Vector4[] positions, int[] lods, int activeFaceCount, int scenarioId, int presetId)
        {
            const int NCELLS = MultiRegionTerrainRenderer.TotalCellSlots;
            int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;
            var samples = new StringBuilder();
            int sampleLimit = 12;
            for (int id = 0; id < MultiRegionTerrainRenderer.FaceCandidateCount; id++)
            {
                int ownerSlot = id / 3;
                int axis = id % 3;
                int r = ownerSlot / kMax;
                int local = ownerSlot % kMax;
                int lod = lods[r];
                int nx = 32 >> lod, ny = 64 >> lod, nz = 32 >> lod;
                if (local >= nx * ny * nz) continue;
                int i = local % nx;
                int j = (local / nx) % ny;
                int k = local / (nx * ny);
                int rx = MultiRegionConfigurations.RegionRx(r);
                int rz = MultiRegionConfigurations.RegionRz(r);
                bool hasAdjacent = false;
                if (axis == 0)
                {
                    if (i + 1 < nx) hasAdjacent = true;
                    else if (rx < 2 && lods[MultiRegionConfigurations.RegionIndex(rx + 1, rz)] == lod) hasAdjacent = true;
                }
                else if (axis == 1)
                {
                    if (j + 1 < ny) hasAdjacent = true;
                }
                else
                {
                    if (k + 1 < nz) hasAdjacent = true;
                    else if (rz < 2 && lods[MultiRegionConfigurations.RegionIndex(rx, rz + 1)] == lod) hasAdjacent = true;
                }
                if (!hasAdjacent) continue;
                uint mask = signMasks[ownerSlot];
                int c00, c10, c11, c01;
                if (axis == 0) { c00 = 1; c10 = 3; c11 = 7; c01 = 5; }
                else if (axis == 1) { c00 = 2; c10 = 3; c11 = 7; c01 = 6; }
                else { c00 = 4; c10 = 5; c11 = 7; c01 = 6; }
                uint s00 = (mask >> c00) & 1u, s10 = (mask >> c10) & 1u, s11 = (mask >> c11) & 1u, s01 = (mask >> c01) & 1u;
                if (!(s00 != s10 && s10 != s11 && s11 != s01 && s01 != s00)) continue;

                res.ambiguousFacesFound++;
                float h = MultiRegionConfigurations.LodStep(lod);
                Vector3 cellBase = renderer.GetRegionOrigin(r) + new Vector3(i * h, j * h, k * h);
                Vector3 p00, p10, p11, p01;
                if (axis == 0)
                {
                    float x = cellBase.x + h;
                    p00 = new Vector3(x, cellBase.y, cellBase.z);
                    p10 = new Vector3(x, cellBase.y + h, cellBase.z);
                    p11 = new Vector3(x, cellBase.y + h, cellBase.z + h);
                    p01 = new Vector3(x, cellBase.y, cellBase.z + h);
                }
                else if (axis == 1)
                {
                    float y = cellBase.y + h;
                    p00 = new Vector3(cellBase.x, y, cellBase.z);
                    p10 = new Vector3(cellBase.x + h, y, cellBase.z);
                    p11 = new Vector3(cellBase.x + h, y, cellBase.z + h);
                    p01 = new Vector3(cellBase.x, y, cellBase.z + h);
                }
                else
                {
                    float z = cellBase.z + h;
                    p00 = new Vector3(cellBase.x, cellBase.y, z);
                    p10 = new Vector3(cellBase.x + h, cellBase.y, z);
                    p11 = new Vector3(cellBase.x + h, cellBase.y + h, z);
                    p01 = new Vector3(cellBase.x, cellBase.y + h, z);
                }
                float d00 = AlignSign(MultiRegionCollisionField.Density(scenarioId, p00, presetId, MultiRegionCollisionField.FilterLodForNode(lods, p00, lod, presetId)), s00);
                float d10 = AlignSign(MultiRegionCollisionField.Density(scenarioId, p10, presetId, MultiRegionCollisionField.FilterLodForNode(lods, p10, lod, presetId)), s10);
                float d11 = AlignSign(MultiRegionCollisionField.Density(scenarioId, p11, presetId, MultiRegionCollisionField.FilterLodForNode(lods, p11, lod, presetId)), s11);
                float d01 = AlignSign(MultiRegionCollisionField.Density(scenarioId, p01, presetId, MultiRegionCollisionField.FilterLodForNode(lods, p01, lod, presetId)), s01);
                if (s00 == 1u) res.ambiguousFacesNegCorner00++;
                float denom = d00 + d11 - d10 - d01;
                float numer = d00 * d11 - d10 * d01;
                bool correctP1, legacyP1;
                if (Mathf.Abs(denom) > 1e-12f && Mathf.Abs(numer) > 1e-12f)
                {
                    float fstar = numer / denom;
                    correctP1 = fstar * d00 < 0f;
                    legacyP1 = fstar < 0f;
                }
                else
                {
                    int gx = rx * nx + i;
                    int gz = rz * nz + k;
                    bool parity = (((gx + j + gz + axis) & 1) != 0);
                    correctP1 = parity;
                    legacyP1 = parity;
                }
                if (correctP1 != legacyP1) res.ambiguousFacesLegacyDecisionDiffersFromCorrect++;

                uint fb = faceBase[id];
                if (fb == 0u)
                {
                    res.ambiguousFaceVertexSlotsMissing++;
                    continue;
                }
                bool actualP1 = (fb & 0x80000000u) != 0u;
                int slotBase = (int)(fb & 0x7FFFFFFFu);
                if (slotBase < NCELLS || slotBase + 1 >= positions.Length)
                {
                    res.ambiguousFaceVertexSlotsMissing++;
                    continue;
                }
                if (actualP1 == correctP1)
                {
                    res.ambiguousFaceVerticesMatchCorrectArcPairing++;
                }
                else if (actualP1 == legacyP1)
                {
                    res.ambiguousFaceVerticesMatchSwappedArcPairing++;
                }
                else
                {
                    res.ambiguousFaceVertexDistanceAmbiguous++;
                }

                Vector3 q0 = FaceCrossPoint(p00, p10, d00, d10);
                Vector3 q1 = FaceCrossPoint(p10, p11, d10, d11);
                Vector3 q2 = FaceCrossPoint(p11, p01, d11, d01);
                Vector3 q3 = FaceCrossPoint(p01, p00, d01, d00);
                Vector3 arc0 = 0.5f * (q3 + q0); // cuts off p00
                Vector3 arc1 = 0.5f * (q0 + q1); // cuts off p10
                Vector3 arc2 = 0.5f * (q1 + q2); // cuts off p11
                Vector3 arc3 = 0.5f * (q2 + q3); // cuts off p01
                Vector3 actualArc0 = actualP1 ? arc2 : arc1;
                Vector3 actualArc1 = actualP1 ? arc0 : arc3;
                Vector3 stored0 = new Vector3(positions[slotBase].x, positions[slotBase].y, positions[slotBase].z);
                Vector3 stored1 = new Vector3(positions[slotBase + 1].x, positions[slotBase + 1].y, positions[slotBase + 1].z);
                float errAsIs = Vector3.Distance(stored0, actualArc0) + Vector3.Distance(stored1, actualArc1);
                float errSwap = Vector3.Distance(stored0, actualArc1) + Vector3.Distance(stored1, actualArc0);
                float arcErr = Mathf.Min(errAsIs, errSwap);
                if (arcErr > res.maxFaceArcPositionError) res.maxFaceArcPositionError = arcErr;

                if (sampleLimit > 0 && actualP1 != correctP1)
                {
                    sampleLimit--;
                    samples.Append("[faceSlot=" + slotBase + " r" + r + " L" + lod + " cell=" + i + "," + j + "," + k + " axis=" + axis +
                        " signs=" + (s00 == 1 ? "-" : "+") + (s10 == 1 ? "-" : "+") + (s11 == 1 ? "-" : "+") + (s01 == 1 ? "-" : "+") +
                        " d=" + F(d00) + "," + F(d10) + "," + F(d11) + "," + F(d01) +
                        " actualP1=" + (actualP1 ? "1" : "0") + " correctP1=" + (correctP1 ? "1" : "0") + " legacyP1=" + (legacyP1 ? "1" : "0") +
                        " stored=" + FmtV(stored0) + "/" + FmtV(stored1) + " correctArc=" + FmtV(correctP1 ? arc2 : arc1) + "/" + FmtV(correctP1 ? arc0 : arc3) + "] ");
                }
            }
            res.faceResolverSamples = samples.ToString();
        }

        static float AlignSign(float d, uint signBit)
        {
            bool gpuNeg = signBit == 1u;
            bool cpuNeg = d < 0f;
            if (gpuNeg == cpuNeg) return d;
            float mag = Mathf.Max(Mathf.Abs(d), 1e-6f);
            return gpuNeg ? -mag : mag;
        }

        static Vector3 FaceCrossPoint(Vector3 a, Vector3 b, float da, float db)
        {
            if ((da < 0f) == (db < 0f)) return 0.5f * (a + b);
            float t = Mathf.Clamp01(da / (da - db));
            return Vector3.Lerp(a, b, t);
        }

        static string SlotLabel(uint slot, int[] vr, int[] vl, int[] vi, int[] vj, int[] vk)
        {
            if (slot >= (uint)MultiRegionTerrainRenderer.TotalCellSlots)
                return "F" + (slot - (uint)MultiRegionTerrainRenderer.TotalCellSlots) + "(r" + vr[slot] + ",L" + vl[slot] + ")";
            return "(r" + vr[slot] + ",L" + vl[slot] + ":" + vi[slot] + "," + vj[slot] + "," + vk[slot] + ")";
        }
    }
}
