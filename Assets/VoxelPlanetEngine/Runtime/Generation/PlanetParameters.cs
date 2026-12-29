using System;

namespace VoxelPlanetEngine.Generation
{
    /// <summary>
    /// Engine-independent planet parameters. This is the single source of truth that
    /// both the CPU reference implementation (PlanetDensityCpu) and the GPU descriptor
    /// (GPU.PlanetDescGPU) are built from, so the two can never drift apart.
    /// All lengths are metres; "relative" lengths are offsets from <see cref="Radius"/>.
    /// </summary>
    [Serializable]
    public struct PlanetParameters
    {
        // Planet placement / size.
        public double CenterX, CenterY, CenterZ; // planet centre in planet-space metres (double precision)
        public float Radius;                     // reference radius (metres), 30 m .. 500 km
        public float VoxelSize;                  // finest sample spacing (metres)

        // Base shape: sea level and land offset relative to Radius.
        public float SeaLevel;
        public float SurfaceHeight;

        // Multi-scale noise domain sizes (dimensionless for spherical scales).
        public float ContinentScale;
        public float RegionalScale;
        public float LocalScale;
        public float WarpScale;

        // Multi-scale amplitudes in metres.
        public float ContinentAmplitude;
        public float MountainAmplitude;
        public float LocalAmplitude;
        public float OverhangAmplitude;

        // Caves / overhangs.
        public float CaveThreshold;   // 0..1, thinner -> larger tunnels
        public float Caveness;        // 0..1 global cave mask
        public float CaveScale;       // cave domain size (metres)
        public float OverhangScale;   // overhang domain size (metres)
        public float CaveAmplitude;   // metres of material carved at full carve weight

        // Octaves per scale.
        public int PlanetOctaves;
        public int RegionalOctaves;
        public int LocalOctaves;

        // Deterministic seed.
        public int Seed;

        // Feature toggles.
        public bool EnableCaves;
        public bool EnableOceans;
        public bool EnableOverhangs;

        // Miscellaneous.
        public float WarpStrength;    // domain-warp amount applied to the continent field
        public float SnowLine;        // metres above sea level where snow starts

        /// <summary>Reference radius validation range from the project specification.</summary>
        public const float MinRadius = 15f;          // 30 m diameter
        public const float MaxRadius = 500000f;      // 500 km radius (1000 km diameter)

        /// <summary>
        /// Validates the parameter set. Returns null when valid, otherwise a human
        /// readable reason. Called on every descriptor build so a bad Inspector value
        /// can never reach the GPU.
        /// </summary>
        public string Validate()
        {
            uint bad = 0;
            if (!IsFinite(Radius) || Radius < MinRadius || Radius > MaxRadius) bad++;
            if (!IsFinite(VoxelSize) || VoxelSize <= 0f) bad++;
            if (VoxelSize > Radius) bad++;
            if (!IsFinite(SeaLevel) || !IsFinite(SurfaceHeight)) bad++;
            if (!IsFinite(ContinentScale) || ContinentScale <= 0f) bad++;
            if (!IsFinite(RegionalScale) || RegionalScale <= 0f) bad++;
            if (!IsFinite(LocalScale) || LocalScale <= 0f) bad++;
            if (!IsFinite(WarpScale) || WarpScale <= 0f) bad++;
            if (!IsFinite(ContinentAmplitude) || ContinentAmplitude < 0f) bad++;
            if (!IsFinite(MountainAmplitude) || MountainAmplitude < 0f) bad++;
            if (!IsFinite(LocalAmplitude) || LocalAmplitude < 0f) bad++;
            if (!IsFinite(OverhangAmplitude) || OverhangAmplitude < 0f) bad++;
            if (!IsFinite(CaveThreshold) || CaveThreshold <= 0f || CaveThreshold > 1f) bad++;
            if (!IsFinite(Caveness) || Caveness < 0f || Caveness > 1f) bad++;
            if (!IsFinite(CaveScale) || CaveScale <= 0f) bad++;
            if (!IsFinite(OverhangScale) || OverhangScale <= 0f) bad++;
            if (!IsFinite(CaveAmplitude) || CaveAmplitude < 0f) bad++;
            if (PlanetOctaves < 1 || PlanetOctaves > 8) bad++;
            if (RegionalOctaves < 1 || RegionalOctaves > 8) bad++;
            if (LocalOctaves < 1 || LocalOctaves > 8) bad++;
            if (!IsFinite(WarpStrength) || WarpStrength < 0f) bad++;
            if (!IsFinite(SnowLine) || SnowLine <= 0f) bad++;

            if (bad == 0u)
            {
                return null;
            }

            if (!IsFinite(Radius) || Radius < MinRadius || Radius > MaxRadius)
                return $"Radius must be within [{MinRadius}, {MaxRadius}] m (got {Radius}).";
            if (!IsFinite(VoxelSize) || VoxelSize <= 0f || VoxelSize > Radius)
                return $"VoxelSize must be > 0 and <= Radius (got {VoxelSize}).";
            if (!IsFinite(ContinentScale) || ContinentScale <= 0f ||
                !IsFinite(RegionalScale) || RegionalScale <= 0f ||
                !IsFinite(LocalScale) || LocalScale <= 0f ||
                !IsFinite(WarpScale) || WarpScale <= 0f)
                return "All noise scales must be finite and > 0.";
            if (!IsFinite(CaveThreshold) || CaveThreshold <= 0f || CaveThreshold > 1f)
                return $"CaveThreshold must be in (0, 1] (got {CaveThreshold}).";
            if (!IsFinite(Caveness) || Caveness < 0f || Caveness > 1f)
                return $"Caveness must be in [0, 1] (got {Caveness}).";
            if (PlanetOctaves < 1 || PlanetOctaves > 8 ||
                RegionalOctaves < 1 || RegionalOctaves > 8 ||
                LocalOctaves < 1 || LocalOctaves > 8)
                return "Octave counts must be within [1, 8].";
            if (!IsFinite(SnowLine) || SnowLine <= 0f)
                return $"SnowLine must be > 0 (got {SnowLine}).";

            return "One or more planet parameters are not finite.";
        }

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Approximate diameter of the generated planet, used for validation and debug.</summary>
        public double DiameterKm => (Radius * 2.0 + (double)ContinentAmplitude * 2.0) / 1000.0;
    }
}
