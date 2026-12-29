#ifndef VOXEL_PLANET_COMMON_INCLUDED
#define VOXEL_PLANET_COMMON_INCLUDED

// ===========================================================================
//  Voxel Planet Engine - unified density field
//
//  SIGN CONVENTION
//      density > 0  -> SOLID (inside material)
//      density < 0  -> AIR   (outside)
//      density == 0 -> isosurface (exactly what Dual Contouring extracts)
//
//  The field is a signed *distance* in metres for the base planet (|grad| ~ 1),
//  perturbed by cave/overhang terms. All LOD levels evaluate this same
//  continuous function of planet-space position, therefore the extracted
//  surface is identical for every LOD by construction.
//
//  All members of the structs below are float4/int4 blocks (16 B) so that the
//  C# side (Runtime/GPU/GPUStructs.cs) and HLSL strides always agree. Every
//  StrideBytes constant in GPUStructs.cs is asserted by StructLayoutTests.
// ===========================================================================

struct PlanetDesc
{
    float4 centerRadius;   // xyz: planet centre (planet-space m), w: reference radius (m)
    float4 scaleParams;    // x: voxelSize (m), y: seaLevel (m rel. radius), z: surfaceHeight (m), w: caveAmp (m)
    float4 noiseFreqs;     // x: continent scale, y: regional scale, z: local scale, w: warp scale
    float4 noiseAmps;      // x: continent (m), y: mountains (m), z: local (m), w: overhang (m)
    float4 noiseShape;     // x: caveThreshold (0..1), y: caveness (0..1), z: caveScale (m), w: overhangScale (m)
    int4   ints;           // x: seed, y: planet octaves, z: regional octaves, w: local octaves
    int4   flags;          // x: caves, y: oceans, z: overhangs, w: reserved
    float4 extra;          // x: warpStrength, y: snowLine (m above sea), z: reserved, w: reserved
};

struct DensityGridDesc
{
    float4 originVoxel;    // xyz: grid origin (planet-space m), w: voxel size (m)
    int4   dims;           // xyz: sample counts per axis, w: total sample count (x*y*z)
};

struct VoxelInstance
{
    float4 positionScale;  // xyz: box centre (world m), w: box size (m)
    float4 color;          // rgb: material albedo, a: unused
};

// ---------------------------------------------------------------------------
//  Integer hash (PCG3D style, deterministic on every GPU vendor:
//  only integer multiply/xor/shift with 32-bit wrap-around, no floats).
// ---------------------------------------------------------------------------
uint3 PcgHash3(uint3 v)
{
    v = v * 1664525u + 1013904223u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    return v;
}

float HashToUnit(uint h)
{
    // Top 24 bits -> [0,1) exactly representable in float32.
    return float(h >> 8u) * (1.0 / 16777216.0);
}

uint3 CellSeed(int3 cell, int seed)
{
    uint3 u = asuint(cell);
    u.x ^= (uint)seed * 0x9E3779B1u;
    u.y ^= (uint)seed * 0x85EBCA77u;
    u.z ^= (uint)seed * 0xC2B2AE3Du;
    return PcgHash3(u);
}

float Hash01(int3 cell, int seed)
{
    return HashToUnit(CellSeed(cell, seed).x);
}

float3 Hash3(int3 cell, int seed)
{
    uint3 h = PcgHash3(CellSeed(cell, seed));
    return float3(HashToUnit(h.x), HashToUnit(h.y), HashToUnit(h.z));
}

// ---------------------------------------------------------------------------
//  Value noise / fBm / ridged multifractal / voronoi
// ---------------------------------------------------------------------------
float ValueNoise3D(float3 p, int seed)
{
    float3 pf = floor(p);
    int3 ic = (int3)pf;
    float3 f = p - pf;
    float3 w = f * f * f * (f * (f * 6.0 - 15.0) + 10.0); // quintic smoothing

    float c000 = Hash01(ic + int3(0, 0, 0), seed);
    float c100 = Hash01(ic + int3(1, 0, 0), seed);
    float c010 = Hash01(ic + int3(0, 1, 0), seed);
    float c110 = Hash01(ic + int3(1, 1, 0), seed);
    float c001 = Hash01(ic + int3(0, 0, 1), seed);
    float c101 = Hash01(ic + int3(1, 0, 1), seed);
    float c011 = Hash01(ic + int3(0, 1, 1), seed);
    float c111 = Hash01(ic + int3(1, 1, 1), seed);

    float x00 = lerp(c000, c100, w.x);
    float x10 = lerp(c010, c110, w.x);
    float x01 = lerp(c001, c101, w.x);
    float x11 = lerp(c011, c111, w.x);
    float y0 = lerp(x00, x10, w.y);
    float y1 = lerp(x01, x11, w.y);
    return lerp(y0, y1, w.z);
}

