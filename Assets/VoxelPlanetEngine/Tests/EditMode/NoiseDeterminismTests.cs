using NUnit.Framework;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// The GPU noise library must be a pure function of (seed, position). These tests
    /// pin the CPU mirror down: identical inputs give identical outputs, the ranges are
    /// respected and the fields are continuous, which is what makes LOD-independent
    /// generation and seamless chunk borders possible at all.
    /// </summary>
    public sealed class NoiseDeterminismTests
    {
        [Test]
        public void PcgHash3_IsDeterministic()
        {
            var v = new UInt3(17u, 4000u, 123456u);
            UInt3 a = Noise.PcgHash3(v);
            UInt3 b = Noise.PcgHash3(v);
            Assert.AreEqual(a.X, b.X);
            Assert.AreEqual(a.Y, b.Y);
            Assert.AreEqual(a.Z, b.Z);
        }

        [Test]
        public void PcgHash3_ReactsToEveryInputComponent()
        {
            var baseValue = new UInt3(1u, 2u, 3u);
            UInt3 h = Noise.PcgHash3(baseValue);
            UInt3 hx = Noise.PcgHash3(new UInt3(2u, 2u, 3u));
            UInt3 hy = Noise.PcgHash3(new UInt3(1u, 3u, 3u));
            UInt3 hz = Noise.PcgHash3(new UInt3(1u, 2u, 4u));

            Assert.AreNotEqual(h.X, hx.X, "X component is ignored by the hash.");
            Assert.AreNotEqual(h.Y, hy.Y, "Y component is ignored by the hash.");
            Assert.AreNotEqual(h.Z, hz.Z, "Z component is ignored by the hash.");
        }

        [Test]
        public void Hash01_IsInUnitRange_ForNegativeAndPositiveCells()
        {
            for (int i = -50; i <= 50; i++)
            {
                float h = Noise.Hash01(new Int3(i, -i, i * 7), 1337);
                Assert.GreaterOrEqual(h, 0f);
                Assert.Less(h, 1f);
            }
        }

        [Test]
        public void ValueNoise_IsInUnitRange()
        {
            var random = new System.Random(7);
            for (int i = 0; i < 2000; i++)
            {
                var p = new Float3(
                    (float)(random.NextDouble() * 400.0 - 200.0),
                    (float)(random.NextDouble() * 400.0 - 200.0),
                    (float)(random.NextDouble() * 400.0 - 200.0));
                float v = Noise.ValueNoise3D(p, 1337);
                Assert.GreaterOrEqual(v, 0f);
                Assert.LessOrEqual(v, 1f);
            }
        }

        [Test]
        public void ValueNoise_IsContinuousAcrossCellBorders()
        {
            var random = new System.Random(11);
            for (int i = 0; i < 500; i++)
            {
                var p = new Float3(
                    (float)(random.NextDouble() * 40.0 - 20.0),
                    (float)(random.NextDouble() * 40.0 - 20.0),
                    (float)(random.NextDouble() * 40.0 - 20.0));
                var q = new Float3(p.X + 1e-3f, p.Y, p.Z);
                Assert.Less(System.Math.Abs(Noise.ValueNoise3D(p, 1337) - Noise.ValueNoise3D(q, 1337)), 0.05f,
                    "Value noise is discontinuous: chunk borders would crack.");
            }
        }

        [Test]
        public void Fbm_SingleOctaveEqualsMappedValueNoise()
        {
            var p = new Float3(3.25f, -7.5f, 11.125f);
            float expected = Noise.ValueNoise3D(p, 1337) * 2f - 1f;
            float actual = Noise.Fbm(p, 1, 0.5f, 2f, 1337);
            Assert.AreEqual(expected, actual, 1e-5f);
        }

        [Test]
        public void Fbm_StaysWithinUnitRange()
        {
            var random = new System.Random(3);
            for (int i = 0; i < 1000; i++)
            {
                var p = new Float3((float)random.NextDouble() * 100f, (float)random.NextDouble() * 100f,
                    (float)random.NextDouble() * 100f);
                float v = Noise.Fbm(p, 5, 0.5f, 2f, 42);
                Assert.GreaterOrEqual(v, -1.0001f);
                Assert.LessOrEqual(v, 1.0001f);
            }
        }

        [Test]
        public void Ridged_IsInUnitRange_AndIsDeterministic()
        {
            var p = new Float3(1.5f, 2.5f, 3.5f);
            float a = Noise.Ridged(p, 4, 99);
            float b = Noise.Ridged(p, 4, 99);
            Assert.AreEqual(a, b);
            Assert.GreaterOrEqual(a, 0f);
            Assert.LessOrEqual(a, 1f);
        }

        [Test]
        public void Voronoi_FirstDistanceNeverExceedsSecond()
        {
            var random = new System.Random(5);
            for (int i = 0; i < 300; i++)
            {
                var p = new Float3((float)random.NextDouble() * 30f, (float)random.NextDouble() * 30f,
                    (float)random.NextDouble() * 30f);
                Noise.VoronoiF1F2(p, 17, out float f1, out float f2);
                Assert.LessOrEqual(f1, f2);
                Assert.GreaterOrEqual(f1, 0f);
            }
        }

        [Test]
        public void HashSequence_IsStableAcrossRuns()
        {
            // Guards against accidental edits to the hash chain: changing the sequence
            // silently changes every existing planet, so the expected value is pinned.
            float digest = Noise.Hash01ParityCheck(1337, 64);
            Assert.AreEqual(0.9594032f, digest, 1e-5f, $"Noise hash sequence changed (digest {digest}).");
        }
    }
}
