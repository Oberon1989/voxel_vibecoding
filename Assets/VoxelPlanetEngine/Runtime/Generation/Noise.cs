using System;

namespace VoxelPlanetEngine.Generation
{
    /// <summary>
    /// CPU reference implementation of the GPU noise library in
    /// Resources/Shaders/Common/PlanetCommon.hlsl. Operation order matches the HLSL
    /// line by line so both paths produce the same planet: the GPU path is authoritative,
    /// this exists for the compute fallback, for geometry tests and for physics queries.
    /// </summary>
    public static class Noise
    {
        /// <summary>PCG3D mix. Integer-only, therefore identical on every GPU vendor.</summary>
        public static UInt3 PcgHash3(UInt3 v)
        {
            unchecked
            {
                uint x = v.X * 1664525u + 1013904223u;
                uint y = v.Y * 1664525u + 1013904223u;
                uint z = v.Z * 1664525u + 1013904223u;

                x += y * z;
                y += z * x;
                z += x * y;

                x ^= x >> 16;
                y ^= y >> 16;
                z ^= z >> 16;

                x += y * z;
                y += z * x;
                z += x * y;

                return new UInt3(x, y, z);
            }
        }

        public static float HashToUnit(uint h) => (h >> 8) * (1.0f / 16777216.0f);

        public static UInt3 CellSeed(Int3 cell, int seed)
        {
            unchecked
            {
                uint ux = (uint)cell.X;
                uint uy = (uint)cell.Y;
                uint uz = (uint)cell.Z;
                uint s = (uint)seed;
                ux ^= s * 0x9E3779B1u;
                uy ^= s * 0x85EBCA77u;
                uz ^= s * 0xC2B2AE3Du;
                return PcgHash3(new UInt3(ux, uy, uz));
            }
        }

        public static float Hash01(Int3 cell, int seed) => HashToUnit(CellSeed(cell, seed).X);

        public static Float3 Hash3(Int3 cell, int seed)
        {
            UInt3 h = PcgHash3(CellSeed(cell, seed));
            return new Float3(HashToUnit(h.X), HashToUnit(h.Y), HashToUnit(h.Z));
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Saturate(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            float denom = edge1 - edge0;
            float t = denom != 0f ? Saturate((x - edge0) / denom) : 0f;
            return t * t * (3f - 2f * t);
        }

        public static float ValueNoise3D(Float3 p, int seed)
        {
            float pfx = MathF.Floor(p.X);
            float pfy = MathF.Floor(p.Y);
            float pfz = MathF.Floor(p.Z);
            int icx = (int)pfx;
            int icy = (int)pfy;
            int icz = (int)pfz;
            float fx = p.X - pfx;
            float fy = p.Y - pfy;
            float fz = p.Z - pfz;

            float wx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            float wy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            float wz = fz * fz * fz * (fz * (fz * 6f - 15f) + 10f);

            float c000 = Hash01(new Int3(icx, icy, icz), seed);
            float c100 = Hash01(new Int3(icx + 1, icy, icz), seed);
            float c010 = Hash01(new Int3(icx, icy + 1, icz), seed);
            float c110 = Hash01(new Int3(icx + 1, icy + 1, icz), seed);
            float c001 = Hash01(new Int3(icx, icy, icz + 1), seed);
            float c101 = Hash01(new Int3(icx + 1, icy, icz + 1), seed);
            float c011 = Hash01(new Int3(icx, icy + 1, icz + 1), seed);
            float c111 = Hash01(new Int3(icx + 1, icy + 1, icz + 1), seed);

            float x00 = Lerp(c000, c100, wx);
            float x10 = Lerp(c010, c110, wx);
            float x01 = Lerp(c001, c101, wx);
            float x11 = Lerp(c011, c111, wx);
            float y0 = Lerp(x00, x10, wy);
            float y1 = Lerp(x01, x11, wy);
            return Lerp(y0, y1, wz);
        }

        public static float Fbm(Float3 p, int octaves, float gain, float lacunarity, int seed)
        {
            float amp = 1f;
            float sum = 0f;
            float norm = 0f;
            Float3 q = p;
            int oct = Math.Max(octaves, 1);
            for (int i = 0; i < oct; i++)
            {
                sum += amp * (ValueNoise3D(q, seed + i * 17) * 2f - 1f);
                norm += amp;
                amp *= gain;
                q *= lacunarity;
            }
            return sum / MathF.Max(norm, 1e-6f);
        }

        public static float Ridged(Float3 p, int octaves, int seed)
        {
            float amp = 0.5f;
            float sum = 0f;
            float norm = 0f;
            Float3 q = p;
            int oct = Math.Max(octaves, 1);
            for (int i = 0; i < oct; i++)
            {
                float n = 1f - MathF.Abs(ValueNoise3D(q, seed + i * 31) * 2f - 1f);
                n *= n;
                sum += n * amp;
                norm += amp;
                amp *= 0.5f;
                q = q * 2f + new Float3(1.7f, 1.7f, 1.7f);
            }
            return sum / MathF.Max(norm, 1e-6f);
        }

        /// <summary>Two nearest jittered cell features. Cell iteration order matches the shader.</summary>
        public static void VoronoiF1F2(Float3 p, int seed, out float f1, out float f2)
        {
            float pfx = MathF.Floor(p.X);
            float pfy = MathF.Floor(p.Y);
            float pfz = MathF.Floor(p.Z);
            int bx = (int)pfx;
            int by = (int)pfy;
            int bz = (int)pfz;
            float fx = p.X - pfx;
            float fy = p.Y - pfy;
            float fz = p.Z - pfz;

            f1 = 1e9f;
            f2 = 1e9f;

            for (int z = -1; z <= 1; z++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        Float3 feature = Hash3(new Int3(bx + x, by + y, bz + z), seed);
                        float dx = x + feature.X - fx;
                        float dy = y + feature.Y - fy;
                        float dz = z + feature.Z - fz;
                        float dist = MathF.Sqrt(dx * dx + dy * dy + dz * dz);

                        if (dist < f1)
                        {
                            f2 = f1;
                            f1 = dist;
                        }
                        else if (dist < f2)
                        {
                            f2 = dist;
                        }
                    }
                }
            }
        }

        public static float Hash01ParityCheck(int seed, int count)
        {
            // Small deterministic digest used by tests to detect accidental changes to
            // the hash sequence without depending on any particular sample value.
            unchecked
            {
                uint acc = 2166136261u;
                for (int i = 0; i < count; i++)
                {
                    float h = Hash01(new Int3(i, i * 3 + 1, -i), seed);
                    uint bits = (uint)System.BitConverter.SingleToInt32Bits(h);
                    acc = (acc ^ bits) * 16777619u;
                }
                return acc * (1.0f / 4294967296.0f);
            }
        }
    }
}
