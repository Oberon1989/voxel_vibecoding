using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Core;

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Stage 5 in the live update loop: the component rebases in LateUpdate, the player lands on
    /// the origin and the accumulated offset stays exact in double precision.
    /// </summary>
    public sealed class FloatingOriginPlayTests
    {
        GameObject _root;
        GameObject _player;
        FloatingOrigin _origin;

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
            }
            if (_player != null)
            {
                Object.Destroy(_player);
            }
        }

        [UnityTest]
        public IEnumerator FloatingOrigin_RebasesInLateUpdateAndKeepsRelativePositions()
        {
            _root = new GameObject("planet-root");
            _player = new GameObject("player");
            _origin = _root.AddComponent<FloatingOrigin>();
            _origin.SetTarget(_player.transform);
            _origin.SetRoots(_root.transform);
            _origin.Threshold = 512d;

            _root.transform.position = new Vector3(0f, 0f, -1000f);
            _player.transform.position = new Vector3(0f, 0f, 100f);

            yield return null;
            Assert.AreEqual(0, _origin.RebaseCount, "Inside the threshold nothing is shifted.");

            _player.transform.position = new Vector3(4000f, 0f, 100f);
            Vector3 planetRelativeBefore = _root.transform.position - _player.transform.position;
            yield return null;

            Assert.AreEqual(1, _origin.RebaseCount, "Leaving the radius must rebase in LateUpdate.");
            Assert.AreEqual(4000d, _origin.Origin.X, 1e-2d, "The offset must accumulate in double precision.");
            Assert.Less(_player.transform.position.magnitude, 0.01f, "The player must land on the origin.");

            Vector3 planetRelativeAfter = _root.transform.position - _player.transform.position;
            Assert.AreEqual(planetRelativeBefore.x, planetRelativeAfter.x, 1e-2f,
                "A rebase must not change relative positions.");
            Assert.AreEqual(planetRelativeBefore.z, planetRelativeAfter.z, 1e-2f);

            // A global point reconstructed from the offset is back where it was.
            Vector3 scenePoint = _origin.ToLocal(_origin.ToGlobal(_root.transform.position));
            Assert.AreEqual(_root.transform.position.x, scenePoint.x, 1e-2f);
        }
    }
}
