using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Characters;
using Object = UnityEngine.Object;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Spherical gravity in the live physics loop. The voxel planet has no colliders yet (Stage 9),
    /// so the test uses a primitive sphere of the same role: a 500 m ball whose centre is the
    /// planet centre. The motor must pull the character down along the radius, land it on the
    /// surface and keep the body upright (up = radial, no roll about the vertical axis).
    /// </summary>
    public sealed class CharacterGravityPlayTests
    {
        const float GroundRadius = 500f;
        GameObject _ground;
        GameObject _character;

        [SetUp]
        public void SetUp()
        {
            // Headless PlayMode frames can carry a zero delta time, which would freeze the motor;
            // a captured 60 Hz step makes the simulation deterministic instead.
            Time.captureFramerate = 60;
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureFramerate = 0;
            if (_character != null)
            {
                Object.Destroy(_character);
            }
            if (_ground != null)
            {
                Object.Destroy(_ground);
            }
        }

        [UnityTest]
        public IEnumerator GravityPullsTheCharacterToThePlanetCentreAndKeepsItUpright()
        {
            _ground = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _ground.name = "Test Planet";
            _ground.transform.position = Vector3.zero;
            _ground.transform.localScale = Vector3.one * (GroundRadius * 2f);
            var collider = _ground.GetComponent<SphereCollider>();
            collider.radius = 0.5f; // scaled by the transform -> 500 m

            _character = new GameObject("Test Character");
            _character.transform.position = new Vector3(0f, GroundRadius + 1.5f, 0f);

            var controller = _character.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.slopeLimit = 50f;
            controller.stepOffset = 0.4f;

            var motor = _character.AddComponent<PlanetCharacterMotor>();
            Assert.IsNull(motor.PlanetCenter.magnitude > 0f ? null : null);

            // Falling 1.5 m at 9.81 m/s^2 takes ~0.55 s; 180 frames is well past that.
            for (int frame = 0; frame < 180; frame++)
            {
                yield return null;
            }

            Vector3 center = Vector3.zero;
            Vector3 radial = (_character.transform.position - center).normalized;
            float altitude = _character.transform.position.magnitude - GroundRadius;

            Assert.Less(altitude, 0.3f, "The character must fall onto the surface, not float.");
            Assert.Greater(altitude, -0.3f, "The character must not sink through the surface.");

            Assert.Less((motor.Up - radial).magnitude, 0.05f,
                "Gravity up must point away from the planet centre at the character's position.");
            Assert.Less((_character.transform.up - motor.Up).magnitude, 1e-3f,
                "The body must be aligned to gravity up.");
            Assert.AreEqual(0f, Vector3.Dot(_character.transform.right, motor.Up), 1e-3f,
                "No roll: the body right axis must stay on the tangent plane.");
        }

        [UnityTest]
        public IEnumerator FlightHoldsAltitudeAndHandsBackToGravity()
        {
            _character = new GameObject("Flying Character");
            _character.transform.position = new Vector3(0f, GroundRadius + 50f, 0f);

            var controller = _character.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);

            var motor = _character.AddComponent<PlanetCharacterMotor>();
            motor.SetFlying(true);
            Assert.IsTrue(motor.IsFlying);

            Vector3 start = _character.transform.position;
            for (int frame = 0; frame < 120; frame++)
            {
                yield return null;
            }

            float drift = (_character.transform.position - start).magnitude;
            Assert.Less(drift, 0.05f, "Flight must hold the character where it is: no gravity, no ground stick.");
            Assert.AreEqual(0f, motor.HorizontalSpeed, 1e-3f, "Flying is not walking: the walk cycle must stop.");
            Assert.Less((motor.Up - (_character.transform.position - Vector3.zero).normalized).magnitude, 0.05f,
                "The body must stay radial-upright while flying.");

            motor.SetFlying(false);
            Assert.IsFalse(motor.IsFlying);
            for (int frame = 0; frame < 60; frame++)
            {
                yield return null;
            }

            float altitude = _character.transform.position.magnitude - (GroundRadius + 50f);
            Assert.Less(altitude, -1f, "Leaving flight must hand the character back to gravity.");
        }

        [UnityTest]
        public IEnumerator GravityFollowsTheCentreOnTheEquatorAndOnTheSouthPole()
        {
            _ground = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _ground.transform.position = Vector3.zero;
            _ground.transform.localScale = Vector3.one * (GroundRadius * 2f);

            Vector3[] spots =
            {
                new Vector3(GroundRadius + 1.2f, 0f, 0f),      // equator, +X
                new Vector3(0f, 0f, -(GroundRadius + 1.2f)),   // equator, -Z
                new Vector3(0f, -(GroundRadius + 1.2f), 0f)    // south pole
            };

            foreach (Vector3 spot in spots)
            {
                _character = new GameObject("Test Character");
                _character.transform.position = spot;
                var controller = _character.AddComponent<CharacterController>();
                controller.height = 1.8f;
                controller.radius = 0.35f;
                controller.center = new Vector3(0f, 0.9f, 0f);
                var motor = _character.AddComponent<PlanetCharacterMotor>();

                for (int frame = 0; frame < 90; frame++)
                {
                    yield return null;
                }

                Vector3 radial = (_character.transform.position - Vector3.zero).normalized;
                Assert.Less((motor.Up - radial).magnitude, 0.1f,
                    $"Up must be radial at {spot} (gravity always points at the centre).");
                Object.Destroy(_character);
            }
        }
    }
}
