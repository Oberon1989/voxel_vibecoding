using UnityEngine;

namespace VoxelTerrainDelivery.PlayableDemo
{
    /// <summary>
    /// Fixed-demo collision approximation. It evaluates the same scalar density
    /// parameters as VoxelTerrainGpu.compute on the CPU for local capsule probes.
    /// It does not generate mesh topology and does not read back GPU mesh buffers.
    /// This is a narrow approximation for the fixed demo region only.
    /// </summary>
    public static class TerrainCollisionField
    {
        public const float PlanetRadius = 25f;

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

        static float SurfaceRadius(Vector3 p)
        {
            float broad = Fbm(p * 0.30f + new Vector3(3.1f, 7.2f, -1.4f));
            float detail = ValueNoise(p.normalized * 5f + new Vector3(-2f, 4f, 1f));
            float cliffT = Mathf.Clamp01((p.z + 5.5f) / 1.6f);
            float cliff = cliffT * cliffT * (3f - 2f * cliffT);
            return PlanetRadius + 1.9f * cliff + 2.3f * (broad - 0.5f) + 0.75f * (detail - 0.5f);
        }

        static float SmoothMax(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (a - b) / k);
            return Mathf.Lerp(b, a, h) + k * h * (1f - h);
        }

        public static float Density(Vector3 p)
        {
            float r = p.magnitude;
            float rad = SurfaceRadius(p);
            float baseValue = r - rad;

            float xc = 0.63f;
            float yt = Mathf.Sqrt(Mathf.Max(PlanetRadius * PlanetRadius - xc * xc - p.z * p.z, 1f));
            float ezp = (p.z + 4.6f) / 1.25f;
            float ezm = (p.z - 4.6f) / 1.25f;
            float rise = 2.55f * Mathf.Exp(-(ezp * ezp)) + 2.55f * Mathf.Exp(-(ezm * ezm));
            float yc = yt - 2.55f + rise;
            float dx = p.x - xc;
            float dy = p.y - yc;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float tubeRadius = 1.15f + 0.10f * ValueNoise(p * 0.80f + new Vector3(7.3f, 7.3f, 7.3f));
            float carve1 = tubeRadius - dist;

            float ex = (p.x - 0.63f) / 2.0f;
            float ey = (p.y - 24.45f) / 0.95f;
            float ez = (p.z + 4.9f) / 1.5f;
            float carve2 = (1f - Mathf.Sqrt(ex * ex + ey * ey + ez * ez)) * 1.4f;

            float sx = (p.x + 3.4f) / 2.2f;
            float sy = (p.y - 23.25f) / 0.85f;
            float sz = (p.z + 1.0f) / 2.0f;
            float carve3 = (1f - Mathf.Sqrt(sx * sx + sy * sy + sz * sz)) * 1.4f;

            float carve = Mathf.Max(Mathf.Max(carve1, carve2), carve3);
            carve -= 0.06f * (ValueNoise(p * 1.05f + new Vector3(1.7f, 8.1f, 4.4f)) - 0.5f);
            float field = SmoothMax(baseValue, carve, 0.35f);

            float bx = (p.x - 0.63f) / 2.35f;
            float by = (p.y - 25.55f) / 0.55f;
            float bz = (p.z + 4.15f) / 1.05f;
            float brow = (Mathf.Sqrt(bx * bx + by * by + bz * bz) - 1f) * 1.1f;
            return Mathf.Min(field, brow);
        }

        public static Vector3 Gradient(Vector3 p, float e = 0.05f)
        {
            float gx = Density(p + new Vector3(e, 0f, 0f)) - Density(p - new Vector3(e, 0f, 0f));
            float gy = Density(p + new Vector3(0f, e, 0f)) - Density(p - new Vector3(0f, e, 0f));
            float gz = Density(p + new Vector3(0f, 0f, e)) - Density(p - new Vector3(0f, 0f, e));
            Vector3 g = new Vector3(gx, gy, gz);
            return g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.up;
        }

        /// <summary>Radial surface lookup for a safe surface spawn. Direction points outward from the planet center.</summary>
        public static bool FindSurfaceRadial(Vector3 outwardDirection, out Vector3 point, out Vector3 normal)
        {
            Vector3 dir = outwardDirection.normalized;
            float rAir = 45f;
            float rSolid = 0f;
            bool found = false;
            for (float r = 45f; r > 4f; r -= 0.04f)
            {
                if (Density(dir * r) < 0f)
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
                if (Density(dir * mid) < 0f) rSolid = mid;
                else rAir = mid;
            }
            float rr = 0.5f * (rAir + rSolid);
            point = dir * rr;
            normal = Gradient(point);
            return true;
        }
    }
}
