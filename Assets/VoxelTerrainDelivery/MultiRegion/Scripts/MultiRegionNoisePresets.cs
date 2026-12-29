using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>
    /// Fixed noise-detail presets for the existing authoritative density field.
    /// Preset 0 (Original) reproduces the previous equation exactly. Presets 1 and 2
    /// only increase the contribution and octave count of the existing ValueNoise/Fbm
    /// implementation; no new noise system is introduced.
    /// </summary>
    public sealed class MultiRegionNoisePreset
    {
        public int id;
        public string shortId;
        public string name;
        public string description;
        public float maxNoiseFrequency; // cycles per world unit of the highest band
        public float minFeatureSize;    // world units (wavelength of highest band)
        public bool isOriginal;
    }

    public static class MultiRegionNoisePresets
    {
        public const int Original = 0;
        public const int Detailed = 1;
        public const int HighDetail = 2;
        public const int Count = 3;

        public const float BaseVoxelStep = 0.25f;
        public const float FbmBaseFrequency = 0.30f;
        public const float DetailedHighFrequency = 1.6f;
        public const float HighDetailHighFrequency = 1.8f;

        public static readonly MultiRegionNoisePreset[] All =
        {
            new MultiRegionNoisePreset
            {
                id = Original,
                shortId = "original",
                name = "Original",
                description = "Exact previous density: 2-octave Fbm (0.64/0.36) at p*0.30, detail ValueNoise(n*3) amplitude 0.45; scenario S2 uses its previous equations. Unchanged.",
                maxNoiseFrequency = 1.2f,
                minFeatureSize = 1000f,
                isOriginal = true
            },
            new MultiRegionNoisePreset
            {
                id = Detailed,
                shortId = "detailed",
                name = "Detailed",
                description = "3-octave Fbm (0.52/0.30/0.18) at p*0.30, detail ValueNoise(n*3) 0.45, added medium ValueNoise(n*6) 0.32, added high ValueNoise(p*1.6+SEED_HIGH) 0.45. Highest band: 1.6 cycles/unit, wavelength 0.625.",
                maxNoiseFrequency = DetailedHighFrequency,
                minFeatureSize = 1f / DetailedHighFrequency,
                isOriginal = false
            },
            new MultiRegionNoisePreset
            {
                id = HighDetail,
                shortId = "high_detail",
                name = "High Detail",
                description = "3-octave Fbm (0.42/0.30/0.28) at p*0.30, detail ValueNoise(n*3) 0.45, added medium ValueNoise(n*8) 0.60, added high ValueNoise(p*1.8+SEED_HIGH) 0.90. Highest band: 1.8 cycles/unit, wavelength 0.556.",
                maxNoiseFrequency = HighDetailHighFrequency,
                minFeatureSize = 1f / HighDetailHighFrequency,
                isOriginal = false
            }
        };

        public static MultiRegionNoisePreset Get(int id)
        {
            if (id < 0 || id >= All.Length) return All[Original];
            return All[id];
        }

        /// <summary>Two samples per wavelength are required: representable frequency = 1 / (2 * step).</summary>
        public static float MaxRepresentableFrequency(int lod)
        {
            return 1f / (2f * MultiRegionConfigurations.LodStep(lod));
        }

        public static bool IsBandRepresentable(float frequency, int lod)
        {
            return frequency <= MaxRepresentableFrequency(lod) + 1e-5f;
        }

        /// <summary>Smallest feature size requested by the scenario and preset together.</summary>
        public static float EffectiveMinFeatureSize(int scenarioId, int presetId)
        {
            MultiRegionScenario scenario = MultiRegionScenarios.Get(scenarioId);
            MultiRegionNoisePreset preset = Get(presetId);
            if (preset.isOriginal) return scenario.minFeatureSize;
            return Mathf.Min(scenario.minFeatureSize, preset.minFeatureSize);
        }
    }
}
