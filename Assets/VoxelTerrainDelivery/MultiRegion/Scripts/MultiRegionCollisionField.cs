using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>
    /// Fixed-demo collision approximation for the multi-region scene. It evaluates
    /// the same deterministic density equations as MultiRegionTerrainGpu.compute on
    /// the CPU for local capsule probes only. It does not build mesh topology and
    /// does not read back GPU mesh buffers.
    /// </summary>
    public static class MultiRegionCollisionField
    {
        public const float PlanetRadius = 25f;
        public const float RegionSizeXZ = 8f;
        public const float RegionSizeY = 16f;
        public static readonly Vector3 PMin = new Vector3(-12f, 14f, -12f);
        public static readonly Vector3 PMax = new Vector3(12f, 30f, 12f);

        static readonly Vector3 SeedBroad = new Vector3(3.1f, 7.2f, -1.4f);
        static readonly Vector3 SeedDetail = new Vector3(-2.0f, 4.0f, 1.0f);
        static readonly Vector3 SeedHigh = new Vector3(11.7f, -5.3f, 2.9f);
        static readonly Vector3 SeedOct3 = new Vector3(5.3f, 1.7f, 8.9f);
        static readonly Vector3 SeedCave = new Vector3(7.3f, 7.3f, 7.3f);

        static float Frac(float x) { return x - Mathf.Floor(x); }

        static Vector3 Frac(Vector3 p)
        {
            return new Vector3(Frac(p.x), Frac(p.y), Frac(p.z));
        }

        static float Hash31(Vector3 p)
        {
            p = Frac(p * 0.1031f);
            float d = Vector3.Dot(p, new Vector3(p.y, p.z, p.x) + new Vector3(33.33f, 33.33f, 33.33f));
            p += new Vector3(d, d, d);
            return Frac((p.x + p.y) * p.z);
        }

        static float ValueNoise(Vector3 p)
        {
            Vector3 i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z));
            Vector3 f = Frac(p);
            f = new Vector3(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y), f.z * f.z * (3f - 2f * f.z));

            float n000 = Hash31(i + new Vector3(0f, 0f, 0f));
            float n100 = Hash31(i + new Vector3(1f, 0f, 0f));
            float n010 = Hash31(i + new Vector3(0f, 1f, 0f));
            float n110 = Hash31(i + new Vector3(1f, 1f, 0f));
            float n001 = Hash31(i + new Vector3(0f, 0f, 1f));
            float n101 = Hash31(i + new Vector3(1f, 0f, 1f));
            float n011 = Hash31(i + new Vector3(0f, 1f, 1f));
            float n111 = Hash31(i + new Vector3(1f, 1f, 1f));

            float x00 = Mathf.Lerp(n000, n100, f.x);
            float x10 = Mathf.Lerp(n010, n110, f.x);
            float x01 = Mathf.Lerp(n001, n101, f.x);
            float x11 = Mathf.Lerp(n011, n111, f.x);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, f.y), Mathf.Lerp(x01, x11, f.y), f.z);
        }

        static float Fbm(Vector3 p)
        {
            float n = 0.64f * ValueNoise(p);
            n += 0.36f * ValueNoise(p * 2f + new Vector3(17.1f, 9.2f, 3.7f));
            return n;
        }



        static float SmoothMax(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (a - b) / k);
            return Mathf.Lerp(b, a, h) + k * h * (1f - h);
        }

        public const float FilterMinSamplesPerWavelength = 4.5f;

        /// <summary>
        /// Low-pass policy for the non-Original detail presets: keep a world-space
        /// noise band only when the sampling step has at least 4.5 samples per
        /// lattice wavelength. filterLod &lt; 0 disables filtering (collision and
        /// Original preset stay on the unfiltered field).
        /// </summary>
        public static float BandGain(int noisePreset, float freq, int filterLod)
        {
            if (noisePreset <= MultiRegionNoisePresets.Original || filterLod < 0) return 1f;
            int fl = Mathf.Clamp(filterLod, 0, 2);
            float h = MultiRegionConfigurations.LodStep(fl);
            float samplesPerWave = 1f / (h * freq);
            return samplesPerWave >= FilterMinSamplesPerWavelength - 1e-4f ? 1f : 0f;
        }

        /// <summary>
        /// Coarsest LOD among all regions that contain p as a lattice node.
        /// Mirrors FilterLodForNode in MultiRegionTerrainGpu.compute so shared
        /// region/LOD boundary nodes evaluate one identical filtered density.
        /// </summary>
        public static int FilterLodForNode(int[] lods, Vector3 p, int ownLod, int noisePreset)
        {
            if (noisePreset <= MultiRegionNoisePresets.Original || lods == null) return 0;
            int outLod = ownLod;
            for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
            {
                int lr = lods[r];
                float h = MultiRegionConfigurations.LodStep(lr);
                int rx = r % MultiRegionConfigurations.Grid;
                int rz = r / MultiRegionConfigurations.Grid;
                Vector3 origin = PMin + new Vector3(rx * RegionSizeXZ, 0f, rz * RegionSizeXZ);
                Vector3 q = (p - origin) / h;
                float qx = Mathf.Round(q.x), qy = Mathf.Round(q.y), qz = Mathf.Round(q.z);
                if (Mathf.Abs(q.x - qx) > 1e-3f || Mathf.Abs(q.y - qy) > 1e-3f || Mathf.Abs(q.z - qz) > 1e-3f) continue;
                if (qx < -1e-3f || qy < -1e-3f || qz < -1e-3f) continue;
                if (qx > (32 >> lr) + 1e-3f || qy > (64 >> lr) + 1e-3f || qz > (32 >> lr) + 1e-3f) continue;
                outLod = Mathf.Max(outLod, lr);
            }
            return outLod;
        }

        static float SurfaceRadius(int scenario, Vector3 p, int noisePreset, int filterLod)
        {
            if (scenario == MultiRegionScenarios.SmoothSphere) return PlanetRadius;

            Vector3 n = p.normalized;
            float rad;
            if (noisePreset <= MultiRegionNoisePresets.Original)
            {
                // ORIGINAL: exact previous equations.
                float broad = Fbm(p * 0.30f + SeedBroad);
                float detail = ValueNoise(n * 3f + SeedDetail);
                rad = PlanetRadius + 1.2f * (broad - 0.5f) + 0.45f * (detail - 0.5f);

                if (scenario == MultiRegionScenarios.HighAmplitudeNoise)
                {
                    float detail2 = ValueNoise(n * 4f + SeedDetail);
                    float high = ValueNoise(p * 1.2f + SeedHigh);
                    rad = PlanetRadius + 3.2f * (broad - 0.5f) + 1.1f * (detail2 - 0.5f) + 0.6f * (high - 0.5f);
                }
            }
            else
            {
                Vector3 pArg = p * 0.30f + SeedBroad;
                float b1 = ValueNoise(pArg);
                float b2 = ValueNoise(pArg * 2f + new Vector3(17.1f, 9.2f, 3.7f));
                float b3 = ValueNoise(pArg * 4f + SeedOct3);
                float w1 = noisePreset == MultiRegionNoisePresets.Detailed ? 0.52f : 0.42f;
                float w3 = noisePreset == MultiRegionNoisePresets.Detailed ? 0.18f : 0.28f;
                float gOct3 = BandGain(noisePreset, 1.2f, filterLod);
                float broadDev = w1 * (b1 - 0.5f) + 0.30f * (b2 - 0.5f) + w3 * gOct3 * (b3 - 0.5f);
                float detail = ValueNoise(n * 3f + SeedDetail);
                float medFreq = noisePreset == MultiRegionNoisePresets.Detailed ? 6f : 8f;
                float highFreq = noisePreset == MultiRegionNoisePresets.Detailed ? 1.6f : 1.8f;
                float medium = ValueNoise(n * medFreq + SeedDetail);
                float high = ValueNoise(p * highFreq + SeedHigh);
                float gHigh = BandGain(noisePreset, highFreq, filterLod);
                float gHighOrig = BandGain(noisePreset, 1.2f, filterLod);

                if (scenario == MultiRegionScenarios.HighAmplitudeNoise)
                {
                    float detail2 = ValueNoise(n * 4f + SeedDetail);
                    float highOrig = ValueNoise(p * 1.2f + SeedHigh);
                    if (noisePreset == MultiRegionNoisePresets.Detailed)
                        rad = PlanetRadius + 3.4f * broadDev + 1.1f * (detail2 - 0.5f) + 0.75f * gHighOrig * (highOrig - 0.5f)
                            + 0.45f * (medium - 0.5f) + 0.60f * gHigh * (high - 0.5f);
                    else
                        rad = PlanetRadius + 3.8f * broadDev + 1.1f * (detail2 - 0.5f) + 0.90f * gHighOrig * (highOrig - 0.5f)
                            + 0.65f * (medium - 0.5f) + 0.95f * gHigh * (high - 0.5f);
                }
                else if (noisePreset == MultiRegionNoisePresets.Detailed)
                {
                    rad = PlanetRadius + 1.35f * broadDev + 0.45f * (detail - 0.5f)
                        + 0.32f * (medium - 0.5f) + 0.45f * gHigh * (high - 0.5f);
                }
                else
                {
                    rad = PlanetRadius + 1.55f * broadDev + 0.45f * (detail - 0.5f)
                        + 0.60f * (medium - 0.5f) + 0.90f * gHigh * (high - 0.5f);
                }
            }

            if (scenario == MultiRegionScenarios.SurfaceApproachesLodCorner)
            {
                float dx = p.x + 4f;
                float dz = p.z + 4f;
                rad += 1.4f * Mathf.Exp(-(dx * dx + dz * dz) / (2f * 1.2f * 1.2f));
            }
            return rad;
        }

        public static float Density(int scenario, Vector3 p)
        {
            return Density(scenario, p, MultiRegionNoisePresets.Original);
        }

        public static float Density(int scenario, Vector3 p, int noisePreset)
        {
            return Density(scenario, p, noisePreset, -1);
        }

        public static float Density(int scenario, Vector3 p, int noisePreset, int filterLod)
        {
            float r = p.magnitude;
            float rad = SurfaceRadius(scenario, p, noisePreset, filterLod);
            float baseValue = r - rad;

            if (scenario == MultiRegionScenarios.SmoothSphere ||
                scenario == MultiRegionScenarios.ModerateNoise ||
                scenario == MultiRegionScenarios.HighAmplitudeNoise)
                return baseValue;

            float carve = -1.0e9f;
            if (scenario == MultiRegionScenarios.CaveCrossingBoundary ||
                scenario == MultiRegionScenarios.TunnelDifferentLod ||
                scenario == MultiRegionScenarios.DemoComposite)
            {
                if (scenario == MultiRegionScenarios.CaveCrossingBoundary || scenario == MultiRegionScenarios.DemoComposite)
                {
                    float tubeRadius = 1.0f + 0.08f * (ValueNoise(p * 0.8f + SeedCave) - 0.5f);
                    float dy = p.y - 23.0f;
                    float dz = p.z + 1.5f;
                    carve = Mathf.Max(carve, tubeRadius - Mathf.Sqrt(dy * dy + dz * dz));
                }
                if (scenario == MultiRegionScenarios.TunnelDifferentLod)
                {
                    float tubeRadius = 1.1f + 0.08f * (ValueNoise(p * 0.8f + SeedCave) - 0.5f);
                    float dy = p.y - 24.0f;
                    float dz = p.z - 1.5f;
                    carve = Mathf.Max(carve, tubeRadius - Mathf.Sqrt(dy * dy + dz * dz));
                }
            }

            float field = baseValue;
            if (carve > -1.0e8f) field = SmoothMax(baseValue, carve, 0.35f);

            if (scenario == MultiRegionScenarios.OverhangCrossingBoundary || scenario == MultiRegionScenarios.DemoComposite)
            {
                float oz = scenario == MultiRegionScenarios.DemoComposite ? 1.5f : 0f;
                Vector3 q = new Vector3((p.x + 4f) / 3f, (p.y - 25.2f) / 1f, (p.z - oz) / 1.6f);
                float brow = (q.magnitude - 1f) * 1.1f;
                field = Mathf.Min(field, brow);
            }

            if (scenario == MultiRegionScenarios.ThinFeature)
            {
                float sx = Mathf.Abs(p.x + 4.2f) - 0.25f;
                float sy = Mathf.Max(24f - p.y, p.y - 27f);
                float sz = Mathf.Max(-2f - p.z, p.z - 2f);
                float slab = Mathf.Max(sx, Mathf.Max(sy, sz));
                field = Mathf.Min(field, slab);
            }
            return field;
        }

        public static Vector3 Gradient(int scenario, Vector3 p, float e = 0.05f)
        {
            return Gradient(scenario, p, MultiRegionNoisePresets.Original, e);
        }

        public static Vector3 Gradient(int scenario, Vector3 p, int noisePreset, float e = 0.05f)
        {
            float gx = Density(scenario, p + new Vector3(e, 0f, 0f), noisePreset) - Density(scenario, p - new Vector3(e, 0f, 0f), noisePreset);
            float gy = Density(scenario, p + new Vector3(0f, e, 0f), noisePreset) - Density(scenario, p - new Vector3(0f, e, 0f), noisePreset);
            float gz = Density(scenario, p + new Vector3(0f, 0f, e), noisePreset) - Density(scenario, p - new Vector3(0f, 0f, e), noisePreset);
            Vector3 g = new Vector3(gx, gy, gz);
            return g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.up;
        }

        public static bool FindSurfaceRadial(int scenario, Vector3 outwardDirection, out Vector3 point, out Vector3 normal)
        {
            return FindSurfaceRadial(scenario, outwardDirection, MultiRegionNoisePresets.Original, out point, out normal);
        }

        public static bool FindSurfaceRadial(int scenario, Vector3 outwardDirection, int noisePreset, out Vector3 point, out Vector3 normal)
        {
            Vector3 dir = outwardDirection.normalized;
            float rAir = 45f;
            float rSolid = 0f;
            bool found = false;
            for (float r = 45f; r > 4f; r -= 0.04f)
            {
                if (Density(scenario, dir * r, noisePreset) < 0f)
                {
                    rSolid = r;
                    found = true;
                    break;
                }
                rAir = r;
            }
            if (!found)
            {
                point = dir * PlanetRadius;
                normal = dir;
                return false;
            }
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (rAir + rSolid);
                if (Density(scenario, dir * mid, noisePreset) < 0f) rSolid = mid;
                else rAir = mid;
            }
            float rr = 0.5f * (rAir + rSolid);
            point = dir * rr;
            normal = Gradient(scenario, point, noisePreset);
            return true;
        }
    }
}
