using NUnit.Framework;
using UnityEngine;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Tests.EditMode
{
    /// <summary>
    /// Stage 5: planet-local / global / camera-relative coordinates. The point of the tests is
    /// that double precision keeps millimetres where float32 already loses metres, and that a
    /// floating-origin rebase accumulates the offset instead of losing it.
    /// </summary>
    public sealed class FloatingOriginTests
    {
        GameObject _root;
        GameObject _target;
        FloatingOrigin _origin;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("planet-root");
            _target = new GameObject("camera");
            _origin = _root.AddComponent<FloatingOrigin>();
            _origin.SetTarget(_target.transform);
            _origin.SetRoots(_root.transform);
            _origin.Threshold = 4096d;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_target);
        }

        [Test]
        public void DoublePrecisionKeepsMillimetresWhereFloat32LosesMetres()
        {
            var origin = new Double3(1e9, 4e8, -7e8);
            var offset = new Vector3(1234.5f, -12.25f, 0.75f);

            Double3 global = PlanetCoordinates.Offset(origin, offset);
            Vector3 local = PlanetCoordinates.CameraRelative(global, origin);

            Assert.AreEqual(1234.5f, local.x, 1e-2f);
            Assert.AreEqual(-12.25f, local.y, 1e-2f);
            Assert.AreEqual(0.75f, local.z, 1e-2f);

            // The same reconstruction in plain float32: at 1e9 m the ULP is 64 m, so the
            // small offset is gone entirely.
            float absolute = (float)(origin.X + offset.x);
            float localFromFloat = absolute - (float)origin.X;
            Assert.Greater(Mathf.Abs(localFromFloat - offset.x), 1f,
                "float32 is expected to lose metres at planet-scale coordinates; only the " +
                "double-precision path keeps the offset.");
        }

        [Test]
        public void NeedsFloatingOriginRebaseBeyondTheSafeRadius()
        {
            Assert.IsFalse(PlanetCoordinates.NeedsFloatingOriginRebase(new Vector3(100f, 0f, 0f), out _));

            Assert.IsTrue(PlanetCoordinates.NeedsFloatingOriginRebase(
                new Vector3((float)PlanetCoordinates.FloatSafeRadius + 1f, 0f, 0f), out Double3 rebase));
            Assert.AreEqual(PlanetCoordinates.FloatSafeRadius + 1f, rebase.X, 1f);
        }

        [Test]
        public void RebaseMovesContentAndAccumulatesTheOffset()
        {
            _root.transform.position = new Vector3(6f, 20f, 30f);
            _target.transform.position = new Vector3(10f, 20f, 30f);

            _origin.Rebase(new Vector3(10f, 20f, 30f));

            Assert.AreEqual(new Vector3(-4f, 0f, 0f), _root.transform.position,
                "Content moves by the offset so relative positions stay identical.");
            Assert.AreEqual(Vector3.zero, _target.transform.position, "The player lands on the origin.");
            Assert.AreEqual(10d, _origin.Origin.X, 1e-6d);
            Assert.AreEqual(20d, _origin.Origin.Y, 1e-6d);
            Assert.AreEqual(30d, _origin.Origin.Z, 1e-6d);
            Assert.AreEqual(1, _origin.RebaseCount);

            // A global point that sat 5 m in front of the content must still be 5 m in front,
            // and its scene-space position must be small.
            Double3 global = PlanetCoordinates.Offset(_origin.Origin, new Vector3(5f, 0f, 0f));
            Vector3 local = _origin.ToLocal(global);
            Assert.AreEqual(5f, local.x, 1e-3f);
            Assert.Less(_origin.ToLocal(_origin.Origin).magnitude, 1e-3f,
                "The origin itself is the zero of the scene frame.");
        }

        [Test]
        public void TryRebaseOnlyFiresOutsideTheThreshold()
        {
            _target.transform.position = new Vector3(1000f, 0f, 0f);
            Assert.IsFalse(_origin.TryRebase(), "1000 m is inside the 4096 m threshold.");
            Assert.AreEqual(0, _origin.RebaseCount);

            _target.transform.position = new Vector3(5000f, 0f, 0f);
            Assert.IsTrue(_origin.TryRebase());
            Assert.AreEqual(1, _origin.RebaseCount);
            Assert.AreEqual(5000d, _origin.Origin.X, 1e-3d);

            // The player is back on the origin, so nothing happens until it walks out again; the
            // accumulated offset then keeps growing in double precision without drift.
            Assert.IsFalse(_origin.TryRebase());
            _target.transform.position = new Vector3(6000f, 0f, 0f);
            Assert.IsTrue(_origin.TryRebase());
            Assert.AreEqual(2, _origin.RebaseCount);
            Assert.AreEqual(11000d, _origin.Origin.X, 1e-3d);
        }
    }
}
