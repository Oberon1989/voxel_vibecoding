using System;
using System.Collections;
using System.Globalization;
using System.IO;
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
    /// Phase A isolated LOD topology validation: read-only buffer export for the
    /// independent offline validator plus local visual captures of the two
    /// repaired LOD boundaries. Writes only under GeometryFix/PhaseA.
    /// </summary>
    public sealed class PhaseAGeometryTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };
        static readonly string[] ConfigLetters = { "A", "B", "C", "D", "E" };

        static string PhaseRoot
        {
            get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "GeometryFix", "PhaseA")); }
        }

        static string DataDir
        {
            get { string d = Path.Combine(PhaseRoot, "Data"); Directory.CreateDirectory(d); return d; }
        }

        static string CaptureDir
        {
            get { string d = Path.Combine(PhaseRoot, "Captures"); Directory.CreateDirectory(d); return d; }
        }

        static IEnumerator LoadBuiltScene()
        {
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
        }

        static string V(Vector4 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}", v.x, v.y, v.z, v.w);
        }

        static IEnumerator WaitFrames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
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

        [Timeout(1800000)]
        [UnityTest]
        public IEnumerator ExportPhaseABuffersAndDiagnostics()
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

            string outDir = Path.Combine(PhaseRoot, "Diagnostics");
            Directory.CreateDirectory(outDir);
            var summary = new StringBuilder();
            summary.AppendLine("PHASE_A_EXPORT preset config scenario totalVertices cellVertices faceVertices ambiguousFaces totalTriangles nonManifoldEdges internalBoundaryEdges invalidIndices inactiveVertexRefs degenerateTriangles duplicateTriangles inconsistentWinding sharedVertexMismatch sharedPositionMismatch unmatchedTriangles unmatchedOpen overflow facePoolOverflow deterministic combinedHash positionHash normalHash indexHash counterHash");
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
                    renderer.Rebuild();
                    yield return null;
                    yield return null;
                    MultiRegionDiagnosticResult second = MultiRegionDiagnostics.Run(renderer);
                    bool deterministic = first.combinedHash == second.combinedHash;

                    string tag = PresetShort[p] + "_" + ConfigLetters[ci];
                    string report = first.ToReportText();
                    report += "\nDETERMINISM_SECOND_HASH: " + second.combinedHash + "\n";
                    report += "DETERMINISTIC: " + (deterministic ? "YES" : "NO") + "\n";
                    File.WriteAllText(Path.Combine(outDir, "diagnostics_" + tag + ".txt"), report);

                    summary.AppendLine("PHASE_A_EXPORT " + tag + " " + ConfigLetters[ci] + " " + renderer.Scenario +
                        " totalVertices=" + first.totalVertices + " cellVertices=" + first.cellVertices + " faceVertices=" + first.faceVertices +
                        " ambiguousFaces=" + first.ambiguousFaces + " totalTriangles=" + first.totalTriangles + " nonManifoldEdges=" + first.nonManifoldEdges +
                        " internalBoundaryEdges=" + first.internalBoundaryEdges + " invalidIndices=" + first.invalidIndices +
                        " inactiveVertexRefs=" + first.inactiveVertexRefs + " degenerateTriangles=" + first.degenerateTriangles +
                        " duplicateTriangles=" + first.duplicateTriangles + " inconsistentWindingEdges=" + first.inconsistentWindingEdges +
                        " sharedBoundaryVertexMismatches=" + first.sharedBoundaryVertexMismatches + " sharedBoundaryPositionMismatches=" + first.sharedBoundaryPositionMismatches +
                        " unmatchedBoundaryTriangles=" + first.unmatchedBoundaryTriangles + " unmatchedInternalOpenEdges=" + first.unmatchedInternalOpenEdges +
                        " overflow=" + (first.overflow ? "YES" : "NO") + " facePoolOverflow=" + (first.facePoolOverflow ? "YES" : "NO") +
                        " deterministic=" + (deterministic ? "YES" : "NO") + " combinedHash=" + first.combinedHash +
                        " positionHash=" + first.positionHash + " normalHash=" + first.normalHash + " indexHash=" + first.indexHash + " counterHash=" + first.counterHash);

                    Assert.IsFalse(first.overflow, "Index overflow " + tag);
                    Assert.IsFalse(first.facePoolOverflow, "Face pool overflow " + tag);
                    Assert.AreEqual(0, first.invalidIndices, "Invalid indices " + tag);
                    Assert.AreEqual(0, first.inactiveVertexRefs, "Inactive vertex refs " + tag);
                    Assert.AreEqual(0, first.degenerateTriangles, "Degenerate " + tag);
                    Assert.AreEqual(0, first.duplicateTriangles, "Duplicate " + tag);
                    Assert.AreEqual(0, first.internalBoundaryEdges, "Internal open " + tag);
                    Assert.AreEqual(0, first.inconsistentWindingEdges, "Inconsistent winding " + tag);
                    Assert.AreEqual(0, first.sharedBoundaryVertexMismatches, "Shared boundary vertex mismatch " + tag);
                    Assert.AreEqual(0, first.sharedBoundaryPositionMismatches, "Shared boundary position mismatch " + tag);
                    Assert.AreEqual(0, first.unmatchedBoundaryTriangles, "Unmatched boundary triangles " + tag);
                    Assert.AreEqual(0, first.unmatchedInternalOpenEdges, "Unmatched internal open edges " + tag);
                    Assert.IsTrue(first.BoundaryCrackFree, "Boundary not crack-free " + tag);
                    Assert.IsTrue(deterministic, "Non-deterministic " + tag);

                    // Export raw GPU buffers for independent offline validation.
                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
                    yield return null;
                    uint[] counters = new uint[4];
                    renderer.CounterBuffer.GetData(counters);
                    int indexCount = (int)Math.Min(counters[0], (uint)MultiRegionTerrainRenderer.IndexCapacity);
                    int activeFaceCount = (int)Math.Min(counters[2], (uint)MultiRegionTerrainRenderer.FacePoolFaces);
                    int readSlots = MultiRegionTerrainRenderer.TotalCellSlots + activeFaceCount * 2;
                    var positions = new Vector4[readSlots];
                    var normals = new Vector4[readSlots];
                    renderer.PositionBuffer.GetData(positions);
                    renderer.NormalBuffer.GetData(normals);
                    uint[] indices = new uint[indexCount];
                    if (indexCount > 0) renderer.IndexBuffer.GetData(indices, 0, 0, indexCount);
                    uint[] faceMeta = new uint[activeFaceCount];
                    if (activeFaceCount > 0) renderer.FaceVertexMetaBuffer.GetData(faceMeta);
                    uint[] signMasks = new uint[MultiRegionTerrainRenderer.TotalCellSlots];
                    renderer.CellSignMaskBuffer.GetData(signMasks);

                    int[] lods = MultiRegionConfigurations.CloneLods(renderer.RegionLods);
                    int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;
                    string meshPath = Path.Combine(DataDir, "mesh_" + tag + ".txt");
                    using (var sw = new StreamWriter(meshPath, false, new UTF8Encoding(false)))
                    {
                        sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "META preset={0} presetId={1} config={2} configIndex={3} scenario={4} lods={5} counters={6},{7},{8},{9} indexCount={10} activeFaceCount={11} readSlots={12}",
                            MultiRegionNoisePresets.All[p].name, p, ConfigLetters[ci], ci, renderer.Scenario, string.Join(",", lods),
                            counters[0], counters[1], counters[2], counters[3], indexCount, activeFaceCount, readSlots));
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
                                    "V {0} {1} {2} {3} {4} {5} {6} {7}",
                                    slot, V(positions[slot]), V(normals[slot]), r, lod, i, j, k));
                            }
                        }
                        for (int f = 0; f < activeFaceCount; f++)
                        {
                            int fr = (int)(faceMeta[f] & 0xFFu);
                            int flod = (int)((faceMeta[f] >> 8) & 0xFFu);
                            int faxis = (int)((faceMeta[f] >> 16) & 0xFFu);
                            int fsign = (faceMeta[f] & 0x01000000u) != 0u ? -1 : 1;
                            for (int b = 0; b < 2; b++)
                            {
                                int slot = MultiRegionTerrainRenderer.TotalCellSlots + f * 2 + b;
                                if (slot >= readSlots) break;
                                if (positions[slot].w <= 0.5f) continue;
                                sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                    "V {0} {1} {2} {3} {4} -1 -1 -1",
                                    slot, V(positions[slot]), V(normals[slot]), fr, flod));
                            }
                        }
                        int triCount = indexCount / 3;
                        for (int t = 0; t < triCount; t++)
                        {
                            sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "T {0} {1} {2} {3}", t, indices[t * 3], indices[t * 3 + 1], indices[t * 3 + 2]));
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
                    string line = "EXPORTED " + tag + " tris=" + (indexCount / 3) + " faces=" + activeFaceCount + " nm=" + first.nonManifoldEdges + " hash=" + first.combinedHash;
                    log.AppendLine(line);
                    Debug.Log("[PhaseA] " + line);
                }
            }
            File.WriteAllText(Path.Combine(DataDir, "export_log.txt"), log.ToString());
            File.WriteAllText(Path.Combine(outDir, "phase_a_diagnostics_summary.txt"), summary.ToString());
            Debug.Log("[PhaseA] export complete\n" + log);
            // Restore playable startup state.
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            renderer.SetNoisePreset(MultiRegionNoisePresets.HighDetail);
            if (controller != null) controller.ResetToSpawn();
            yield return null;
