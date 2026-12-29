using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage13C10Exp
{
    [Serializable]
    public sealed class CadcStage13C10DensityMatrixEvidence
    {
        public string Stage = "Stage13C10_C5_Matrix";
        public List<CadcStage13C10UnifiedResult> Results = new List<CadcStage13C10UnifiedResult>();
    }

    public sealed class CadcStage13C10DensityMatrixTests
    {
        private static float[] P(params float[] values)
        {
            var p = new float[32];
            for (int i = 0; i < values.Length && i < 32; i++) p[i] = values[i];
            return p;
        }

        public static List<CadcStage13C10UnifiedConfig> MatrixConfigs()
        {
            var l = new List<CadcStage13C10UnifiedConfig>();
            // Group A: basic geometry
            l.Add(CadcStage13C10UnifiedConfig.Density("C01_Sphere", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 101, 0.17f, 0.17f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C02_SphereLowNoise", 2, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.30f, 0f, 1f), 102, 0.30f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C03_SphereMediumNoise", 3, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.60f, 0f, 1f), 103, 0.60f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C04_SphereHighNoise", 4, P(0.60f, 0.50f, 0.50f, 0.17f, 0.015f, 1.00f, 0f, 1f), 104, 1.00f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C05_SphereCombinedNoise", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.025f, 0.30f, 0f, 3f), 105, 1.20f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C06_HighAmplitudeNoise", 6, P(0.60f, 0.50f, 0.50f, 0.17f, 0.07f, 0.30f, 0f, 1f), 106, 0.30f, 0.10f, 0, 1, "ACCEPT"));
            // Group B: complex geometry
            l.Add(CadcStage13C10UnifiedConfig.Density("C07_BoundedSharpTransition", 7, P(0.60f, 0.50f, 0.50f, 0.16f, 0.06f, 0.07f, 0.72f, 0.50f, 0.50f), 107, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C08_Tunnel", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 108, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C09_Cave", 9, P(0.5625f, 0.50f, 0.50f, 0.22f, 0.60f, 0.50f, 0.50f, 0.06f, 0.45f), 109, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C10_IntersectingTunnels", 10, P(0.60f, 0.50f, 0.50f, 0.20f, 0.60f, 0.50f, 0.040f, 0.42f, 0.60f, 0.50f, 0.040f, 0.42f), 110, 0.5f, 0.08f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C11_ThinWall", 11, P(0f, 0f, 1f, 0.50f, 0.070f), 111, 0.5f, 0.14f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C12_ThinWallNoise", 12, P(0f, 0f, 1f, 0.50f, 0.070f, 0.015f, 0.40f, 0f, 1f), 112, 0.40f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C13_Overhang", 13, P(0.55f, 0.47f, 0.50f, 0.15f, 0.57f, 0.60f, 0.50f, 0.085f, 0.015f), 113, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C14_MultipleComponents", 14, P(0.35f, 0.50f, 0.50f, 0.16f, 0.78f, 0.50f, 0.50f, 0.12f, 0f, 0f, 0f, 0f), 114, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            // Group C: numerical robustness
            l.Add(CadcStage13C10UnifiedConfig.Density("C15_NearZeroPositive", 15, P(0f, 0f, 1f, 0.5001f), 115, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C16_NearZeroNegative", 16, P(0f, 0f, 1f, 0.4999f), 116, 0.5f, 0.10f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C17_ExactZeroNode", 17, P(0f, 0f, 1f, 0.5f), 117, 0.5f, 0.10f, 0, 1, "REJECT_ROOT_NODE"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C18_NearZeroGradient", 18, P(0.60f, 0.50f, 0.50f, 0.17f, 1e-5f), 118, 0.5f, 0.10f, 0, 1, "REJECT_GRADIENT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C19_MultipleRootsShell", 19, P(0.71f, 0.50f, 0.50f, 0.13f, 0.022f), 119, 0.5f, 0.044f, 0, 1, "ACCEPT"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C20_UndersampledHighFreq", 20, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 1.0f, 0f, 4f), 120, 8.0f, 0.10f, 0, 1, "REJECT_UNDERSAMPLED"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C21_ThinShellBelowThreshold", 21, P(0.71f, 0.50f, 0.50f, 0.13f, 0.012f), 121, 0.5f, 0.024f, 0, 1, "REJECT_THIN_FEATURE"));
            // Group D: LOD
            l.Add(CadcStage13C10UnifiedConfig.Density("C22_SphereUniformL6", 1, P(0.70f, 0.50f, 0.50f, 0.11f), 122, 0.17f, 0.17f, 0, 1, "ACCEPT_L6_ONLY"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C23_SphereUniformL5", 1, P(0.28f, 0.50f, 0.50f, 0.13f), 123, 0.17f, 0.17f, 0, 1, "ACCEPT_L5_ONLY"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C24_SphereMixedL5L6", 1, P(0.60f, 0.50f, 0.50f, 0.17f), 124, 0.17f, 0.17f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C25_NoisySphereMixedL5L6", 5, P(0.60f, 0.50f, 0.50f, 0.17f, 0.02f, 0.30f, 0f, 3f), 125, 1.20f, 0.10f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C26_TunnelMixedL5L6", 8, P(0.60f, 0.50f, 0.50f, 0.19f, 0.60f, 0.50f, 0.050f, 0.45f), 126, 0.5f, 0.08f, 0, 1, "ACCEPT_MIXED"));
            l.Add(CadcStage13C10UnifiedConfig.Density("C27_MultipleSheetsMixedL5L6", 19, P(0.54f, 0.50f, 0.50f, 0.13f, 0.022f), 127, 0.5f, 0.044f, 0, 1, "ACCEPT_MIXED"));
            return l;
        }

        [Test]
        public void CadcStage13C10Density_FieldMatrix()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dir = Path.Combine(root, "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage13C10", "evidence");
            Directory.CreateDirectory(dir);
            var ev = new CadcStage13C10DensityMatrixEvidence();
            using (var runner = new CadcStage13C10UnifiedRunner())
            {
                foreach (var c in MatrixConfigs())
                {
                    var r = runner.Build(c);
                    ev.Results.Add(r);
                    Debug.Log("[MATRIX] " + c.Name + " flags=" + r.RegionFlags + " roots=" + r.Roots.Count + " v=" + r.AcceptedVertexCount + " t=" + r.AcceptedTriangleCount + " hash=" + r.GeometryHash);
                }
            }
            File.WriteAllText(Path.Combine(dir, "field_matrix_raw.json"), JsonUtility.ToJson(ev, true));
        }
    }
}