float Fbm3D(float3 p, int octaves, float gain, float lacunarity, int seed)
{
    float amp = 1.0;
    float sum = 0.0;
    float norm = 0.0;
    float3 q = p;
    int oct = max(octaves, 1);
    for (int i = 0; i < oct; ++i)
    {
        sum += amp * (ValueNoise3D(q, seed + i * 17) * 2.0 - 1.0);
        norm += amp;
        amp *= gain;
        q *= lacunarity;
    }
    return sum / max(norm, 1e-6);
}

float Ridged3D(float3 p, int octaves, int seed)
{
    float amp = 0.5;
    float sum = 0.0;
    float norm = 0.0;
    float3 q = p;
    int oct = max(octaves, 1);
    for (int i = 0; i < oct; ++i)
    {
        float n = 1.0 - abs(ValueNoise3D(q, seed + i * 31) * 2.0 - 1.0);
        n *= n;
        sum += n * amp;
        norm += amp;
        amp *= 0.5;
        q = q * 2.0 + 1.7;
    }
    return sum / max(norm, 1e-6);
}

// Returns (F1, F2) distances to the two nearest jittered cell features.
float2 VoronoiF1F2(float3 p, int seed)
{
    float3 pf = floor(p);
    int3 baseCell = (int3)pf;
    float3 f = p - pf;
    float f1 = 1e9;
    float f2 = 1e9;

    for (int z = -1; z <= 1; ++z)
    {
        for (int y = -1; y <= 1; ++y)
        {
            for (int x = -1; x <= 1; ++x)
            {
                int3 off = int3(x, y, z);
                float3 feature = Hash3(baseCell + off, seed);
                float3 d = float3(off) + feature - f;
                float dist = length(d);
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
    return float2(f1, f2);
}

// ---------------------------------------------------------------------------
//  Multi-scale planetary elevation (metres above the reference radius).
//  dir must be the unit direction from the planet centre; the elevation is a
//  pure function of (seed, parameters, dir) -> identical for every LOD/chunk.
// ---------------------------------------------------------------------------
float PlanetElevation(PlanetDesc d, float3 dir)
{
    int seed = d.ints.x;

    // Planet scale: domain-warped fBm -> continents / oceans.
    float3 pd = dir * max(d.noiseFreqs.x, 1e-3);
    float3 warp = float3(
        Fbm3D(pd + float3(11.3, 3.7, 7.1), 3, 0.5, 2.0, seed + 11),
        Fbm3D(pd + float3(21.9, 17.2, 5.5), 3, 0.5, 2.0, seed + 23),
        Fbm3D(pd + float3(31.1, 9.4, 27.8), 3, 0.5, 2.0, seed + 37));
    float3 wpd = pd + warp * d.extra.x;

    float continent = Fbm3D(wpd, d.ints.y, 0.5, 2.0, seed);
    float landMask = smoothstep(-0.06, 0.28, continent);

    float elevation = d.scaleParams.z + d.noiseAmps.x * continent * landMask;

    // Regional scale: ridged multifractal mountain chains.
    float ridged = Ridged3D(dir * max(d.noiseFreqs.y, 1e-3), d.ints.z, seed + 101);
    elevation += d.noiseAmps.y * ridged * ridged * landMask;

    // Regional scale: canyon / basin carving along voronoi cell borders.
    float2 vc = VoronoiF1F2(dir * max(d.noiseFreqs.z, 1e-3) * 1.5, seed + 211);
    float border = saturate(1.0 - (vc.y - vc.x) * 12.0);
    elevation -= d.noiseAmps.z * 0.5 * border * landMask;

    // Local scale: hills and rock detail.
    elevation += d.noiseAmps.z * 0.25 *
                 Fbm3D(dir * max(d.noiseFreqs.z, 1e-3), d.ints.w, 0.5, 2.0, seed + 307) * landMask;

    // Ocean floor is clamped flat at sea level; water itself is a later-stage
    // material pass, the density field stays a single solid surface.
    if (d.flags.y != 0)
    {
        elevation = max(elevation, d.scaleParams.y);
    }

    return elevation;
}

// ---------------------------------------------------------------------------
//  The density field.
// ---------------------------------------------------------------------------
// sampleSize: spacing at which the field is being sampled (cell or node size). Features smaller
// than that cannot be represented, and carving them anyway punches holes into the terrain at
// coarse LOD, so caves/overhangs fade out as the sampling gets coarser.
float SampleDensityLod(PlanetDesc d, float3 worldPos, float sampleSize)
{
    float3 rel = worldPos - d.centerRadius.xyz;
    float r = sqrt(max(dot(rel, rel), 1e-12));
    float3 dir = rel / max(r, 1e-6);

    float surfaceR = d.centerRadius.w + PlanetElevation(d, dir);
    float sdf = r - surfaceR; // > 0 outside (air), < 0 inside (solid)

    float voxel = max(d.scaleParams.x, 1e-3);

    // Overhangs / cliffs: 3D perturbation of the surface confined to a shell so
    // it can fold the surface over itself (non-heightfield geometry).
    float overhangFade = saturate(1.0 - sampleSize / max(d.noiseShape.w * 2.0, 1e-3));
    if (d.flags.z != 0 && d.noiseAmps.w > 0.0 && overhangFade > 1e-3)
    {
        float band = 1.0 - saturate(abs(sdf) / max(voxel * 24.0, 1e-3));
        band *= band;
        float3 np = rel * (1.0 / max(d.noiseShape.w, 1e-3));
        float n = Fbm3D(np + float3(5.1, 13.7, 2.9), 3, 0.5, 2.0, d.ints.x + 401);
        sdf += n * band * d.noiseAmps.w * overhangFade;
    }

    // Caves, tunnels and multi-level chambers: subtract material from the
    // solid interior only (depthMask keeps the surface crust intact).
    float caveFade = saturate(1.0 - sampleSize / max(d.noiseShape.z * 2.0, 1e-3));
    if (d.flags.x != 0 && caveFade > 1e-3)
    {
        float depth = -sdf;
        if (depth > 0.0)
        {
            float3 cp = rel * (1.0 / max(d.noiseShape.z, 1e-3)) + float3(17.3, 7.9, 31.1);

            // Thin iso-sheet of fBm -> connected tunnel network.
            float worm = Fbm3D(cp, 3, 0.5, 2.0, d.ints.x + 501);
            float tunnel = saturate(1.0 - abs(worm) / max(d.noiseShape.x, 1e-4));
            tunnel *= tunnel;

            // Large rooms / multi-level cave systems.
            float cham = Fbm3D(cp * 0.5 + float3(37.1, 11.4, 7.7), 3, 0.5, 2.0, d.ints.x + 613);
            float chamber = smoothstep(0.30, 0.60, cham);

            // Crust guard: keeps roughly 1.5 voxels of material at the surface so caves
            // never break the surface shell, then opens up immediately below it. The crust
            // follows the sampling spacing, otherwise a 30 m cell at coarse LOD sees the
            // cave at full strength and the surface gets punched through.
            float crust = max(voxel * 1.5, sampleSize);
            float depthMask = smoothstep(0.0, crust, depth);
            float carve = max(tunnel, chamber) * depthMask * saturate(d.noiseShape.y);
            sdf += carve * max(d.scaleParams.w, 0.0) * caveFade;
        }
    }

    return -sdf; // density: solid > 0
}

// Full-detail field (colliders, CPU preview, gradient helper).
float SampleDensity(PlanetDesc d, float3 worldPos)
{
    return SampleDensityLod(d, worldPos, 0.0);
}

// Analytic gradient of the density field (central differences).
float3 SampleDensityGradient(PlanetDesc d, float3 worldPos, float eps)
{
    float e = max(eps, 1e-4);
    float3 dx = float3(e, 0.0, 0.0);
    float3 dy = float3(0.0, e, 0.0);
    float3 dz = float3(0.0, 0.0, e);

    float gx = SampleDensity(d, worldPos + dx) - SampleDensity(d, worldPos - dx);
    float gy = SampleDensity(d, worldPos + dy) - SampleDensity(d, worldPos - dy);
    float gz = SampleDensity(d, worldPos + dz) - SampleDensity(d, worldPos - dz);
    return float3(gx, gy, gz) / (2.0 * e);
}

// ---------------------------------------------------------------------------
//  Procedural material selection (texture-less, planet-space, LOD independent).
// ---------------------------------------------------------------------------
float3 SurfacePalette(PlanetDesc d, float3 dir, float3 normal, float elevation, float heightNoise)
{
    float seaLevel = d.scaleParams.y;
    float snowLine = d.extra.y;
    float slope = 1.0 - saturate(dot(normalize(normal), normalize(dir)));

    float3 rock  = float3(0.29, 0.28, 0.27);
    float3 soil  = float3(0.24, 0.31, 0.16);
    float3 sand  = float3(0.68, 0.62, 0.45);
    float3 snow  = float3(0.86, 0.89, 0.94);
    float3 clay  = float3(0.42, 0.30, 0.22);

    float3 c = lerp(soil, rock, smoothstep(0.28, 0.62, slope));
    c = lerp(c, clay, smoothstep(0.38, 0.72, heightNoise) * 0.55);

    if (elevation > seaLevel)
    {
        float alt = (elevation - seaLevel) / max(snowLine, 1.0);
        c = lerp(c, snow, smoothstep(0.75, 1.0, alt) * (1.0 - smoothstep(0.45, 0.75, slope)));
    }
    else
    {
        c = lerp(sand, c, smoothstep(0.0, -0.35 * max(snowLine, 1.0), elevation - seaLevel));
    }

    return c;
}

#endif // VOXEL_PLANET_COMMON_INCLUDED