#endif
        }

        [Timeout(900000)]
        [UnityTest]
        public IEnumerator CaptureRepairedBoundaryEvidence()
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

            var target = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32) { name = "PhaseACapture", antiAliasing = 4 };
            target.Create();
            cam.targetTexture = target;
            var log = new StringBuilder();
            log.AppendLine("capture_file preset config scenario mode boundaries camPos lookAt fov nonBg brightBlueishPixels");

            // Family A: R3 L1 / R4 L2 brow seam near edge (262992,263120), around (-3.3, 24.8, 3.2).
            Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, 3));
            Assert.IsTrue(renderer.SetNoisePreset(0)); // Original D has Family A
            yield return null; yield return null;
            Vector3 aTarget = new Vector3(-3.35f, 24.82f, 3.18f);
            Vector3 aPos = new Vector3(-7.6f, 27.9f, 6.9f);
            for (int mode = 0; mode < 2; mode++)
            {
                renderer.SetRegionBoundaries(false);
                renderer.SetRenderMode(mode == 0 ? MultiRegionRenderMode.Shaded : MultiRegionRenderMode.Wireframe);
                SetCamera(cam, aPos, aTarget, 34f);
                yield return WaitFrames(8);
                string name = "family_a_original_D_" + (mode == 0 ? "shaded" : "wireframe") + ".png";
                float nonBg; int bright;
                CapturePng(target, Path.Combine(CaptureDir, name), out nonBg, out bright);
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} Original D S8 {1} OFF ({2},{3},{4}) ({5},{6},{7}) 34.0 {8:F4} {9}",
                    name, mode == 0 ? "Shaded" : "Wireframe", aPos.x, aPos.y, aPos.z, aTarget.x, aTarget.y, aTarget.z, nonBg, bright));
            }

            // Family B: R3 L1 / R4 L2 cave roof seam near edge (198991,262480), around (-4.0, 24.2, -1.6).
            Assert.IsTrue(renderer.SetNoisePreset(2)); // High Detail D has Family B
            yield return null; yield return null;
            Vector3 bTarget = new Vector3(-3.95f, 24.22f, -1.62f);
            Vector3 bPos = new Vector3(-8.4f, 27.2f, -4.9f);
            for (int mode = 0; mode < 2; mode++)
            {
                renderer.SetRegionBoundaries(false);
                renderer.SetRenderMode(mode == 0 ? MultiRegionRenderMode.Shaded : MultiRegionRenderMode.Wireframe);
                SetCamera(cam, bPos, bTarget, 34f);
                yield return WaitFrames(8);
                string name = "family_b_high_detail_D_" + (mode == 0 ? "shaded" : "wireframe") + ".png";
                float nonBg; int bright;
                CapturePng(target, Path.Combine(CaptureDir, name), out nonBg, out bright);
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} High Detail D S8 {1} OFF ({2},{3},{4}) ({5},{6},{7}) 34.0 {8:F4} {9}",
                    name, mode == 0 ? "Shaded" : "Wireframe", bPos.x, bPos.y, bPos.z, bTarget.x, bTarget.y, bTarget.z, nonBg, bright));
            }

            cam.targetTexture = null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            File.WriteAllText(Path.Combine(CaptureDir, "capture_log.txt"), log.ToString());
            Debug.Log("[PhaseA] captures complete\n" + log);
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
