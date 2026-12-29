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
    /// Diagnostic-only export of the unmodified baseline GPU mesh buffers for offline
    /// forensic analysis. It does not change the mesher, resolver, filter, density or
    /// renderer behavior. Outputs go to Logs/TerrainDelivery/MultiRegion/GeometryFix/Forensics/Data.
    /// </summary>
    public sealed class ForensicGeometryTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };
        static readonly string[] ConfigLetters = { "A", "B", "C", "D", "E" };

        static string DataDir
        {
            get
            {
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "GeometryFix", "Forensics", "Data"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static string V(Vector4 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}", v.x, v.y, v.z, v.w);
        }

        [Timeout(1800000)]
        [UnityTest]
        public IEnumerator ExportForensicBaseline()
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

            var log = new StringBuilder();
            log.AppendLine("FORENSIC EXPORT (read-only buffers, baseline unchanged)");
            for (int p = 0; p < 3; p++)
            {
                for (int ci = 0; ci < 5; ci++)
                {
                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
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
                    string tag = PresetShort[p] + "_" + ConfigLetters[ci];
                    string meshPath = Path.Combine(DataDir, "mesh_" + tag + ".txt");
                    using (var sw = new StreamWriter(meshPath, false, new UTF8Encoding(false)))
                    {
                        sw.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "META preset={0} presetId={1} config={2} configIndex={3} scenario={4} lods={5} counters={6},{7},{8},{9} indexCount={10} activeFaceCount={11} readSlots={12}",
                            MultiRegionNoisePresets.All[p].name, p, ConfigLetters[ci], ci, renderer.Scenario, string.Join(",", lods),
                            counters[0], counters[1], counters[2], counters[3], indexCount, activeFaceCount, readSlots));
                        // Cell vertices.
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
                        // Face vertices.
                        for (int f = 0; f < activeFaceCount; f++)
                        {
                            int fr = (int)(faceMeta[f] & 0xFFu);
                            int flod = (int)((faceMeta[f] >> 8) & 0xFFu);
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

                    // Compact per-cell sign mask and active flag for independent probe classification.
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

                    string line = string.Format(CultureInfo.InvariantCulture, "EXPORTED {0} tris={1} counters={2},{3},{4},{5} faces={6}", tag, indexCount / 3, counters[0], counters[1], counters[2], counters[3], activeFaceCount);
                    log.AppendLine(line);
                    Debug.Log("[ForensicExport] " + line);
                }
            }
            File.WriteAllText(Path.Combine(DataDir, "export_log.txt"), log.ToString());
            Debug.Log("[ForensicExport] done\n" + log);
            yield return null;
#endif
        }
    }
}
