using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelPlanetStage16
{
    [Serializable]
    public sealed class CadcStage16Evidence
    {
        public string Stage = "Stage16_GPU_Planet";
        public List<CadcStage16UnifiedResult> Results = new List<CadcStage16UnifiedResult>();
    }

    [Serializable]
    public sealed class CadcStage16DensitySlice
    {
        public string Name;
        public string Plane;
        public int Size;
        public float Lo, Hi, Fixed;
        public List<float> Values = new List<float>();
        public List<float> Sheets = new List<float>();
    }

    [Serializable]
    public sealed class CadcStage16DensityEvidence
    {
        public string Stage = "Stage16_GPU_DensitySlices";
        public string Name;
        public int Family, Seed;
        public float[] P = new float[32];
        public float MaxFrequency, MinThickness;
        public List<CadcStage16DensitySlice> Slices = new List<CadcStage16DensitySlice>();
        public List<CadcStage16UnifiedBinding> Bindings = new List<CadcStage16UnifiedBinding>();
        public int MaxUavBound, DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    [Serializable]
    public sealed class CadcStage16ConsistencyEvidence
    {
        public string Stage = "Stage16_DensityConsistency";
        public int SampleCount;
        public List<float> ValuesMixed = new List<float>();
        public List<float> ValuesL5 = new List<float>();
        public List<float> ValuesL6 = new List<float>();
        public double MaxAbsDiffL5 = 0;
        public double MaxAbsDiffL6 = 0;
        public bool Identical = true;
    }

    public sealed class CadcStage16Tests
    {
        private static string RootDir() { return Directory.GetParent(Application.dataPath).FullName; }
        private static string EvDir() { string d = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage16", "evidence"); Directory.CreateDirectory(d); return d; }

        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        public static CadcStage16UnifiedConfig Planet(string name, int leafMode, int terrainMode, float amp, float craterDepth, int reverse, int requireMesh, string expected,
            float radius = 500f, float ox = 0f, float oy = 0f, float oz = 0f, float maxFreq = 0.5f, float minThick = 0.15f, int seed = 1601, int patchCap = 8)
        {
            var c = CadcStage16UnifiedConfig.Density(name, 100,
                P(ox, oy, oz, radius, terrainMode, amp, craterDepth, 1f), seed, maxFreq, minThick, reverse, requireMesh, expected);
            c.LeafMode = leafMode;
            c.PatchCap = patchCap;
            return c;
        }

        private static void SaveEvidence(string file, string stage, List<CadcStage16UnifiedConfig> configs)
        {
            var ev = new CadcStage16Evidence { Stage = stage };
            using (var runner = new CadcStage16UnifiedRunner())
            {
                foreach (var c in configs)
                {
                    var r = runner.Build(c);
                    ev.Results.Add(r);
                    Debug.Log("[S16 " + stage + "] " + r.Name + " leafMode=" + r.LeafMode + " flags=" + r.RegionFlags + " roots=" + r.Roots.Count +
                        " arcs=" + r.FaceArcs.Count + " patches=" + r.PatchVerts.Count + " polys=" + r.Polys.Count +
                        " v=" + r.AcceptedVertexCount + " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash + " raw=" + r.RawTopologyHash);
                }
            }
            File.WriteAllText(Path.Combine(EvDir(), file), JsonUtility.ToJson(ev, true));
        }

        [Test]
        public void CadcStage16_PhaseA_Sphere_MixedL5L6()
        {
            SaveEvidence("stage16_phaseA_mixed_raw.json", "PhaseA_Q2",
                new List<CadcStage16UnifiedConfig> { Planet("P16_Q2_MixedL5L6_Sphere", 0, 0, 0f, 0f, 0, 1, "ACCEPT") });
        }

        [Test]
        public void CadcStage16_PhaseA_Sphere_UniformL5()
        {
            SaveEvidence("stage16_phaseA_l5_raw.json", "PhaseA_Q1",
                new List<CadcStage16UnifiedConfig> { Planet("P16_Q1_UniformL5_Sphere", 1, 0, 0f, 0f, 0, 1, "ACCEPT") });
        }

        [Test]
        public void CadcStage16_PhaseA_Sphere_UniformL6()
        {
            SaveEvidence("stage16_phaseA_l6_raw.json", "PhaseA_Q2",
                new List<CadcStage16UnifiedConfig> { Planet("P16_Q2_UniformL6_Sphere", 2, 0, 0f, 0f, 0, 1, "ACCEPT") });
        }

        [Test]
        public void CadcStage16_PhaseA_Sphere_OriginShiftAndReverse()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_Q1_OriginShift_Sphere", 0, 0, 0f, 0f, 0, 1, "ACCEPT", 500f, 2f, -1f, 0.5f),
                Planet("P16_Q1_Mixed_Forward", 0, 0, 0f, 0f, 0, 1, "ACCEPT"),
                Planet("P16_Q1_Mixed_Reverse", 0, 0, 0f, 0f, 1, 1, "ACCEPT_MATCH_FORWARD")
            };
            SaveEvidence("stage16_phaseA_origin_reverse_raw.json", "PhaseA_Q1", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseA_Run1()
        {
            SaveEvidence("stage16_phaseA_run1_raw.json", "PhaseA_FreshRun1",
                new List<CadcStage16UnifiedConfig> { Planet("P16_Q1_MixedL5L6_Sphere", 0, 0, 0f, 0f, 0, 1, "ACCEPT") });
        }

        [Test]
        public void CadcStage16_PhaseA_Run2()
        {
            SaveEvidence("stage16_phaseA_run2_raw.json", "PhaseA_FreshRun2",
                new List<CadcStage16UnifiedConfig> { Planet("P16_Q1_MixedL5L6_Sphere", 0, 0, 0f, 0f, 0, 1, "ACCEPT") });
        }

        [Test]
        public void CadcStage16_RadiusRejectOver500()
        {
            var ev = new CadcStage16Evidence { Stage = "RadiusConfigReject" };
            var c = Planet("P16_Reject_Radius520", 0, 0, 0f, 0f, 0, 1, "REJECT_RADIUS", 520f);
            bool rejected = false; string msg = "";
            using (var runner = new CadcStage16UnifiedRunner())
            {
                try { runner.Build(c); } catch (ArgumentException ex) { rejected = true; msg = ex.Message; }
            }
            File.WriteAllText(Path.Combine(EvDir(), "stage16_radius_over500_reject.json"), "{\"rejected\":" + (rejected ? "true" : "false") + ",\"message\":\"" + msg.Replace("\"", "'") + "\"}");
            Debug.Log("[S16 RADIUS_REJECT] rejected=" + rejected + " msg=" + msg);
            Assert.IsTrue(rejected, "Radius > 500 m must be rejected at configuration");
        }

        [Test]
        public void CadcStage16_PhaseC_TerrainExterior()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_PhaseC_Terrain_Craters", 0, 1, 55f, 35f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.112f, 1602)
            };
            SaveEvidence("stage16_phaseC_terrain_raw.json", "PhaseC_Q1", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseD_VolumetricFull()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_PhaseD_Volumetric_CaveTunnelOverhang", 0, 2, 40f, 30f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602)
            };
            SaveEvidence("stage16_phaseD_volumetric_raw.json", "PhaseD_Q1", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseD_OverhangOnly()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_PhaseD_Overhang_Only", 0, 3, 40f, 0f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1601)
            };
            SaveEvidence("stage16_phaseD_overhang_raw.json", "PhaseD_Q1", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseC_RejectUndersampled()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_PhaseC_Reject_Undersampled", 0, 1, 75f, 40f, 0, 1, "REJECT_UNDERSAMPLED", 500f, 0f, 0f, 0f, 2.5f, 0.02f, 1602)
            };
            SaveEvidence("stage16_phaseC_undersampled_reject_raw.json", "PhaseC_Reject", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseC_DensityConsistencyAcrossLOD()
        {
            var cMixed = Planet("P16_DensityConsistency_Mixed", 0, 2, 40f, 30f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602);
            var cL5 = Planet("P16_DensityConsistency_L5", 1, 2, 40f, 30f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602);
            var cL6 = Planet("P16_DensityConsistency_L6", 2, 2, 40f, 30f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602);
            int N = 16; var xyz = new float[N * N * N * 3]; int q = 0;
            for (int iz = 0; iz < N; iz++) for (int iy = 0; iy < N; iy++) for (int ix = 0; ix < N; ix++)
            { xyz[q++] = (ix + 0.37f) / N; xyz[q++] = (iy + 0.41f) / N; xyz[q++] = (iz + 0.43f) / N; }
            var ev = new CadcStage16ConsistencyEvidence { SampleCount = N * N * N };
            using (var runner = new CadcStage16UnifiedRunner())
            {
                var a = runner.SampleDensity(cMixed, xyz); ev.ValuesMixed.AddRange(a.Values);
                var b = runner.SampleDensity(cL5, xyz); ev.ValuesL5.AddRange(b.Values);
                var c = runner.SampleDensity(cL6, xyz); ev.ValuesL6.AddRange(c.Values);
            }
            for (int i = 0; i < ev.ValuesMixed.Count; i++)
            {
                ev.MaxAbsDiffL5 = Math.Max(ev.MaxAbsDiffL5, Math.Abs(ev.ValuesMixed[i] - ev.ValuesL5[i]));
                ev.MaxAbsDiffL6 = Math.Max(ev.MaxAbsDiffL6, Math.Abs(ev.ValuesMixed[i] - ev.ValuesL6[i]));
            }
            ev.Identical = ev.MaxAbsDiffL5 == 0.0 && ev.MaxAbsDiffL6 == 0.0 && ev.ValuesMixed.Count == ev.SampleCount;
            File.WriteAllText(Path.Combine(EvDir(), "stage16_density_consistency.json"), JsonUtility.ToJson(ev, true));
            Debug.Log("[S16 CONSISTENCY] samples=" + ev.SampleCount + " identical=" + ev.Identical + " diffL5=" + ev.MaxAbsDiffL5 + " diffL6=" + ev.MaxAbsDiffL6);
            Assert.IsTrue(ev.Identical, "Density field must be identical across leaf/LOD modes");
        }

        [Test]
        public void CadcStage16_PhaseD_PatchCapacityOverflow()
        {
            var cfgs = new List<CadcStage16UnifiedConfig>
            {
                Planet("P16_PhaseD_PatchCap1_Overflow", 0, 2, 40f, 30f, 0, 1, "REJECT_PATCH_CAP_ZERO", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602, 1)
            };
            SaveEvidence("stage16_phaseD_capacity_raw.json", "PhaseD_Capacity", cfgs);
        }

        [Test]
        public void CadcStage16_PhaseD_DensitySlicesGPU()
        {
            var c = Planet("P16_PhaseD_Volumetric_CaveTunnelOverhang", 0, 2, 40f, 30f, 0, 1, "ACCEPT", 500f, 0f, 0f, 0f, 1.85f, 0.110f, 1602);
            var ev = new CadcStage16DensityEvidence { Name = c.Name, Family = c.Family, Seed = c.Seed, P = (float[])c.P.Clone(), MaxFrequency = c.MaxFrequency, MinThickness = c.MinThickness };
            using (var runner = new CadcStage16UnifiedRunner())
            {
                int N = 32;
                for (int plane = 0; plane < 3; plane++)
                {
                    var xyz = new float[N * N * 3];
                    for (int iy = 0; iy < N; iy++) for (int ix = 0; ix < N; ix++)
                    {
                        float u = ix / (float)(N - 1), v = iy / (float)(N - 1); int p = (iy * N + ix) * 3;
                        if (plane == 0) { xyz[p] = 0.5f; xyz[p + 1] = u; xyz[p + 2] = v; }
                        else if (plane == 1) { xyz[p] = u; xyz[p + 1] = 0.5f; xyz[p + 2] = v; }
                        else { xyz[p] = u; xyz[p + 1] = v; xyz[p + 2] = 0.5f; }
                    }
                    var sd = runner.SampleDensity(c, xyz);
                    var sl = new CadcStage16DensitySlice { Name = c.Name, Plane = plane == 0 ? "x=0.5" : (plane == 1 ? "y=0.5" : "z=0.5"), Size = N, Lo = 0f, Hi = 1f, Fixed = 0.5f };
                    sl.Values.AddRange(sd.Values); sl.Sheets.AddRange(sd.Sheets); ev.Slices.Add(sl);
                    ev.Bindings.AddRange(sd.Bindings); ev.MaxUavBound = Math.Max(ev.MaxUavBound, sd.MaxUavBound); ev.DispatchCount += sd.DispatchCount;
                }
            }
            File.WriteAllText(Path.Combine(EvDir(), "stage16_density_slices.json"), JsonUtility.ToJson(ev, true));
            Debug.Log("[S16 DENSITY_SLICES] slices=" + ev.Slices.Count + " dispatch=" + ev.DispatchCount);
        }

    }
}
