using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace VoxelTerrainDelivery.MultiRegion.Tests
{
    /// <summary>
    /// Phase C validation: read-only export of the post-fix GPU buffers for
    /// all 15 combinations and GPU diagnostics. Writes only under PhaseC.
    /// </summary>
    public sealed class PhaseCGeometryTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };
        static readonly string[] ConfigLetters = { "A", "B", "C", "D", "E" };

        static string PhaseRoot
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "GeometryFix", "PhaseC")); }
        }

        static string DataDir
        {
            get { string d = Path.Combine(PhaseRoot, "Data", "after"); Directory.CreateDirectory(d); return d; }
        }

        static string DiagDir
        {
            get { string d = Path.Combine(PhaseRoot, "Diagnostics", "after"); Directory.CreateDirectory(d); return d; }
        }

        static string CaptureDir
        {
            get { string d = Path.Combine(PhaseRoot, "Captures"); Directory.CreateDirectory(d); return d; }
        }

        static IEnumerator WaitFrames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        static Vector4[] ReadCornerNormals(MultiRegionTerrainRenderer renderer, out int count, out int badNormals)
        {
            uint[] counters = new uint[4];
            renderer.CounterBuffer.GetData(counters);
            int indexCount = (int)Math.Min(counters[0], (uint)MultiRegionTerrainRenderer.IndexCapacity);
            int read = Math.Min(indexCount, MultiRegionTerrainRenderer.CornerNormalCapacity);
            var cornerNormals = new Vector4[read];
            if (read > 0) renderer.CornerNormalBuffer.GetData(cornerNormals, 0, 0, read);
            badNormals = 0;
            for (int i = 0; i < read; i++)
            {
                float len = cornerNormals[i].magnitude;
                if (float.IsNaN(len) || float.IsInfinity(len) || Math.Abs(len - 1f) > 0.01f) badNormals++;
            }
            count = read;
            return cornerNormals;
        }

        static string HashCornerNormals(Vector4[] cornerNormals)
        {
            int read = cornerNormals.Length;
            float[] flat = new float[read * 4];
            for (int i = 0; i < read; i++)
            {
                flat[i * 4] = cornerNormals[i].x;
                flat[i * 4 + 1] = cornerNormals[i].y;
                flat[i * 4 + 2] = cornerNormals[i].z;
                flat[i * 4 + 3] = cornerNormals[i].w;
            }
            byte[] bytes = new byte[read * 16];
            if (read > 0) Buffer.BlockCopy(flat, 0, bytes, 0, bytes.Length);
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static void SetCamera(Camera cam, Vector3 pos, Vector3 lookAt, float fov)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);
            cam.fieldOfView = fov;
        }

        static void CapturePng(RenderTexture source, string path, out float nonBg, out int brightPixels)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false, false);
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Color32[] pixels = texture.GetPixels32();
            Color32 bg = pixels[(source.height - 1) * source.width];
            int nonBgCount = 0;
            brightPixels = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (Math.Abs(p.r - bg.r) > 10 || Math.Abs(p.g - bg.g) > 10 || Math.Abs(p.b - bg.b) > 10) nonBgCount++;
                if (p.b > 100 && p.b >= p.r) brightPixels++;
            }
            nonBg = pixels.Length > 0 ? (float)nonBgCount / pixels.Length : 0f;
            UnityEngine.Object.Destroy(texture);
        }

        static IEnumerator CaptureSite(MultiRegionTerrainRenderer renderer, Camera cam, RenderTexture target, StringBuilder log,
            string tag, int preset, int config, Vector3 siteTarget, Vector3 camPos, float fov)
        {
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, config));
            Assert.IsTrue(renderer.SetNoisePreset(preset));
            for (int mode = 0; mode < 2; mode++)
            {
                renderer.SetRegionBoundaries(false);
                renderer.SetRenderMode(mode == 0 ? MultiRegionRenderMode.Shaded : MultiRegionRenderMode.Wireframe);
                SetCamera(cam, camPos, siteTarget, fov);
                yield return WaitFrames(8);
                string name = "phase_c_" + tag + "_" + (mode == 0 ? "shaded" : "wireframe") + ".png";
                float nonBg; int bright;
                CapturePng(target, Path.Combine(CaptureDir, name), out nonBg, out bright);
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5} ({6:F3},{7:F3},{8:F3}) ({9:F3},{10:F3},{11:F3}) {12:F1} {13:F4} {14}",
                    name, MultiRegionNoisePresets.All[preset].name, MultiRegionConfigurations.All[config].id, tag,
                    mode == 0 ? "Shaded" : "Wireframe", "site", camPos.x, camPos.y, camPos.z, siteTarget.x, siteTarget.y, siteTarget.z,
                    fov, nonBg, bright));
            }
        }

        static string V(Vector4 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}", v.x, v.y, v.z, v.w);
        }

        static void ReadSlotMetadata(int slot, int[] lods, uint[] faceMeta, int activeFaceCount, int splitBase, uint[] splitMeta,
            out int region, out int lod, out int i, out int j, out int k)
        {
            int src = slot;
            if (slot >= splitBase)
            {
                src = (int)(splitMeta[slot - splitBase] & 0x00FFFFFFu);
            }
            int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;
            if (src < MultiRegionTerrainRenderer.TotalCellSlots)
            {
                region = src / kMax;
                lod = lods[region];
                int local = src % kMax;
                int nx = 32 >> lod, ny = 64 >> lod;
                i = local % nx;
                j = (local / nx) % ny;
                k = local / (nx * ny);
            }
            else
            {
                int f = (src - MultiRegionTerrainRenderer.TotalCellSlots) / 2;
                region = f >= 0 && f < activeFaceCount ? (int)(faceMeta[f] & 0xFFu) : -1;
                lod = f >= 0 && f < activeFaceCount ? (int)((faceMeta[f] >> 8) & 0xFFu) : -1;
                i = -1; j = -1; k = -1;
            }
        }

        [Timeout(3600000)]
        [UnityTest]
        public IEnumerator ExportPhaseCBuffersAndDiagnostics()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Assert.IsNotNull(renderer, "Renderer missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Renderer did not build.");
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            if (controller != null) { controller.useManualInput = true; controller.cursorLockOnStart = false; }
            yield return null;
            yield return null;

            var summary = new StringBuilder();
            summary.AppendLine("PHASE_C_EXPORT preset config combo totalVertices cellVertices faceVertices splitVertices ambiguousFaces totalTriangles nonManifoldEdges internalBoundaryEdges invalidIndices inactiveVertexRefs degenerateTriangles duplicateTriangles inconsistentWinding sharedVertexMismatch sharedPositionMismatch unmatchedTriangles unmatchedOpen overflow facePoolOverflow deterministic disconnectedVertexLinks maxVertexLinkComponents activeUnreferencedVertices inwardTriangles shadingInwardTriangles geoShadingOpposite geoShadingBelowHalf geoShadingBelowPointNine minDotGeoShading sumDotGeoShading geoNormalNegative combinedHash positionHash normalHash indexHash counterHash");
            var log = new StringBuilder();
            for (int p = 0; p < 3; p++)
            {
                for (int ci = 0; ci < 5; ci++)
                {
                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
                    yield return null;
                    yield return null;

                    MultiRegionDiagnosticResult first = MultiRegionDiagnostics.Run(renderer);
                    int cornerCount1, badCorner1, cornerCount2, badCorner2;
                    Vector4[] corner1 = ReadCornerNormals(renderer, out cornerCount1, out badCorner1);
                    string cornerHash1 = HashCornerNormals(corner1);
                    renderer.Rebuild();
                    yield return null;
                    yield return null;
                    MultiRegionDiagnosticResult second = MultiRegionDiagnostics.Run(renderer);
                    Vector4[] corner2 = ReadCornerNormals(renderer, out cornerCount2, out badCorner2);
                    string cornerHash2 = HashCornerNormals(corner2);
                    int cornerDiff = 0;
                    string cornerFirstDiff = "none";
                    int cmpCount = Math.Min(corner1.Length, corner2.Length);
                    for (int ki = 0; ki < cmpCount; ki++)
                    {
                        if (corner1[ki] != corner2[ki])
                        {
                            if (cornerDiff == 0) cornerFirstDiff = "i=" + ki + " c1=" + corner1[ki].ToString("F6") + " c2=" + corner2[ki].ToString("F6");
                            cornerDiff++;
                        }
                    }
                    bool deterministic = first.combinedHash == second.combinedHash;
                    bool cornerDeterministic = cornerHash1 == cornerHash2 && cornerCount1 == cornerCount2 && badCorner1 == 0 && badCorner2 == 0 && cornerDiff == 0;

                    string tag = PresetShort[p] + "_" + ConfigLetters[ci];
                    string report = first.ToReportText();
                    report += "\nDETERMINISM_SECOND_HASH: " + second.combinedHash + "\n";
                    report += "DETERMINISTIC: " + (deterministic ? "YES" : "NO") + "\n";
                    File.WriteAllText(Path.Combine(DiagDir, "diagnostics_" + tag + ".txt"), report);

                    MultiRegionGeometryResult geo = MultiRegionGeometryDiagnostics.Run(renderer, tag, -1);
                    File.WriteAllText(Path.Combine(DiagDir, "geometry_" + tag + ".txt"), geo.ToReportText());

                    summary.AppendLine("PHASE_C_EXPORT " + tag + " " + ConfigLetters[ci] + " " + tag +
                        " totalVertices=" + first.totalVertices + " cellVertices=" + first.cellVertices + " faceVertices=" + first.faceVertices + " splitVertices=" + first.splitVertices +
                        " ambiguousFaces=" + first.ambiguousFaces + " totalTriangles=" + first.totalTriangles + " nonManifoldEdges=" + first.nonManifoldEdges +
                        " internalBoundaryEdges=" + first.internalBoundaryEdges + " invalidIndices=" + first.invalidIndices +
                        " inactiveVertexRefs=" + first.inactiveVertexRefs + " degenerateTriangles=" + first.degenerateTriangles +
                        " duplicateTriangles=" + first.duplicateTriangles + " inconsistentWindingEdges=" + first.inconsistentWindingEdges +
                        " sharedBoundaryVertexMismatches=" + first.sharedBoundaryVertexMismatches + " sharedBoundaryPositionMismatches=" + first.sharedBoundaryPositionMismatches +
                        " unmatchedBoundaryTriangles=" + first.unmatchedBoundaryTriangles + " unmatchedInternalOpenEdges=" + first.unmatchedInternalOpenEdges +
                        " overflow=" + (first.overflow ? "YES" : "NO") + " facePoolOverflow=" + (first.facePoolOverflow ? "YES" : "NO") +
                        " deterministic=" + (deterministic ? "YES" : "NO") + " cornerNormalDeterministic=" + (cornerDeterministic ? "YES" : "NO") +
                        " cornerNormalHash=" + cornerHash1 + " cornerNormalCount=" + cornerCount1 + " cornerNormalBadLength=" + badCorner1 +
                        " cornerNormalDiff=" + cornerDiff + " cornerNormalFirstDiff=" + cornerFirstDiff.Replace(' ', '_') +
                        " disconnectedVertexLinks=" + geo.disconnectedVertexLinks + " maxVertexLinkComponents=" + geo.maxVertexLinkComponents +
                        " activeUnreferencedVertices=" + geo.activeUnreferencedVertices +
                        " inwardTriangles=" + geo.inwardTriangles + " shadingInwardTriangles=" + geo.shadingInwardTriangles +
                        " geoShadingOpposite=" + geo.geoShadingOpposite + " geoShadingBelowHalf=" + geo.geoShadingBelowHalf +
                        " geoShadingBelowPointNine=" + geo.geoShadingBelowPointNine +
                        " minDotGeoShading=" + geo.minDotGeoShading.ToString("R", CultureInfo.InvariantCulture) +
                        " sumDotGeoShading=" + geo.sumDotGeoShading.ToString("R", CultureInfo.InvariantCulture) +
                        " geoNormalNegative=" + geo.vertexNormalOppositeGeometry +
                        " combinedHash=" + first.combinedHash + " positionHash=" + first.positionHash + " normalHash=" + first.normalHash +
                        " indexHash=" + first.indexHash + " counterHash=" + first.counterHash);

                    Assert.IsFalse(first.overflow, "Index/split overflow " + tag);
                    Assert.IsFalse(first.facePoolOverflow, "Face pool overflow " + tag);
                    Assert.AreEqual(0, first.invalidIndices, "Invalid indices " + tag);
                    Assert.AreEqual(0, first.inactiveVertexRefs, "Inactive vertex refs " + tag);
                    Assert.AreEqual(0, first.degenerateTriangles, "Degenerate triangles " + tag);
                    Assert.AreEqual(0, first.duplicateTriangles, "Duplicate triangles " + tag);
                    Assert.AreEqual(0, first.inconsistentWindingEdges, "Inconsistent winding " + tag);
                    Assert.AreEqual(0, first.nonManifoldEdges, "Non-manifold edges " + tag);
                    Assert.AreEqual(0, first.internalBoundaryEdges, "Internal boundary edges " + tag);
                    Assert.AreEqual(0, first.unmatchedInternalOpenEdges, "Unmatched internal open edges " + tag);
                    Assert.AreEqual(0, geo.disconnectedVertexLinks, "Disconnected vertex links " + tag);
                    Assert.LessOrEqual(geo.maxVertexLinkComponents, 1, "Vertex link components " + tag);
                    Assert.AreEqual(0, geo.vertexNormalOppositeGeometry, "Shading normal opposite local geometry " + tag);
                    Assert.IsTrue(deterministic, "Non-deterministic output " + tag);
                    Assert.IsTrue(cornerDeterministic, "Non-deterministic or invalid corner normals " + tag + " bad1=" + badCorner1 + " bad2=" + badCorner2 + " count1=" + cornerCount1 + " count2=" + cornerCount2 + " diff=" + cornerDiff + " first=" + cornerFirstDiff + " hash1=" + cornerHash1 + " hash2=" + cornerHash2);

                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
                    yield return null;
                    uint[] counters = new uint[4];
                    renderer.CounterBuffer.GetData(counters);
                    int indexCount = (int)Math.Min(counters[0], (uint)MultiRegionTerrainRenderer.IndexCapacity);
                    int activeFaceCount = (int)Math.Min(counters[2], (uint)MultiRegionTerrainRenderer.FacePoolFaces);
                    int splitBase = MultiRegionTerrainRenderer.TotalCellSlots + activeFaceCount * 2;
                    int maxSplitFit = MultiRegionTerrainRenderer.TotalVertexSlots - splitBase;
                    int splitCount = (int)Math.Min(counters[3], (uint)Math.Min(MultiRegionTerrainRenderer.MaxSplitVertices, Math.Max(0, maxSplitFit)));
                    int readSlots = splitBase + splitCount;
                    var positions = new Vector4[readSlots];
                    var normals = new Vector4[readSlots];
                    renderer.PositionBuffer.GetData(positions);
                    renderer.NormalBuffer.GetData(normals);
                    uint[] indices = new uint[indexCount];
                    if (indexCount > 0) renderer.IndexBuffer.GetData(indices, 0, 0, indexCount);
                    int cornerRead = Math.Min(indexCount, MultiRegionTerrainRenderer.CornerNormalCapacity);
                    var cornerNormals = new Vector4[cornerRead];
                    if (cornerRead > 0) renderer.CornerNormalBuffer.GetData(cornerNormals, 0, 0, cornerRead);
                    uint[] faceMeta = new uint[activeFaceCount];
                    if (activeFaceCount > 0) renderer.FaceVertexMetaBuffer.GetData(faceMeta);
                    uint[] splitMeta = new uint[splitCount];
                    if (splitCount > 0) renderer.SplitVertexMetaBuffer.GetData(splitMeta, 0, 0, splitCount);
                    uint[] splitAux = new uint[8];
                    renderer.SplitAuxBuffer.GetData(splitAux);
                    uint[] signMasks = new uint[MultiRegionTerrainRenderer.TotalCellSlots];
                    renderer.CellSignMaskBuffer.GetData(signMasks);

                    int[] lods = MultiRegionConfigurations.CloneLods(renderer.RegionLods);
                    int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;
                    string meshPath = Path.Combine(DataDir, "mesh_" + tag + ".txt");
                    using (var sw = new StreamWriter(meshPath, false, new UTF8Encoding(false)))
                    {
                        sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "META preset={0} presetId={1} config={2} configIndex={3} scenario={4} lods={5} counters={6},{7},{8},{9} indexCount={10} activeFaceCount={11} readSlots={12} splitBase={13} splitCount={14} splitAux={15},{16},{17}",
                            MultiRegionNoisePresets.All[p].name, p, ConfigLetters[ci], ci, renderer.Scenario, string.Join(",", lods),
                            counters[0], counters[1], counters[2], counters[3], indexCount, activeFaceCount, readSlots, splitBase, splitCount, splitAux[0], splitAux[1], splitAux[2]));
                        for (int s = 0; s < splitCount; s++)
                        {
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "S {0} {1} {2} {3}", s, splitBase + s, splitMeta[s] & 0x00FFFFFFu, (splitMeta[s] >> 24) & 0xFFu));
                        }
                        for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
                        {
                            int lod = lods[r];
                            int nx = 32 >> lod, ny = 64 >> lod, nz = 32 >> lod;
                            int baseSlot = r * kMax;
                            int count = nx * ny * nz;
                            for (int local = 0; local < count; local++)
                            {
                                int slot = baseSlot + local;
                                if (positions[slot].w <= 0.5f) continue;
                                int i = local % nx;
                                int j = (local / nx) % ny;
                                int k = local / (nx * ny);
                                sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                    "V {0} {1} {2} {3} {4} {5} {6} {7}", slot, V(positions[slot]), V(normals[slot]), r, lod, i, j, k));
                            }
                        }
                        for (int f = 0; f < activeFaceCount; f++)
                        {
                            int fr = (int)(faceMeta[f] & 0xFFu);
                            int flod = (int)((faceMeta[f] >> 8) & 0xFFu);
                            for (int b = 0; b < 2; b++)
                            {
                                int slot = MultiRegionTerrainRenderer.TotalCellSlots + f * 2 + b;
                                if (slot >= splitBase) break;
                                if (positions[slot].w <= 0.5f) continue;
                                sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                    "V {0} {1} {2} {3} {4} -1 -1 -1", slot, V(positions[slot]), V(normals[slot]), fr, flod));
                            }
                        }
                        for (int s = 0; s < splitCount; s++)
                        {
                            int slot = splitBase + s;
                            if (positions[slot].w <= 0.5f) continue;
                            int rr, ll, ii, jj, kk;
                            ReadSlotMetadata(slot, lods, faceMeta, activeFaceCount, splitBase, splitMeta, out rr, out ll, out ii, out jj, out kk);
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                "V {0} {1} {2} {3} {4} {5} {6} {7}", slot, V(positions[slot]), V(normals[slot]), rr, ll, ii, jj, kk));
                        }
                        int triCount = indexCount / 3;
                        for (int t = 0; t < triCount; t++)
                        {
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "T {0} {1} {2} {3}", t, indices[t * 3], indices[t * 3 + 1], indices[t * 3 + 2]));
                        }
                        for (int k = 0; k < cornerRead; k++)
                        {
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "K {0} {1}", k, V(cornerNormals[k])));
                        }
                    }
                    string cellPath = Path.Combine(DataDir, "cells_" + tag + ".bin");
                    using (var bw = new BinaryWriter(File.Open(cellPath, FileMode.Create)))
                    {
                        bw.Write(MultiRegionTerrainRenderer.RegionCount);
                        for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
                        {
                            int lod = lods[r];
                            int nx = 32 >> lod, ny = 64 >> lod, nz = 32 >> lod;
                            int count = nx * ny * nz;
                            int baseSlot = r * kMax;
                            bw.Write(r); bw.Write(lod); bw.Write(nx); bw.Write(ny); bw.Write(nz);
                            byte[] maskBytes = new byte[count * 2];
                            for (int local = 0; local < count; local++)
                            {
                                maskBytes[local * 2] = (byte)(signMasks[baseSlot + local] & 0xFFu);
                                maskBytes[local * 2 + 1] = (byte)(positions[baseSlot + local].w > 0.5f ? 1 : 0);
                            }
                            bw.Write(maskBytes);
                        }
                    }
                    string line = "EXPORTED " + tag + " tris=" + (indexCount / 3) + " faces=" + activeFaceCount + " split=" + splitCount + " hash=" + first.combinedHash;
                    log.AppendLine(line);
                    Debug.Log("[PhaseC] " + line);
                }
            }
            File.WriteAllText(Path.Combine(DataDir, "export_log.txt"), log.ToString());
            File.WriteAllText(Path.Combine(DiagDir, "phase_c_diagnostics_summary.txt"), summary.ToString());
            Debug.Log("[PhaseC] export complete\n" + log);
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail);
            if (controller != null) controller.ResetToSpawn();
            yield return null;
