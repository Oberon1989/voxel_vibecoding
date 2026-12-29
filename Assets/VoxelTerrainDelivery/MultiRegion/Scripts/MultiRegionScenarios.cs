namespace VoxelTerrainDelivery.MultiRegion
{
    public sealed class MultiRegionScenario
    {
        public int id;
        public string name;
        public string description;
        public float minFeatureSize;
        public string samplingNote;

        /// <summary>Two samples across the smallest feature are required: h &lt;= minFeatureSize / 2.</summary>
        public bool IsUndersampled(int lod)
        {
            return MultiRegionConfigurations.LodStep(lod) > minFeatureSize * 0.5f + 1e-5f;
        }
    }

    public static class MultiRegionScenarios
    {
        public const int SmoothSphere = 0;
        public const int ModerateNoise = 1;
        public const int HighAmplitudeNoise = 2;
        public const int CaveCrossingBoundary = 3;
        public const int TunnelDifferentLod = 4;
        public const int OverhangCrossingBoundary = 5;
        public const int ThinFeature = 6;
        public const int SurfaceApproachesLodCorner = 7;
        public const int DemoComposite = 8;

        public static readonly MultiRegionScenario[] All =
        {
            new MultiRegionScenario
            {
                id = 0,
                name = "S0 — Smooth sphere",
                description = "Density = length(p) - 25. No noise, no cave, no overhang.",
                minFeatureSize = 1000f,
                samplingNote = "Smooth analytic sphere; resolved at all LODs."
            },
            new MultiRegionScenario
            {
                id = 1,
                name = "S1 — Moderate multifrequency noise",
                description = "Radius 25 + 1.2*(Fbm(p*0.30+SEED_BROAD)-0.5) + 0.45*(ValueNoise(normalize(p)*3+SEED_DETAIL)-0.5). Fbm = 0.64*ValueNoise(p)+0.36*ValueNoise(p*2+(17.1,9.2,3.7)).",
                minFeatureSize = 3.33f,
                samplingNote = "Broadest lattice spacing 1/0.30 = 3.33; coarse h=1.0 has at least 3 samples across it."
            },
            new MultiRegionScenario
            {
                id = 2,
                name = "S2 — High-amplitude surface noise",
                description = "Radius 25 + 3.2*(Fbm(p*0.30+SEED_BROAD)-0.5) + 1.1*(ValueNoise(normalize(p)*4+SEED_DETAIL)-0.5) + 0.6*(ValueNoise(p*1.2+SEED_HIGH)-0.5).",
                minFeatureSize = 0.8333f,
                samplingNote = "Highest lattice spacing 1/1.2 = 0.833; resolved only at fine h=0.25 (medium/coarse are undersampled)."
            },
            new MultiRegionScenario
            {
                id = 3,
                name = "S3 — Cave crossing a region boundary",
                description = "Moderate noise surface plus cave tube along X at y=23.0, z=-1.5, radius 1.0+0.08*(ValueNoise(p*0.8+SEED_CAVE)-0.5). The tube crosses x=-4.",
                minFeatureSize = 2.0f,
                samplingNote = "Tube diameter 2.0; coarse h=1.0 gives 2 samples across the diameter."
            },
            new MultiRegionScenario
            {
                id = 4,
                name = "S4 — Tunnel through different LOD regions",
                description = "Moderate noise surface plus tunnel along X at y=24.0, z=1.5, radius 1.1+0.08*(ValueNoise(p*0.8+SEED_CAVE)-0.5). The tunnel crosses x=-4 and x=4.",
                minFeatureSize = 2.2f,
                samplingNote = "Tunnel diameter 2.2; coarse h=1.0 gives 2.2 samples across the diameter."
            },
            new MultiRegionScenario
            {
                id = 5,
                name = "S5 — Overhang crossing a region boundary",
                description = "Moderate noise surface plus solid rock brow ellipsoid centered (-4.0, 25.2, 0.0), radii (3.0, 1.0, 1.6), combined with min(field, brow). The brow crosses x=-4.",
                minFeatureSize = 2.0f,
                samplingNote = "Brow vertical thickness 2.0; coarse h=1.0 gives 2 samples across it."
            },
            new MultiRegionScenario
            {
                id = 6,
                name = "S6 — Thin but intentionally supported feature",
                description = "Moderate noise surface plus solid fin: |x+4.2| <= 0.25, y in [24,27], z in [-2,2], combined with min(field, slab). Thickness 0.5; crosses x=-4.",
                minFeatureSize = 0.5f,
                samplingNote = "Thickness 0.5; fine h=0.25 gives 2 samples (supported). Medium h=0.5 and coarse h=1.0 are below sampling resolution and must be reported as undersampled."
            },
            new MultiRegionScenario
            {
                id = 7,
                name = "S7 — Surface approaching a shared LOD corner",
                description = "Moderate noise surface plus Gaussian bump 1.4*exp(-((x+4)^2+(z+4)^2)/(2*1.2^2)) centered on the shared corner line x=-4, z=-4.",
                minFeatureSize = 2.4f,
                samplingNote = "Bump width about 2.4; coarse h=1.0 gives at least 2 samples across it."
            },
            new MultiRegionScenario
            {
                id = 8,
                name = "S8 — Demo composite",
                description = "Moderate noise surface plus cave tube along X at y=23.0, z=-1.5, radius 1.0 and rock brow ellipsoid centered (-4.0, 25.2, 1.5), radii (3.0, 1.0, 1.6). Both cross x=-4.",
                minFeatureSize = 2.0f,
                samplingNote = "Cave diameter 2.0 and brow thickness 2.0; coarse h=1.0 gives 2 samples across each."
            }
        };

        public static MultiRegionScenario Get(int id)
        {
            if (id < 0 || id >= All.Length) return All[0];
            return All[id];
        }
    }
}
