using System;

namespace VoxelPlanetEngine.Generation
{
    /// <summary>
    /// CPU reference implementation of the unified density field
    /// (Resources/Shaders/Common/PlanetCommon.hlsl, <c>SampleDensity</c>).
    ///
    /// Used for:
    ///  * the compute-shader fallback on unsupported GPUs,
    ///  * automated geometry tests that need ground truth without a GPU,
    ///  * physics queries that must run on the CPU.
    ///
    /// Sign convention: density > 0 is solid, density &lt; 0 is air. Always evaluated in
    /// planet space, never in camera-relative space.
    /// </summary>
    public static class PlanetDensityCpu
    {
        /// <summary>Elevation above the reference radius in metres. Mirrors <c>PlanetElevation</c>.</summary>
        public static float Elevation(in PlanetParameters p, Float3 dir)
        {
            int seed = p.Seed;

            Float3 pd = dir * MathF.Max(p.ContinentScale, 1e-3f);
            Float3 warp = new Float3(
                Noise.Fbm(pd + new Float3(11.3f, 3.7f, 7.1f), 3, 0.5f, 2f, seed + 11),
                Noise.Fbm(pd + new Float3(21.9f, 17.2f, 5.5f), 3, 0.5f, 2f, seed + 23),
                Noise.Fbm(pd + new Float3(31.1f, 9.4f, 27.8f), 3, 0.5f, 2f, seed + 37));
            Float3 wpd = pd + warp * p.WarpStrength;

            float continent = Noise.Fbm(wpd, p.PlanetOctaves, 0.5f, 2f, seed);
            float landMask = Noise.SmoothStep(-0.06f, 0.28f, continent);

            float elevation = p.SurfaceHeight + p.ContinentAmplitude * continent * landMask;

            float ridged = Noise.Ridged(dir * MathF.Max(p.RegionalScale, 1e-3f), p.RegionalOctaves, seed + 101);
            elevation += p.MountainAmplitude * ridged * ridged * landMask;

            Noise.VoronoiF1F2(dir * MathF.Max(p.LocalScale, 1e-3f) * 1.5f, seed + 211, out float vf1, out float vf2);
            float border = Saturate(1f - (vf2 - vf1) * 12f);
            elevation -= p.LocalAmplitude * 0.5f * border * landMask;

            elevation += p.LocalAmplitude * 0.25f *
                         Noise.Fbm(dir * MathF.Max(p.LocalScale, 1e-3f), p.LocalOctaves, 0.5f, 2f, seed + 307) * landMask;

            if (p.EnableOceans)
            {
                elevation = MathF.Max(elevation, p.SeaLevel);
            }

            return elevation;
        }

        /// <summary>The unified density field. Mirrors <c>SampleDensity</c>.</summary>
        public static float SampleDensity(in PlanetParameters p, Float3 worldPos)
        {
            Float3 rel = worldPos - new Float3((float)p.CenterX, (float)p.CenterY, (float)p.CenterZ);
            float r = MathF.Sqrt(MathF.Max(rel.LengthSquared, 1e-12f));
            Float3 dir = rel / MathF.Max(r, 1e-6f);

            float surfaceR = p.Radius + Elevation(p, dir);
            float sdf = r - surfaceR;

            float voxel = MathF.Max(p.VoxelSize, 1e-3f);

            if (p.EnableOverhangs && p.OverhangAmplitude > 0f)
            {
                float band = 1f - Saturate(MathF.Abs(sdf) / MathF.Max(voxel * 24f, 1e-3f));
                band *= band;
                Float3 np = rel * (1f / MathF.Max(p.OverhangScale, 1e-3f));
                float n = Noise.Fbm(np + new Float3(5.1f, 13.7f, 2.9f), 3, 0.5f, 2f, p.Seed + 401);
                sdf += n * band * p.OverhangAmplitude;
            }

            if (p.EnableCaves)
            {
                float depth = -sdf;
                if (depth > 0f)
                {
                    Float3 cp = rel * (1f / MathF.Max(p.CaveScale, 1e-3f)) + new Float3(17.3f, 7.9f, 31.1f);

                    float worm = Noise.Fbm(cp, 3, 0.5f, 2f, p.Seed + 501);
                    float tunnel = Saturate(1f - MathF.Abs(worm) / MathF.Max(p.CaveThreshold, 1e-4f));
                    tunnel *= tunnel;

                    float cham = Noise.Fbm(cp * 0.5f + new Float3(37.1f, 11.4f, 7.7f), 3, 0.5f, 2f, p.Seed + 613);
                    float chamber = Noise.SmoothStep(0.30f, 0.60f, cham);

                    // Must match PlanetCommon.hlsl: crust guard of ~1.5 voxels.
                    float depthMask = Noise.SmoothStep(0f, voxel * 1.5f, depth);
                    float carve = MathF.Max(tunnel, chamber) * depthMask * Saturate(p.Caveness);
                    sdf += carve * MathF.Max(p.CaveAmplitude, 0f);
                }
            }

            return -sdf;
        }