#endif
        }

        [Timeout(1800000)]
        [UnityTest]
        public IEnumerator CapturePhaseCLocalDefectSites()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var renderer = UnityEngine.Object.FindAnyObjectByType<MultiRegionTerrainRenderer>();
            Camera cam = Camera.main;
            Assert.IsNotNull(renderer, "Renderer missing.");
            Assert.IsNotNull(cam, "Camera missing.");
            for (int i = 0; i < 600 && !renderer.IsBuilt; i++) yield return null;
            Assert.IsTrue(renderer.IsBuilt, "Renderer did not build.");
            var controller = UnityEngine.Object.FindAnyObjectByType<MultiRegionFirstPersonController>();
            if (controller != null) { controller.useManualInput = true; controller.cursorLockOnStart = false; }
            yield return null;
            yield return null;

            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { name = "PhaseCCapture", antiAliasing = 4 };
            target.Create();
            cam.targetTexture = target;
            var log = new StringBuilder();
            log.AppendLine("capture_file preset config combo mode targetDesc camPos lookAt fov nonBg brightBlueishPixels");

            // Local close-ups of previously defective sites: brow, thin cave rim/roof, cross-LOD brow and cave roof.
            yield return CaptureSite(renderer, cam, target, log, "brow_original_A", 0, 0,
                new Vector3(-2.20f, 24.93f, 0.22f), new Vector3(-5.3f, 27.7f, 3.2f), 22f);
            yield return CaptureSite(renderer, cam, target, log, "cave_roof_detailed_A", 1, 0,
                new Vector3(-5.70f, 24.10f, -1.75f), new Vector3(-8.4f, 26.6f, -4.4f), 22f);
            yield return CaptureSite(renderer, cam, target, log, "cave_rim_detailed_A", 1, 0,
                new Vector3(5.24f, 24.12f, -1.74f), new Vector3(8.0f, 26.8f, -4.4f), 22f);
            yield return CaptureSite(renderer, cam, target, log, "brow_crosslod_original_D", 0, 3,
                new Vector3(-3.70f, 24.58f, 3.05f), new Vector3(-6.8f, 27.2f, 5.8f), 22f);
            yield return CaptureSite(renderer, cam, target, log, "cave_roof_crosslod_high_detail_C", 2, 2,
                new Vector3(-3.90f, 24.42f, -1.79f), new Vector3(-6.8f, 27.0f, -4.6f), 22f);
            yield return CaptureSite(renderer, cam, target, log, "cave_roof_high_detail_D", 2, 3,
                new Vector3(-5.99f, 24.46f, 1.99f), new Vector3(-8.5f, 26.8f, 4.5f), 22f);

            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            File.WriteAllText(Path.Combine(CaptureDir, "capture_log.txt"), log.ToString());
            Debug.Log("[PhaseC] captures complete\n" + log);
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail);
            renderer.SetRenderMode(MultiRegionRenderMode.Shaded);
            renderer.SetRegionBoundaries(true);
            if (controller != null) controller.ResetToSpawn();
            yield return null;
#endif
        }
    }
}
