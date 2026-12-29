using NUnit.Framework;
using UnityEngine;
using VoxelPlanetEngine.Examples;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Movement maths of the inspection camera, tested without input devices or rendering.
    /// </summary>
    public sealed class FlyCameraTests
    {
        [Test]
        public void NoInput_DoesNotMove()
        {
            Assert.AreEqual(Vector3.zero, PlanetFlyCamera.MoveDelta(Vector3.zero, 400f, false, 8f, 0.016f));
            Assert.AreEqual(Vector3.zero, PlanetFlyCamera.MoveDelta(Vector3.zero, 400f, true, 8f, 0.016f));
        }

        [Test]
        public void Forward_MatchesCruiseSpeed()
        {
            Vector3 delta = PlanetFlyCamera.MoveDelta(Vector3.forward, 400f, false, 8f, 0.5f);
            Assert.AreEqual(200f, delta.z, 1e-3f);
            Assert.AreEqual(0f, delta.x, 1e-5f);
            Assert.AreEqual(0f, delta.y, 1e-5f);
        }

        [Test]
        public void Boost_MultipliesSpeed()
        {
            Vector3 normal = PlanetFlyCamera.MoveDelta(Vector3.forward, 100f, false, 8f, 0.25f);
            Vector3 boosted = PlanetFlyCamera.MoveDelta(Vector3.forward, 100f, true, 8f, 0.25f);
            Assert.AreEqual(25f, normal.magnitude, 1e-3f);
            Assert.AreEqual(200f, boosted.magnitude, 1e-3f);
            Assert.AreEqual(8f, boosted.magnitude / normal.magnitude, 1e-3f);
        }

        [Test]
        public void DiagonalInput_IsNotFasterThanOneAxis()
        {
            Vector3 straight = PlanetFlyCamera.MoveDelta(Vector3.forward, 400f, false, 8f, 0.1f);
            Vector3 diagonal = PlanetFlyCamera.MoveDelta(new Vector3(1f, 0f, 1f), 400f, false, 8f, 0.1f);
            Assert.AreEqual(straight.magnitude, diagonal.magnitude, 1e-3f);
        }

        [Test]
        public void VerticalInput_MovesAlongUpAxis()
        {
            Vector3 up = PlanetFlyCamera.MoveDelta(new Vector3(0f, 1f, 0f), 50f, false, 8f, 1f);
            Assert.AreEqual(50f, up.y, 1e-3f);
            Assert.AreEqual(0f, up.x, 1e-5f);
            Assert.AreEqual(0f, up.z, 1e-5f);
        }

        [Test]
        public void NegativeDeltaTime_IsIgnored()
        {
            Assert.AreEqual(Vector3.zero, PlanetFlyCamera.MoveDelta(Vector3.forward, 400f, false, 8f, 0f));
            Assert.AreEqual(Vector3.zero, PlanetFlyCamera.MoveDelta(Vector3.forward, 400f, false, 8f, -1f));
        }

        [Test]
        public void Pitch_IsClampedAndNormalised()
        {
            Assert.AreEqual(-89f, PlanetFlyCamera.ClampPitch(-1000f));
            Assert.AreEqual(89f, PlanetFlyCamera.ClampPitch(1000f));
            Assert.AreEqual(45f, PlanetFlyCamera.ClampPitch(45f));

            Assert.AreEqual(10f, PlanetFlyCamera.NormalizePitch(10f), 1e-4f);
            Assert.AreEqual(-10f, PlanetFlyCamera.NormalizePitch(350f), 1e-4f);
            Assert.AreEqual(89f, PlanetFlyCamera.NormalizePitch(179f), 1e-4f);
        }

        [Test]
        public void Yaw_WrapsIntoZeroTo360()
        {
            Assert.AreEqual(0f, PlanetFlyCamera.WrapYaw(0f), 1e-4f);
            Assert.AreEqual(350f, PlanetFlyCamera.WrapYaw(-10f), 1e-4f);
            Assert.AreEqual(10f, PlanetFlyCamera.WrapYaw(370f), 1e-4f);
        }
    }
}
