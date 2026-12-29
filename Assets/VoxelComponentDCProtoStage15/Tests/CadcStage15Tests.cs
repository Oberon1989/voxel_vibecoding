using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage15
{
    [Serializable]
    public sealed class CadcStage15ReproEvidence
    {
        public string Stage = "Stage15_C10_GPU_PatchTopology";
        public List<CadcStage15UnifiedResult> Results = new List<CadcStage15UnifiedResult>();
    }

    [Serializable]
    public sealed class CadcStage15MatrixEvidence
    {
        public string Stage = "Stage15_FieldMatrix";
        public List<CadcStage15UnifiedResult> Results = new List<CadcStage15UnifiedResult>();
    }

    [Serializable]
    public sealed class CadcStage15SpecialEvidence
    {
        public string Stage = "Stage15_SpecialCases";
        public List<CadcStage15UnifiedResult> Results = new List<CadcStage15UnifiedResult>();
    }

    [Serializable]
    public sealed class CadcStage15NegativeEvidence
    {
        public string Stage = "Stage15_GPU_Validator_NegativeMutations";
        public List<CadcStage15NegativeGpuResult> GpuResults = new List<CadcStage15NegativeGpuResult>();
    }

    [Serializable]
    public sealed class CadcStage15DensitySlice
    {
        public string Name;
        public string Plane;
        public int Size;
        public float Lo, Hi, Fixed;
        public List<float> Values = new List<float>();
        public List<float> Sheets = new List<float>();
    }

    [Serializable]
    public sealed class CadcStage15DensityEvidence
    {
        public string Stage = "Stage15_C10_GPU_DensitySlices";
        public string Name;
        public int Family, Seed;
        public float[] P = new float[32];
        public float MaxFrequency, MinThickness;
        public List<CadcStage15DensitySlice> Slices = new List<CadcStage15DensitySlice>();
        public List<CadcStage15UnifiedBinding> Bindings = new List<CadcStage15UnifiedBinding>();
        public int MaxUavBound, DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    public sealed class CadcStage15Tests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        public static CadcStage15UnifiedConfig OriginalC10(int reverse)
        {
            return CadcStage15UnifiedConfig.Density("C10_IntersectingTunnels", 10,
                P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f),
                110, 0.5f, 0.08f, reverse, 1, "ACCEPT");
        }

        public static List<CadcStage15UnifiedConfig> MatrixConfigs()
        {
            var l = new List<CadcStage15UnifiedConfig>();
            l.Add(CadcStage15UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.17f, 0.17f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C02_SphereLowNoise", 2, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.30f, 0f, 1f), 102, 0.30f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C03_SphereMediumNoise", 3, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.60f, 0f, 1f), 103, 0.60f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C04_SphereHighNoise", 4, P(0.60f, 0.50f, 0.50f, 0.17f, 0.015f, 1.00f, 0f, 1f), 104, 1.00f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C05_SphereCombinedNoise", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.025f, 0.30f, 0f, 3f), 105, 1.20f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C06_HighAmplitudeNoise", 6, P(0.60f, 0.50f, 0.50f, 0.17f, 0.07f, 0.30f, 0f, 1f), 106, 0.30f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C07_BoundedSharpTransition", 7, P(0.60f, 0.50f, 0.50f, 0.16f, 0.06f, 0.07f, 0.72f, 0.50f, 0.50f), 107, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 108, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C09_Cave", 9, P(0.5625f, 0.50f, 0.50f, 0.22f, 0.60f, 0.50f, 0.50f, 0.06f, 0.45f), 109, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(OriginalC10(0));
            l.Add(CadcStage15UnifiedConfig.Density("C11_ThinWall", 11, P(0f, 0f, 1f, 0.50f, 0.070f), 111, 0.5f, 0.14f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C12_ThinWallNoise", 12, P(0f, 0f, 1f, 0.50f, 0.070f, 0.015f, 0.40f, 0f, 1f), 112, 0.40f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C13_Overhang", 13, P(0.55f, 0.47f, 0.50f, 0.15f, 0.57f, 0.60f, 0.50f, 0.085f, 0.015f), 113, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C14_MultipleComponents", 14, P(0.35f, 0.50f, 0.50f, 0.16f, 0.78f, 0.50f, 0.50f, 0.12f, 0f, 0f, 0f, 0f), 114, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C15_NearZeroPositive", 15, P(0f, 0f, 1f, 0.5001f), 115, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C16_NearZeroNegative", 16, P(0f, 0f, 1f, 0.4999f), 116, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C17_ExactZeroNode", 17, P(0f, 0f, 1f, 0.5f), 117, 0.5f, 0.10f, 0, 1, "REJECT_ROOT_NODE"));
            l.Add(CadcStage15UnifiedConfig.Density("C18_NearZeroGradient", 18, P(0.60f, 0.50f, 0.50f, 0.17f, 1e-5f), 118, 0.5f, 0.10f, 0, 1, "REJECT_GRADIENT"));
            l.Add(CadcStage15UnifiedConfig.Density("C19_MultipleRootsShell", 19, P(0.71f, 0.50f, 0.50f, 0.13f, 0.022f), 119, 0.5f, 0.044f, 0, 1, "ACCEPT"));
            l.Add(CadcStage15UnifiedConfig.Density("C20_UndersampledHighFreq", 20, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 1.0f, 0f, 4f), 120, 8.0f, 0.10f, 0, 1, "REJECT_UNDERSAMPLED"));
            l.Add(CadcStage15UnifiedConfig.Density("C21_ThinShellBelowThreshold", 21, P(0.71f, 0.50f, 0.50f, 0.13f, 0.012f), 121, 0.5f, 0.024f, 0, 1, "REJECT_THIN_FEATURE"));
            l.Add(CadcStage15UnifiedConfig.Density("C22_SphereUniformL6", 1, P(0.70f, 0.50f, 0.50f, 0.11f), 122, 0.17f, 0.17f, 0, 1, "ACCEPT_L6_ONLY"));
            l.Add(CadcStage15UnifiedConfig.Density("C23_SphereUniformL5", 1, P(0.28f, 0.50f, 0.50f, 0.13f), 123, 0.17f, 0.17f, 0, 1, "ACCEPT_L5_ONLY"));
            l.Add(CadcStage15UnifiedConfig.Density("C24_SphereMixedL5L6", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 124, 0.17f, 0.17f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage15UnifiedConfig.Density("C25_NoisySphereMixedL5L6", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.30f, 0f, 3f), 125, 1.20f, 0.10f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage15UnifiedConfig.Density("C26_TunnelMixedL5L6", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 126, 0.5f, 0.08f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage15UnifiedConfig.Density("C27_MultipleSheetsMixedL5L6", 19, P(0.54f, 0.50f, 0.50f, 0.13f, 0.022f), 127, 0.5f, 0.044f, 0, 1, "ACCEPT_MIXED"));
            return l;
        }

        private static string RootDir()
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        }

        [Test]
        public void CadcStage15_C10_Reproduction()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage15ReproEvidence();
            using (var runner = new CadcStage15UnifiedRunner())
            {
                var r = runner.Build(OriginalC10(0));
                ev.Results.Add(r);
                Debug.Log("[S15 C10] flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " arcs=" + r.FaceArcs.Count +
                    " patches=" + r.PatchVerts.Count + " polys=" + r.Polys.Count + " v=" + r.AcceptedVertexCount +
                    " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash + " raw=" + r.RawTopologyHash);
            }
            File.WriteAllText(Path.Combine(dir, "stage15_c10_raw.json"), JsonUtility.ToJson(ev, true));
        }

        [Test]
        public void CadcStage15_FieldMatrix()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage15MatrixEvidence();
            using (var runner = new CadcStage15UnifiedRunner())
            {
                foreach (var c in MatrixConfigs())
                {
                    var r = runner.Build(c);
                    ev.Results.Add(r);
                    Debug.Log("[S15 MATRIX] " + c.Name + " flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " arcs=" + r.FaceArcs.Count +
                        " patches=" + r.PatchVerts.Count + " v=" + r.AcceptedVertexCount + " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash);
                }
            }
            File.WriteAllText(Path.Combine(dir, "stage15_field_matrix_raw.json"), JsonUtility.ToJson(ev, true));
        }
        [Test]
        public void CadcStage15_C10_ReverseTraversal()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage15ReproEvidence();
            using (var runner = new CadcStage15UnifiedRunner())
            {
                var r = runner.Build(OriginalC10(1));
                ev.Results.Add(r);
                Debug.Log("[S15 C10 REV] flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " arcs=" + r.FaceArcs.Count +
                    " patches=" + r.PatchVerts.Count + " polys=" + r.Polys.Count + " v=" + r.AcceptedVertexCount +
                    " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash + " raw=" + r.RawTopologyHash);
            }
            File.WriteAllText(Path.Combine(dir, "stage15_c10_reverse_raw.json"), JsonUtility.ToJson(ev, true));
        }

        [Test]
        public void CadcStage15_C10_PatchCapacityOverflow()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage15ReproEvidence();
            using (var runner = new CadcStage15UnifiedRunner())
            {
                var c = OriginalC10(0); c.PatchCap = 1;
                var r = runner.Build(c);
                ev.Results.Add(r);
                Debug.Log("[S15 C10 CAP] flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " arcs=" + r.FaceArcs.Count +
                    " patches=" + r.PatchVerts.Count + " polys=" + r.Polys.Count + " v=" + r.AcceptedVertexCount +
                    " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash);
            }
            File.WriteAllText(Path.Combine(dir, "stage15_c10_capacity_raw.json"), JsonUtility.ToJson(ev, true));
        }

        [Test]
        public void CadcStage15_ValidatorNegativeMutations()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage15NegativeEvidence();
            var h = new CadcStage15GpuValidatorHarness();
            ev.GpuResults.AddRange(h.RunAll());
            File.WriteAllText(Path.Combine(dir, "stage15_gpu_negative_mutations.json"), JsonUtility.ToJson(ev, true));
            foreach (var r in ev.GpuResults) Debug.Log("[S15 NEG] " + r.Name + " detected=" + r.Detected + " flags=" + r.RegionFlags);
        }

        [Test]
        public void CadcStage15_C10_DensitySlicesGPU()
        {
            string dir = Path.Combine(RootDir(), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage15", "evidence");
            Directory.CreateDirectory(dir);
            var c = OriginalC10(0);
            var ev = new CadcStage15DensityEvidence { Name = c.Name, Family = c.Family, Seed = c.Seed, P = (float[])c.P.Clone(), MaxFrequency = c.MaxFrequency, MinThickness = c.MinThickness };
            using (var runner = new CadcStage15UnifiedRunner())
            {
                int N = 32;
                for (int plane = 0; plane < 3; plane++)
                {
                    var xyz = new float[N * N * 3];
                    for (int iy = 0; iy < N; iy++)
                    {
                        for (int ix = 0; ix < N; ix++)
                        {
                            float u = ix / (float)(N - 1), v = iy / (float)(N - 1);
                            int p = (iy * N + ix) * 3;
                            if (plane == 0) { xyz[p] = u; xyz[p + 1] = 0.5f; xyz[p + 2] = v; }
                            else if (plane == 1) { xyz[p] = u; xyz[p + 1] = v; xyz[p + 2] = 0.5f; }
                            else { xyz[p] = 0.6f; xyz[p + 1] = u; xyz[p + 2] = v; }
                        }
                    }
                    var sd = runner.SampleDensity(c, xyz);
                    var sl = new CadcStage15DensitySlice { Name = c.Name, Plane = plane == 0 ? "y=0.5" : (plane == 1 ? "z=0.5" : "x=0.6"), Size = N, Lo = 0f, Hi = 1f, Fixed = plane == 0 ? 0.5f : (plane == 1 ? 0.5f : 0.6f) };
                    sl.Values.AddRange(sd.Values); sl.Sheets.AddRange(sd.Sheets);
                    ev.Slices.Add(sl);
                    ev.Bindings.AddRange(sd.Bindings);
                    ev.MaxUavBound = Math.Max(ev.MaxUavBound, sd.MaxUavBound);
                    ev.DispatchCount += sd.DispatchCount;
                }
            }
            File.WriteAllText(Path.Combine(dir, "stage15_c10_density_slices.json"), JsonUtility.ToJson(ev, true));
            Debug.Log("[S15 DENSITY] slices=" + ev.Slices.Count + " dispatch=" + ev.DispatchCount);
        }

    }
}
