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
    /// Diagnostic-only complete missed-cell dump for every preset/config combination.
    /// Uses the unmodified baseline CPU density mirror and GPU sign masks. Writes under
    /// Logs/TerrainDelivery/MultiRegion/GeometryFix/Forensics/Data. Does not change runtime behavior.
    /// </summary>
    public sealed class ForensicMissedCellsTests
    {
        const string ScenePath = "Assets/VoxelTerrainDelivery/Scenes/MultiRegionLodDemo.unity";
        static readonly string[] PresetShort = { "original", "detailed", "high_detail" };
        static readonly string[] ConfigLetters = { "A", "B", "C", "D", "E" };
        static readonly Vector3[] Offsets19 =
        {
            new Vector3(0.5f,0f,0f), new Vector3(0.5f,1f,0f), new Vector3(0.5f,0f,1f), new Vector3(0.5f,1f,1f),
            new Vector3(0f,0.5f,0f), new Vector3(1f,0.5f,0f), new Vector3(0f,0.5f,1f), new Vector3(1f,0.5f,1f),
            new Vector3(0f,0f,0.5f), new Vector3(1f,0f,0.5f), new Vector3(0f,1f,0.5f), new Vector3(1f,1f,0.5f),
            new Vector3(0.5f,0.5f,0f), new Vector3(0.5f,0.5f,1f), new Vector3(0.5f,0f,0.5f), new Vector3(0.5f,1f,0.5f),
            new Vector3(0f,0.5f,0.5f), new Vector3(1f,0.5f,0.5f), new Vector3(0.5f,0.5f,0.5f)
        };

        static string DataDir
        {
            get
            {
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "TerrainDelivery", "MultiRegion", "GeometryFix", "Forensics", "Data"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static string F(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        [Timeout(1800000)]
        [UnityTest]
        public IEnumerator DumpMissedCells()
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
            log.AppendLine("FORENSIC MISSED-CELL DUMP (probeMode=2, 19 offsets, unmodified baseline)");
            for (int p = 0; p < 3; p++)
            {
                for (int ci = 0; ci < 5; ci++)
                {
                    Assert.IsTrue(renderer.SetScenarioAndConfiguration(MultiRegionScenarios.DemoComposite, ci));
                    Assert.IsTrue(renderer.SetNoisePreset(p));
                    yield return null;
                    yield return null;
                    yield return null;
                    int[] lods = MultiRegionConfigurations.CloneLods(renderer.RegionLods);
                    uint[] signMasks = new uint[MultiRegionTerrainRenderer.TotalCellSlots];
                    renderer.CellSignMaskBuffer.GetData(signMasks);
                    Vector4[] positions = new Vector4[MultiRegionTerrainRenderer.TotalCellSlots];
                    renderer.PositionBuffer.GetData(positions, 0, 0, MultiRegionTerrainRenderer.TotalCellSlots);
                    int kMax = MultiRegionTerrainRenderer.MaxCellsPerRegion;
                    string tag = PresetShort[p] + "_" + ConfigLetters[ci];
                    var sb = new StringBuilder();
                    int missedCells = 0, missedSamples = 0, skippedMixedFilter = 0, probedCells = 0;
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
                            uint m = signMasks[baseSlot + local];
                            bool mixed = m != 0u && m != 255u;
                            bool active = positions[baseSlot + local].w > 0.5f;
                            nearSurface[local] = mixed || active;
                        }
                        for (int k = 0; k < nz; k++)
                        for (int j = 0; j < ny; j++)
                        for (int i = 0; i < nx; i++)
                        {
                            int local = i + nx * (j + ny * k);
                            int slot = baseSlot + local;
                            uint mask = signMasks[slot];
                            bool mixed = mask != 0u && mask != 255u;
                            bool active = positions[slot].w > 0.5f;
                            if (mixed) continue;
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
                            Vector3 cornerBase = origin + new Vector3(i * h, j * h, k * h);
                            int cellFilterLod = -1;
                            bool mixedFilter = false;
                            for (int c = 0; c < 8; c++)
                            {
                                Vector3 cp = cornerBase + new Vector3((c & 1) * h, ((c >> 1) & 1) * h, ((c >> 2) & 1) * h);
                                int fl = MultiRegionCollisionField.FilterLodForNode(lods, cp, lod, p);
                                if (cellFilterLod < 0) cellFilterLod = fl;
                                else if (fl != cellFilterLod) mixedFilter = true;
                            }
                            if (mixedFilter) { skippedMixedFilter++; continue; }
                            if (cellFilterLod < 0) cellFilterLod = lod;
                            probedCells++;
                            bool cornerNeg = (mask == 255u);
                            bool missedCell = false;
                            var cellProbe = new StringBuilder();
                            int cellMissedSamples = 0;
                            for (int o = 0; o < Offsets19.Length; o++)
                            {
                                Vector3 q = cornerBase + new Vector3(Offsets19[o].x * h, Offsets19[o].y * h, Offsets19[o].z * h);
                                float d = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, q, p, cellFilterLod);
                                float dUnf = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, q, p, -1);
                                bool neg = d < 0f;
                                if (neg != cornerNeg)
                                {
                                    missedSamples++;
                                    cellMissedSamples++;
                                    if (!missedCell) missedCell = true;
                                    cellProbe.Append(string.Format(CultureInfo.InvariantCulture,
                                        "{{o={0},{1},{2} p={3},{4},{5} d={6} dUnf={7} off={8}}}",
                                        Offsets19[o].x, Offsets19[o].y, Offsets19[o].z,
                                        F(q.x), F(q.y), F(q.z), F(d), F(dUnf), o));
                                }
                            }
                            if (!missedCell) continue;
                            missedCells++;
                            var cd = new StringBuilder();
                            var cdu = new StringBuilder();
                            for (int c = 0; c < 8; c++)
                            {
                                Vector3 cp = cornerBase + new Vector3((c & 1) * h, ((c >> 1) & 1) * h, ((c >> 2) & 1) * h);
                                float dc = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, cp, p, cellFilterLod);
                                float du = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, cp, p, -1);
                                if (c > 0) { cd.Append(','); cdu.Append(','); }
                                cd.Append(F(dc)); cdu.Append(F(du));
                            }
                            Vector3 center = cornerBase + new Vector3(0.5f * h, 0.5f * h, 0.5f * h);
                            float dCenter = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, center, p, cellFilterLod);
                            float dCenterUnf = MultiRegionCollisionField.Density(MultiRegionScenarios.DemoComposite, center, p, -1);
                            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                                "MISSED preset={0} config={1} region={2} lod={3} cell={4},{5},{6} h={7} origin={8},{9},{10} active=0 mixed=0 cornerMask=0x{11:X2} cornerSign={12} filterLod={13} centerD={14} centerDUnf={15} cornersD=[{16}] cornersDUnf=[{17}] cellMissedSamples={18} probe=[{19}]",
                                PresetShort[p], ConfigLetters[ci], r, lod, i, j, k, F(h), F(origin.x), F(origin.y), F(origin.z),
                                mask, cornerNeg ? "-" : "+", cellFilterLod, F(dCenter), F(dCenterUnf), cd.ToString(), cdu.ToString(), cellMissedSamples, cellProbe.ToString()));
                        }
                    }
                    string outPath = Path.Combine(DataDir, "missed_" + tag + ".txt");
                    File.WriteAllText(outPath, sb.ToString());
                    string line = string.Format(CultureInfo.InvariantCulture, "MISSED_DUMP {0} cells={1} samples={2} probed={3} skippedMixedFilter={4}", tag, missedCells, missedSamples, probedCells, skippedMixedFilter);
                    log.AppendLine(line);
                    Debug.Log("[ForensicMissed] " + line);
                }
            }
            File.WriteAllText(Path.Combine(DataDir, "missed_dump_log.txt"), log.ToString());
            Debug.Log("[ForensicMissed] done\n" + log);
            yield return null;
#endif
        }
    }
}
