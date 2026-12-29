using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10ParityEvidence
    {
        public string Stage = "Stage13_C10_OriginalParity";
        public string OriginalDensitySampleHash;
        public string Stage13DensitySampleHash;
        public bool DensitySamplesExact;
        public CadcStage13C10UnifiedResult Stage13Result;
        public VoxelComponentDCProtoStage12Exp.CadcStage12UnifiedResult OriginalResult;
    }

    public sealed class CadcStage13C10OriginalParityTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        private static string HashSamples(IList<float> values, IList<float> gx, IList<float> gy, IList<float> gz, IList<float> sheets, int n)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                for (int i = 0; i < n; i++)
                {
                    bw.Write(values[i]); bw.Write(gx[i]); bw.Write(gy[i]); bw.Write(gz[i]); bw.Write(sheets[i]);
                }
                bw.Flush();
                using (var sha = SHA256.Create())
                {
                    var h = sha.ComputeHash(ms.ToArray());
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                    return sb.ToString();
                }
            }
        }

        [Test]
        public void CadcStage13C10_OriginalParity()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var pts = new float[8 * 8 * 8 * 3]; int pi = 0;
            for (int z = 0; z < 8; z++) for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            { pts[pi++] = (x + 0.31f) / 8f; pts[pi++] = (y + 0.47f) / 8f; pts[pi++] = (z + 0.63f) / 8f; }
            var ev = new CadcStage13C10ParityEvidence();
            // Original Stage 12 configuration and runner (read-only reference, unchanged Stage 12 code).
            var ocfg = VoxelComponentDCProtoStage12Exp.CadcStage12UnifiedConfig.Density("C10_IntersectingTunnels", 10,
                P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f),
                110, 0.5f, 0.08f, 0, 1, "ACCEPT");
            using (var orun = new VoxelComponentDCProtoStage12Exp.CadcStage12UnifiedRunner())
            {
                var os = orun.SampleDensity(ocfg, pts);
                ev.OriginalDensitySampleHash = HashSamples(os.Values, os.GradX, os.GradY, os.GradZ, os.Sheets, os.SampleCount);
                ev.OriginalResult = orun.Build(ocfg);
            }
            // Isolated Stage 13 copy of the exact same field configuration.
            var cfg = CadcStage13C10UnifiedConfig.Density("C10_IntersectingTunnels", 10,
                P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f),
                110, 0.5f, 0.08f, 0, 1, "ACCEPT");
            using (var s13run = new CadcStage13C10UnifiedRunner())
            {
                var ss = s13run.SampleDensity(cfg, pts);
                ev.Stage13DensitySampleHash = HashSamples(ss.Values, ss.GradX, ss.GradY, ss.GradZ, ss.Sheets, ss.SampleCount);
                ev.DensitySamplesExact = ev.OriginalDensitySampleHash == ev.Stage13DensitySampleHash;
                ev.Stage13Result = s13run.Build(cfg);
            }
            File.WriteAllText(Path.Combine(dir, "c10_original_parity_raw.json"), JsonUtility.ToJson(ev, true));
            Debug.Log("[PARITY] origSampleHash=" + ev.OriginalDensitySampleHash + " s13SampleHash=" + ev.Stage13DensitySampleHash +
                " exact=" + ev.DensitySamplesExact + " origFlags=" + ev.OriginalResult.RegionFlags + " s13Flags=" + ev.Stage13Result.RegionFlags +
                " origHash=" + ev.OriginalResult.GeometryHash + " s13Hash=" + ev.Stage13Result.GeometryHash);
            Assert.IsTrue(ev.DensitySamplesExact, "C10 density samples must match original Stage 12 GPU evaluator");
            Assert.AreEqual(ev.OriginalResult.RegionFlags, ev.Stage13Result.RegionFlags);
            Assert.AreEqual(ev.OriginalResult.GeometryHash, ev.Stage13Result.GeometryHash);
            Assert.AreEqual(ev.OriginalResult.Roots.Count, ev.Stage13Result.Roots.Count);
            Assert.AreEqual(ev.OriginalResult.Contours.Count, ev.Stage13Result.Contours.Count);
        }
    }
}
