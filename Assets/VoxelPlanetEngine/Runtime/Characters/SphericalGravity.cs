using UnityEngine;

namespace VoxelPlanetEngine.Characters
{
    /// <summary>
    /// Spherical-gravity frame maths. A character on a planet is upright relative to the planet
    /// centre, not to world +Y: every rotation here is built from the radial up vector, so the body
    /// can never roll about its own vertical axis - up is always exactly radial and the heading is
    /// the only free rotation.
    /// </summary>
    public static class SphericalGravity
    {
        /// <summary>Radial up at a position on a planet.</summary>
        public static Vector3 UpAt(Vector3 center, Vector3 position)
        {
            Vector3 radial = position - center;
            return radial.sqrMagnitude > 1e-8f ? radial.normalized : Vector3.up;
        }

        /// <summary>Tangent basis on the sphere: north is the up projection of world +Y.</summary>
        public static void Basis(Vector3 up, out Vector3 east, out Vector3 north)
        {
            Vector3 u = up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up;
            Vector3 reference = Mathf.Abs(Vector3.Dot(u, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
            east = Vector3.Cross(reference, u).normalized;
            north = Vector3.Cross(u, east).normalized;
        }

        /// <summary>Heading vector for a yaw angle (0 = north, 90 = east) on the tangent plane.</summary>
        public static Vector3 TangentForward(float yawDegrees, Vector3 up)
        {
            Basis(up, out Vector3 east, out Vector3 north);
            float radians = yawDegrees * Mathf.Deg2Rad;
            return (north * Mathf.Cos(radians) + east * Mathf.Sin(radians)).normalized;
        }

        /// <summary>
        /// Upright rotation for a heading: the transform's up is the radial up and its forward lies
        /// on the tangent plane. No roll component can exist, by construction.
        /// </summary>
        public static Quaternion BuildRotation(float yawDegrees, Vector3 up)
        {
            Vector3 u = up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up;
            return Quaternion.LookRotation(TangentForward(yawDegrees, u), u);
        }

        /// <summary>
        /// Re-aligns an existing rotation to a new up vector while keeping its heading: the forward
        /// axis is projected onto the new tangent plane and the roll is dropped.
        /// </summary>
        public static Quaternion AlignUp(Quaternion rotation, Vector3 up)
        {
            Vector3 u = up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, u);
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.ProjectOnPlane(rotation * Vector3.right, u);
            }
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.ProjectOnPlane(rotation * Vector3.up, u);
            }
            return Quaternion.LookRotation(forward.normalized, u);
        }
    }
}
