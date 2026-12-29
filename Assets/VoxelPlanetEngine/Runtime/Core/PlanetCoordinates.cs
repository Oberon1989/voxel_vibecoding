using UnityEngine;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Large-world coordinate helpers. Every position that can exceed float precision
    /// lives in <see cref="Double3"/> planet space; floats are only used for
    /// camera-relative offsets, which stay small by construction.
    /// </summary>
    public static class PlanetCoordinates
    {
        /// <summary>Suggested float-safe radius around the camera (metres).</summary>
        public const double FloatSafeRadius = 8192d;

        public static Double3 ToDouble(Vector3 v) => new Double3(v.x, v.y, v.z);

        public static Vector3 ToVector3(Double3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        /// <summary>
        /// Planet-space position of a float offset from a double-precision origin.
        /// Adds in double space so no precision is lost.
        /// </summary>
        public static Double3 Offset(Double3 origin, Vector3 localOffset) =>
            new Double3(origin.X + localOffset.x, origin.Y + localOffset.y, origin.Z + localOffset.z);

        /// <summary>Camera-relative float offset between two double-precision positions.</summary>
        public static Vector3 CameraRelative(Double3 planetPos, Double3 cameraPlanetPos) =>
            new Vector3((float)(planetPos.X - cameraPlanetPos.X),
                        (float)(planetPos.Y - cameraPlanetPos.Y),
                        (float)(planetPos.Z - cameraPlanetPos.Z));

        /// <summary>Distance in metres between two planet-space positions (double precision).</summary>
        public static double Distance(Double3 a, Double3 b) => (a - b).Length;

        /// <summary>Radius of the planet surface in the direction of a planet-space point.</summary>
        public static double SurfaceRadius(Double3 center, Double3 point) => Distance(center, point);

        /// <summary>Unit up vector at a planet-space position.</summary>
        public static Vector3 UpDirection(Double3 position, Double3 center)
        {
            Double3 up = (position - center).Normalized;
            return new Vector3((float)up.X, (float)up.Y, (float)up.Z);
        }

        /// <summary>
        /// Orthonormal surface frame: +Y is up (away from the planet centre), +Z is north.
        /// Used to place the camera and content on the surface without singularities.
        /// </summary>
        public static void SurfaceBasis(Vector3 up, out Vector3 east, out Vector3 north)
        {
            Vector3 u = up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up;
            Vector3 reference = Mathf.Abs(Vector3.Dot(u, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
            east = Vector3.Cross(reference, u).normalized;
            north = Vector3.Cross(u, east).normalized;
        }

        /// <summary>
        /// Floating-origin shift: recomputes a camera-relative origin and keeps every
        /// double-precision ancestor intact. Returns false when no shift is needed.
        /// </summary>
        public static bool NeedsFloatingOriginRebase(Vector3 cameraRelativeOrigin, out Double3 newOrigin)
        {
            if (cameraRelativeOrigin.magnitude > FloatSafeRadius)
            {
                newOrigin = ToDouble(cameraRelativeOrigin);
                return true;
            }
            newOrigin = Double3.Zero;
            return false;
        }

        /// <summary>Wraps an angle in degrees to (-180, 180].</summary>
        public static double WrapDegrees(double degrees)
        {
            degrees %= 360d;
            if (degrees > 180d)
            {
                degrees -= 360d;
            }
            else if (degrees <= -180d)
            {
                degrees += 360d;
            }
            return degrees;
        }

        /// <summary>Latitude/longitude (degrees) of a planet-space point, for debug output and authoring.</summary>
        public static void ToLatLon(Double3 center, Double3 point, out double latitudeDeg, out double longitudeDeg)
        {
            Double3 d = (point - center).Normalized;
            latitudeDeg = Mathf.Rad2Deg * System.Math.Asin(System.Math.Max(-1d, System.Math.Min(1d, d.Y)));
            longitudeDeg = Mathf.Rad2Deg * System.Math.Atan2(d.X, d.Z);
        }

        /// <summary>Unit direction of a latitude/longitude pair (degrees).</summary>
        public static Double3 FromLatLon(double latitudeDeg, double longitudeDeg)
        {
            double lat = latitudeDeg * System.Math.PI / 180d;
            double lon = longitudeDeg * System.Math.PI / 180d;
            double cosLat = System.Math.Cos(lat);
            return new Double3(cosLat * System.Math.Sin(lon), System.Math.Sin(lat), cosLat * System.Math.Cos(lon));
        }
    }
}
