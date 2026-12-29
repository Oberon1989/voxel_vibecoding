using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Fixed parameter sets shared by the automated tests. Values match the default
    /// PlanetSettings so a passing test also describes the demo planet.
    /// </summary>
    public static class TestPlanets
    {
        /// <summary>Default 100 km diameter planet with caves, overhangs and oceans.</summary>
        public static PlanetParameters EarthLike()
        {
            return new PlanetParameters
            {
                CenterX = 0d,
                CenterY = 0d,
                CenterZ = 0d,
                Radius = 50000f,
                VoxelSize = 64f,
                SeaLevel = -600f,
                SurfaceHeight = 0f,
                ContinentScale = 2.5f,
                RegionalScale = 7f,
                LocalScale = 28f,
                WarpScale = 1.5f,
                WarpStrength = 0.35f,
                ContinentAmplitude = 1800f,
                MountainAmplitude = 1400f,
                LocalAmplitude = 220f,
                OverhangAmplitude = 90f,
                OverhangScale = 260f,
                CaveThreshold = 0.22f,
                Caveness = 1f,
                CaveScale = 500f,
                CaveAmplitude = 220f,
                PlanetOctaves = 4,
                RegionalOctaves = 5,
                LocalOctaves = 3,
                Seed = 1337,
                EnableCaves = true,
                EnableOceans = true,
                EnableOverhangs = true,
                SnowLine = 1400f
            };
        }

        /// <summary>Smooth sphere: no caves, no overhangs, no multi-scale shape.</summary>
        public static PlanetParameters SmoothSphere()
        {
            PlanetParameters p = EarthLike();
            p.ContinentAmplitude = 0f;
            p.MountainAmplitude = 0f;
            p.LocalAmplitude = 0f;
            p.OverhangAmplitude = 0f;
            p.Caveness = 0f;
            p.CaveAmplitude = 0f;
            p.EnableCaves = false;
            p.EnableOverhangs = false;
            p.EnableOceans = false;
            p.SeaLevel = -1e7f;
            return p;
        }

        /// <summary>Height field only: continents and mountains, no caves or overhangs.</summary>
        public static PlanetParameters HeightFieldOnly()
        {
            PlanetParameters p = EarthLike();
            p.EnableCaves = false;
            p.EnableOverhangs = false;
            p.Caveness = 0f;
            p.OverhangAmplitude = 0f;
            return p;
        }
    }
}
