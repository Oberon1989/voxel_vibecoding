using NUnit.Framework;
using UnityEngine;
using VoxelPlanetEngine.Characters;

namespace VoxelPlanetEngine.Tests.EditMode
{
    /// <summary>
    /// Spherical-gravity orientation: up must be radial, the heading must stay on the tangent plane
    /// and no rotation may introduce roll about the local vertical axis.
    /// </summary>
    public sealed class SphericalGravityTests
    {
        static readonly Vector3 Center = new Vector3(1200f, -450f, 3300f);

        [Test]
        public void UpIsRadialFromThePlanetCentre()
        {
            Vector3 surface = Center + new Vector3(0f, 50000f, 0f);
            Assert.AreEqual(Vector3.up, SphericalGravity.UpAt(Center, surface));

            Vector3 diagonal = Center + new Vector3(1000f, 1000f, 1000f);
            Vector3 up = SphericalGravity.UpAt(Center, diagonal);
            Assert.AreEqual(1f, up.magnitude, 1e-4f);
            Assert.AreEqual(1f / Mathf.Sqrt(3f), up.x, 1e-4f);
            Assert.AreEqual(1f / Mathf.Sqrt(3f), up.y, 1e-4f);

            // A point exactly at the centre has no radial direction: fall back to world up.
            Assert.AreEqual(Vector3.up, SphericalGravity.UpAt(Center, Center));
        }

        [Test]
        public void BodyRotationHasNoRollAndKeepsTheHeadingOnTheTangentPlane()
        {
            Vector3 up = new Vector3(0.24f, 0.93f, -0.27f).normalized;

            for (float yaw = 0f; yaw < 360f; yaw += 45f)
            {
                Quaternion rotation = SphericalGravity.BuildRotation(yaw, up);

                Assert.Less((rotation * Vector3.up - up).magnitude, 1e-4f,
                    $"Yaw {yaw}: the body up must stay exactly radial (no roll).");
                Vector3 forward = rotation * Vector3.forward;
                Assert.AreEqual(0f, Vector3.Dot(forward, up), 1e-4f,
                    $"Yaw {yaw}: forward must lie on the tangent plane.");
                Assert.AreEqual(1f, forward.magnitude, 1e-4f);
            }

            // Yaw 0 faces north, yaw 90 faces east.
            SphericalGravity.Basis(up, out Vector3 east, out Vector3 north);
            Assert.Less((SphericalGravity.TangentForward(0f, up) - north).magnitude, 1e-4f);
            Assert.Less((SphericalGravity.TangentForward(90f, up) - east).magnitude, 1e-4f);
        }

        [Test]
        public void AlignUpDropsRollButKeepsTheForwardDirection()
        {
            Vector3 up = new Vector3(-0.4f, 0.8f, 0.45f).normalized;
            Quaternion tilted = Quaternion.Euler(0f, 35f, 20f);
            Vector3 expectedForward = Vector3.ProjectOnPlane(tilted * Vector3.forward, up).normalized;

            Quaternion aligned = SphericalGravity.AlignUp(tilted, up);

            Assert.Less((aligned * Vector3.up - up).magnitude, 1e-4f, "Up must become radial.");
            Assert.Less((aligned * Vector3.forward - expectedForward).magnitude, 1e-4f,
                "Heading must be preserved, only the roll is removed.");
            Assert.Less(Vector3.Dot(aligned * Vector3.right, up), 1e-4f,
                "Right must lie on the tangent plane, which is what 'no roll' means here.");
        }
    }
}