        /// <summary>Analytic gradient via central differences. Mirrors <c>SampleDensityGradient</c>.</summary>
        public static Float3 SampleGradient(in PlanetParameters p, Float3 worldPos, float eps)
        {
            float e = MathF.Max(eps, 1e-4f);
            var dx = new Float3(e, 0f, 0f);
            var dy = new Float3(0f, e, 0f);
            var dz = new Float3(0f, 0f, e);

            float gx = SampleDensity(p, worldPos + dx) - SampleDensity(p, worldPos - dx);
            float gy = SampleDensity(p, worldPos + dy) - SampleDensity(p, worldPos - dy);
            float gz = SampleDensity(p, worldPos + dz) - SampleDensity(p, worldPos - dz);
            return new Float3(gx, gy, gz) / (2f * e);
        }

        /// <summary>
        /// Fills a density grid exactly like the <c>SampleDensityGrid</c> kernel:
        /// linear index x + nx * (y + ny * z), origin + index * voxelSize.
        /// </summary>
        public static void SampleGrid(in PlanetParameters p, Float3 origin, float voxelSize,
            int nx, int ny, int nz, float[] density)
        {
            if (density == null || density.Length < nx * ny * nz)
            {
                throw new ArgumentException($"Density array must hold at least {nx * ny * nz} samples.", nameof(density));
            }

            for (int z = 0; z < nz; z++)
            {
                for (int y = 0; y < ny; y++)
                {
                    int rowBase = nx * (y + ny * z);
                    for (int x = 0; x < nx; x++)
                    {
                        Float3 pos = origin + new Float3(x, y, z) * voxelSize;
                        density[rowBase + x] = SampleDensity(p, pos);
                    }
                }
            }
        }

        /// <summary>
        /// Grid gradients with the same border handling as the <c>ComputeGradients</c>
        /// kernel: central differences inside, one-sided on the border. Output is
        /// interleaved (gx, gy, gz, density) per sample.
        /// </summary>
        public static void ComputeGridGradients(float[] density, int nx, int ny, int nz, float voxelSize, float[] gradientOut)
        {
            int total = nx * ny * nz;
            if (gradientOut == null || gradientOut.Length < total * 4)
            {
                throw new ArgumentException("Gradient array must hold 4 floats per sample.", nameof(gradientOut));
            }

            float inv = 1f / MathF.Max(voxelSize, 1e-4f);

            for (int z = 0; z < nz; z++)
            {
                for (int y = 0; y < ny; y++)
                {
                    for (int x = 0; x < nx; x++)
                    {
                        int index = x + nx * (y + ny * z);
                        float d = density[index];

                        int xm = Math.Max(x - 1, 0), xp = Math.Min(x + 1, nx - 1);
                        float gx = (density[xp + nx * (y + ny * z)] - density[xm + nx * (y + ny * z)]) / (xp - xm) * inv;

                        int ym = Math.Max(y - 1, 0), yp = Math.Min(y + 1, ny - 1);
                        float gy = (density[x + nx * (yp + ny * z)] - density[x + nx * (ym + ny * z)]) / (yp - ym) * inv;

                        int zm = Math.Max(z - 1, 0), zp = Math.Min(z + 1, nz - 1);
                        float gz = (density[x + nx * (y + ny * zp)] - density[x + nx * (y + ny * zm)]) / (zp - zm) * inv;

                        int o = index * 4;
                        gradientOut[o + 0] = gx;
                        gradientOut[o + 1] = gy;
                        gradientOut[o + 2] = gz;
                        gradientOut[o + 3] = d;
                    }
                }
            }
        }

        static float Saturate(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
