using NUnit.Framework;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Geometry tests of the unified density field. The CPU reference and the GPU kernels
    /// implement the same function (verified separately by the PlayMode GPU/CPU parity
    /// test), so these assertions hold for the GPU path as well.
    /// </summary>
    public sealed class PlanetDensityTests
    {
        static Float3 PositionAt(in PlanetParameters p, Float3 direction, float radius)
        {
            return new Float3((float)p.CenterX, (float)p.CenterY, (float)p.CenterZ) + direction.Normalized * radius;
        }

        [Test]
        public void Parameters_DefaultSetIsValid()
        {
            Assert.IsNull(TestPlanets.EarthLike().Validate());

            PlanetParameters bad = TestPlanets.EarthLike();
            bad.Radius = 1f;
            Assert.IsNotNull(bad.Validate(), "A 1 m radius must be rejected.");

            bad = TestPlanets.EarthLike();
            bad.VoxelSize = 0f;
            Assert.IsNotNull(bad.Validate(), "A zero voxel size must be rejected.");

            bad = TestPlanets.EarthLike();
            bad.CaveThreshold = 0f;
            Assert.IsNotNull(bad.Validate(), "A zero cave threshold must be rejected.");
        }

        [Test]
        public void PlanetCentre_IsSolid()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            float density = PlanetDensityCpu.SampleDensity(p, new Float3(0f, 0f, 0f));
            Assert.Greater(density, 0f, "The planet centre must be solid (density > 0).");
        }

        [Test]
        public void FarOutside_IsAir()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            float density = PlanetDensityCpu.SampleDensity(p, new Float3(p.Radius * 3f, 0f, 0f));
            Assert.Less(density, 0f, "Points far outside the planet must be air (density < 0).");
        }

        [Test]
        public void Isosurface_MatchesAnalyticElevation()
        {
            PlanetParameters p = TestPlanets.HeightFieldOnly();
            var random = new System.Random(13);

            for (int i = 0; i < 40; i++)
            {
                var direction = new Float3(
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0)).Normalized;

                float elevation = PlanetDensityCpu.Elevation(p, direction);
                float expectedRadius = p.Radius + elevation;

                // Bisect the density field along the ray: sign changes exactly once for a
                // height-field planet, at the analytic surface radius.
                // Sign convention: density > 0 is solid, so the lower end of the interval
                // (below the surface) must be solid and the upper end (above it) must be air.
                float lo = expectedRadius - 2000f;
                float hi = expectedRadius + 2000f;
                Assert.Greater(PlanetDensityCpu.SampleDensity(p, PositionAt(p, direction, lo)), 0f,
                    "Start of the bisection interval must be inside the planet (solid).");
                Assert.Less(PlanetDensityCpu.SampleDensity(p, PositionAt(p, direction, hi)), 0f,
                    "End of the bisection interval must be above the surface (air).");

                for (int step = 0; step < 40; step++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (PlanetDensityCpu.SampleDensity(p, PositionAt(p, direction, mid)) > 0f)
                    {
                        lo = mid; // still solid: the surface is above
                    }
                    else
                    {
                        hi = mid; // air: the surface is below
                    }
                }

                Assert.AreEqual(expectedRadius, (lo + hi) * 0.5f, 1f,
                    "Isosurface does not match the analytic elevation.");
            }
        }

        [Test]
        public void Caves_RemoveMaterialBelowTheSurface()
        {
            PlanetParameters withCaves = TestPlanets.EarthLike();
            PlanetParameters withoutCaves = TestPlanets.EarthLike();
            withoutCaves.EnableCaves = false;

            float[] depths = { 100f, 200f, 300f };
            var random = new System.Random(21);
            int tested = 0;
            int airWithCaves = 0;
            int airWithoutCaves = 0;

            for (int i = 0; i < 1200 && tested < 120; i++)
            {
                var direction = new Float3(
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0)).Normalized;

                float elevation = PlanetDensityCpu.Elevation(withCaves, direction);
                if (elevation < 500f)
                {
                    continue; // keep the sample well inside land, away from the ocean floor
                }

                tested++;
                foreach (float depth in depths)
                {
                    Float3 point = PositionAt(withCaves, direction, withCaves.Radius + elevation - depth);
                    if (PlanetDensityCpu.SampleDensity(withCaves, point) < 0f)
                    {
                        airWithCaves++;
                    }
                    if (PlanetDensityCpu.SampleDensity(withoutCaves, point) < 0f)
                    {
                        airWithoutCaves++;
                    }
                }
            }

            Assert.Greater(tested, 20, "Test did not find enough land samples.");
            Assert.Greater(airWithCaves, 0, "Caves never carved material 100-300 m below the surface.");
            Assert.AreEqual(0, airWithoutCaves, "Without caves the crust must stay solid at those depths.");
        }

        [Test]
        public void Overhangs_PlaceSolidMaterialAboveTheHeightField()
        {
            PlanetParameters withOverhangs = TestPlanets.EarthLike();
            PlanetParameters withoutOverhangs = TestPlanets.EarthLike();
            withoutOverhangs.EnableOverhangs = false;
            withoutOverhangs.OverhangAmplitude = 0f;

            var random = new System.Random(31);
            int tested = 0;
            int solidAboveSurface = 0;

            for (int i = 0; i < 900 && tested < 150; i++)
            {
                var direction = new Float3(
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0)).Normalized;

                float elevation = PlanetDensityCpu.Elevation(withOverhangs, direction);
                if (elevation < 500f)
                {
                    continue;
                }

                tested++;
                float radius = withOverhangs.Radius + elevation + withOverhangs.OverhangAmplitude * 0.6f;
                Float3 point = PositionAt(withOverhangs, direction, radius);

                if (PlanetDensityCpu.SampleDensity(withOverhangs, point) > 0f)
                {
                    solidAboveSurface++;
                }
                Assert.LessOrEqual(PlanetDensityCpu.SampleDensity(withoutOverhangs, point), 0f,
                    "Without the overhang layer nothing can be solid above the height field.");
            }

            Assert.Greater(tested, 20, "Test did not find enough highland samples.");
            Assert.Greater(solidAboveSurface, 0,
                "The overhang layer never produced material above the height field " +
                "(no non-heightfield geometry, so cliffs/holes are impossible).");
        }

        [Test]
        public void SmoothField_BehavesLikeASignedDistanceField()
        {
            // For the smooth planet the field is exactly r - R, so |grad| == 1: a 0.64 m
            // step changes the value by ~0.64 m. This is the metric Dual Contouring needs
            // to place vertices and to normalise Hermite gradients.
            PlanetParameters p = TestPlanets.SmoothSphere();
            var random = new System.Random(41);
            float epsilon = p.VoxelSize * 0.01f;

            for (int i = 0; i < 200; i++)
            {
                var direction = new Float3(
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0)).Normalized;
                Float3 a = PositionAt(p, direction, p.Radius + (float)(random.NextDouble() * 2000.0 - 1000.0));
                var b = new Float3(a.X + epsilon, a.Y, a.Z);

                float delta = System.Math.Abs(PlanetDensityCpu.SampleDensity(p, a) -
                                              PlanetDensityCpu.SampleDensity(p, b));
                Assert.Less(delta, 3f * epsilon,
                    $"Smooth density field is not distance-like (|d| = {delta} over {epsilon} m).");
            }
        }

        [Test]
        public void CarvedField_HasNoJumpDiscontinuity()
        {
            // Cave/overhang carving is a subtraction on top of the base SDF, which raises
            // |grad| near cave walls to roughly 10-30 per metre (documented limitation).
            // What must never happen is a *jump*: a real crack or chunk-border seam would
            // show up as thousands of metres across a sub-millimetre step.
            PlanetParameters p = TestPlanets.EarthLike();
            var random = new System.Random(43);
            float epsilon = p.VoxelSize * 0.001f;
            float maxDelta = 0f;

            for (int i = 0; i < 300; i++)
            {
                var direction = new Float3(
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0),
                    (float)(random.NextDouble() * 2.0 - 1.0)).Normalized;
                Float3 a = PositionAt(p, direction, p.Radius + (float)(random.NextDouble() * 1600.0 - 800.0));
                var b = new Float3(a.X + epsilon, a.Y, a.Z);

                maxDelta = System.Math.Max(maxDelta,
                    System.Math.Abs(PlanetDensityCpu.SampleDensity(p, a) - PlanetDensityCpu.SampleDensity(p, b)));
            }

            TestContext.WriteLine($"max field jump over a {epsilon:F4} m step: {maxDelta:F4} m");
            Assert.Less(maxDelta, 1f,
                $"Density field jumps by {maxDelta} m over {epsilon} m: chunk borders would crack.");
        }

        [Test]
        public void Density_IsBitIdenticalOnRepeatedEvaluation()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            var point = new Float3(12345.678f, -9876.543f, 45678.9f);
            float first = PlanetDensityCpu.SampleDensity(p, point);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(first, PlanetDensityCpu.SampleDensity(p, point),
                    "Density sampling is not deterministic for identical planet-space input.");
            }
        }

        [Test]
        public void Density_IsIndependentOfGridResolutionAndOrigin()
        {
            PlanetParameters p = TestPlanets.EarthLike();
            var probe = new Float3(51000f, 1200f, -3000f);
            float direct = PlanetDensityCpu.SampleDensity(p, probe);

            // The same world position sampled through two unrelated grids must give the
            // same value: this is exactly the property that keeps LOD levels consistent.
            Float3 originA = probe - new Float3(p.VoxelSize, p.VoxelSize, p.VoxelSize) * 3f;
            Float3 originB = probe - new Float3(p.VoxelSize * 2f, p.VoxelSize * 2f, p.VoxelSize * 2f) * 3f;

            var gridA = new float[4 * 4 * 4];
            var gridB = new float[4 * 4 * 4];
            PlanetDensityCpu.SampleGrid(p, originA, p.VoxelSize, 4, 4, 4, gridA);
            PlanetDensityCpu.SampleGrid(p, originB, p.VoxelSize * 2f, 4, 4, 4, gridB);

            int indexA = 3 + 4 * (3 + 4 * 3);
            int indexB = 3 + 4 * (3 + 4 * 3);
            Assert.AreEqual(direct, gridA[indexA], 1e-3f);
            Assert.AreEqual(direct, gridB[indexB], 1e-3f);
        }

        [Test]
        public void SuggestedBudget_IsPositiveAndBelowVram()
        {
            var capabilities = GPU.GPUCapabilities.Detect();
            long budget = capabilities.SuggestedBudgetBytes(0.25f);
            Assert.Greater(budget, 0);
            if (capabilities.GraphicsMemoryMB > 0)
            {
                Assert.LessOrEqual(budget, (long)capabilities.GraphicsMemoryMB * 1024L * 1024L);
            }
        }
    }
}
