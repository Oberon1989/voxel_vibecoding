using System;
using UnityEngine;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Inspector-facing planet configuration. This is the only place where knobs live;
    /// everything downstream works on the immutable <see cref="PlanetParameters"/> that
    /// this class produces, which is what makes the CPU and GPU paths agree.
    /// </summary>
    [Serializable]
    public sealed class PlanetSettings
    {
        [Header("Determinism")]
        [Tooltip("Same seed always reproduces the same planet, independent of chunk load order and LOD.")]
        public int Seed = 1337;

        [Header("Planet")]
        [Tooltip("Reference radius in kilometres. Default 50 km = 100 km diameter.")]
        [Range(0.015f, 500f)]
        public float RadiusKm = 50f;

        [Tooltip("Density samples per grid axis for the Stage 1 density probe.")]
        [Range(4, 192)]
        public int SampleResolution = 64;

        [Tooltip("Finest sample spacing in metres. Drives the Hermite data resolution.")]
        [Min(0.1f)]
        public float VoxelSize = 64f;

        [Tooltip("Surface point the Stage 1 probe grid is centred on (normalised).")]
        public Vector3 SurfaceAnchorDirection = new Vector3(0.35f, 0.18f, 0.92f);

        [Header("Multi-scale shape (metres)")]
        public float SurfaceHeight = 0f;
        public float SeaLevel = -600f;
        public float SnowLine = 1400f;

        [Tooltip("Planet scale: continent/ocean domain size on the unit sphere.")]
        [Min(0.01f)] public float ContinentScale = 2.5f;
        [Tooltip("Regional scale: mountain chain domain size.")]
        [Min(0.01f)] public float RegionalScale = 7f;
        [Tooltip("Local scale: hills, cliffs and canyon domain size.")]
        [Min(0.01f)] public float LocalScale = 28f;
        [Tooltip("Domain warp field size applied to the continent noise.")]
        [Min(0.01f)] public float WarpScale = 1.5f;
        [Min(0f)] public float WarpStrength = 0.35f;

        public float ContinentAmplitude = 1800f;
        public float MountainAmplitude = 1400f;
        public float LocalAmplitude = 220f;

        [Range(1, 8)] public int PlanetOctaves = 4;
        [Range(1, 8)] public int RegionalOctaves = 5;
        [Range(1, 8)] public int LocalOctaves = 3;

        [Header("Overhangs and cliffs")]
        public bool EnableOverhangs = true;
        [Min(1f)] public float OverhangScale = 260f;
        [Min(0f)] public float OverhangAmplitude = 90f;

        [Header("Caves, tunnels, chambers")]
        public bool EnableCaves = true;
        [Min(1f)] public float CaveScale = 500f;
        [Range(0.01f, 1f)] public float CaveThreshold = 0.22f;
        [Range(0f, 1f)] public float Caveness = 1f;
        [Tooltip("Metres of material removed at full carve weight; ~3 voxels makes tunnels visible at this voxel size.")]
        [Min(0f)] public float CaveAmplitude = 220f;

        [Header("Oceans")]
        public bool EnableOceans = true;

        [Header("GPU memory")]
        [Tooltip("Fraction of detected VRAM the buffer pool may occupy.")]
        [Range(0.05f, 0.9f)]
        public float VramFraction = 0.25f;

        /// <summary>Correction applied by OnValidate and at startup; never trusts Inspector input.</summary>
        public void Clamp()
        {
            RadiusKm = Mathf.Clamp(RadiusKm, PlanetParameters.MinRadius / 1000f, PlanetParameters.MaxRadius / 1000f);
            SampleResolution = Mathf.Clamp(SampleResolution, 4, 192);
            VoxelSize = Mathf.Max(VoxelSize, 0.1f);
            VoxelSize = Mathf.Min(VoxelSize, RadiusKm * 1000f);
            ContinentScale = Mathf.Max(ContinentScale, 0.01f);
            RegionalScale = Mathf.Max(RegionalScale, 0.01f);
            LocalScale = Mathf.Max(LocalScale, 0.01f);
            WarpScale = Mathf.Max(WarpScale, 0.01f);
            WarpStrength = Mathf.Max(WarpStrength, 0f);
            ContinentAmplitude = Mathf.Max(ContinentAmplitude, 0f);
            MountainAmplitude = Mathf.Max(MountainAmplitude, 0f);
            LocalAmplitude = Mathf.Max(LocalAmplitude, 0f);
            OverhangScale = Mathf.Max(OverhangScale, 1f);
            OverhangAmplitude = Mathf.Max(OverhangAmplitude, 0f);
            CaveScale = Mathf.Max(CaveScale, 1f);
            CaveThreshold = Mathf.Clamp(CaveThreshold, 0.01f, 1f);
            Caveness = Mathf.Clamp01(Caveness);
            CaveAmplitude = Mathf.Max(CaveAmplitude, 0f);
            SnowLine = Mathf.Max(SnowLine, 1f);
            PlanetOctaves = Mathf.Clamp(PlanetOctaves, 1, 8);
            RegionalOctaves = Mathf.Clamp(RegionalOctaves, 1, 8);
            LocalOctaves = Mathf.Clamp(LocalOctaves, 1, 8);
            VramFraction = Mathf.Clamp(VramFraction, 0.05f, 0.9f);
            if (SurfaceAnchorDirection.sqrMagnitude < 1e-6f)
            {
                SurfaceAnchorDirection = Vector3.up;
            }
            SurfaceAnchorDirection = SurfaceAnchorDirection.normalized;
        }

        /// <summary>Builds the engine-independent parameter block.</summary>
        public PlanetParameters ToParameters()
        {
            return new PlanetParameters
            {
                CenterX = 0d,
                CenterY = 0d,
                CenterZ = 0d,
                Radius = RadiusKm * 1000f,
                VoxelSize = VoxelSize,
                SeaLevel = SeaLevel,
                SurfaceHeight = SurfaceHeight,
                ContinentScale = ContinentScale,
                RegionalScale = RegionalScale,
                LocalScale = LocalScale,
                WarpScale = WarpScale,
                ContinentAmplitude = ContinentAmplitude,
                MountainAmplitude = MountainAmplitude,
                LocalAmplitude = LocalAmplitude,
                OverhangAmplitude = OverhangAmplitude,
                CaveThreshold = CaveThreshold,
                Caveness = Caveness,
                CaveScale = CaveScale,
                OverhangScale = OverhangScale,
                CaveAmplitude = CaveAmplitude,
                PlanetOctaves = PlanetOctaves,
                RegionalOctaves = RegionalOctaves,
                LocalOctaves = LocalOctaves,
                Seed = Seed,
                EnableCaves = EnableCaves,
                EnableOceans = EnableOceans,
                EnableOverhangs = EnableOverhangs,
                WarpStrength = WarpStrength,
                SnowLine = SnowLine
            };
        }
    }
}
