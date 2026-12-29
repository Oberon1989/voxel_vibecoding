using System;
using UnityEngine;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Floating origin (Stage 5). The player is pulled back to the scene origin by shifting the
    /// whole registered content and the target itself by the same offset, so every relative
    /// distance is preserved while the numbers Unity and the GPU work with stay small.
    ///
    /// Coordinate spaces:
    /// - <b>global</b> — <see cref="Double3"/>, never truncated; the only place where planet-scale
    ///   positions are safe,
    /// - <b>planet-local</b> — float, relative to the planet root; this is what the octree, the
    ///   density field and the mesh shader see,
    /// - <b>camera-relative</b> — <see cref="ToLocal"/>, a float offset from the current origin.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Voxel Planet/Floating Origin")]
    public sealed class FloatingOrigin : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        [Tooltip("Player or camera transform that must stay near the scene origin.")]
        Transform _target;

        [SerializeField]
        [Tooltip("Content shifted together with the target (the planet root). Empty = this transform.")]
        Transform[] _roots;

        [Header("Policy")]
        [SerializeField]
        [Tooltip("Distance from the origin, metres, that triggers a rebase. Keep it below the float " +
                 "precision limit (8192 m by default) so metres stay exact.")]
        double _threshold = 4096d;

        /// <summary>Global offset accumulated since the world started (double precision).</summary>
        public Double3 Origin { get; private set; }

        /// <summary>How many times the origin was rebased (diagnostics).</summary>
        public int RebaseCount { get; private set; }

        /// <summary>Transform kept near the origin (the player).</summary>
        public Transform Target => _target;

        /// <summary>Content shifted together with the target.</summary>
        public Transform[] Roots => _roots;

        public double Threshold
        {
            get => _threshold;
            set => _threshold = Math.Max(1d, value);
        }

        /// <summary>Raised after every rebase with the new accumulated origin.</summary>
        public event Action<Double3> Rebased;

        void Reset()
        {
            _roots = new[] { transform };
        }

        void OnEnable()
        {
            if (_target == null)
            {
                Camera main = Camera.main;
                if (main != null)
                {
                    _target = main.transform;
                }
            }
        }

        public void SetTarget(Transform target) => _target = target;

        public void SetRoots(params Transform[] roots) => _roots = roots;

        /// <summary>Scene position (relative to the current origin) of a global point.</summary>
        public Vector3 ToLocal(Double3 globalPoint) => PlanetCoordinates.CameraRelative(globalPoint, Origin);

        /// <summary>Global (double precision) position of a scene position.</summary>
        public Double3 ToGlobal(Vector3 scenePoint) => PlanetCoordinates.Offset(Origin, scenePoint);

        void LateUpdate()
        {
            if (_target != null)
            {
                TryRebase();
            }
        }

        /// <summary>
        /// Rebases when the target left the safe radius. Returns true when a rebase happened.
        /// Safe to call from tests and from gameplay code.
        /// </summary>
        public bool TryRebase()
        {
            if (_target == null)
            {
                return false;
            }

            Vector3 offset = _target.position;
            if (offset.sqrMagnitude < _threshold * _threshold)
            {
                return false;
            }

            Rebase(offset);
            return true;
        }

        /// <summary>
        /// Shifts every root and the target by -<paramref name="offset"/> and accumulates the shift
        /// in <see cref="Origin"/> (double precision). Relative positions do not change.
        /// </summary>
        public void Rebase(Vector3 offset)
        {
            if (offset.sqrMagnitude <= 0f)
            {
                return;
            }

            Origin = PlanetCoordinates.Offset(Origin, offset);

            Transform[] roots = _roots;
            if (roots == null || roots.Length == 0)
            {
                roots = new[] { transform };
            }

            for (int i = 0; i < roots.Length; i++)
            {
                Transform root = roots[i];
                if (root == null || root == _target)
                {
                    continue;
                }
                root.position -= offset;
            }

            if (_target != null)
            {
                // A CharacterController keeps its own copy of the pose and would push the player
                // back to the old position on the next Move(), which makes the origin rebase a
                // second time and double-count the offset. Toggle it so the teleport sticks.
                CharacterController controller = _target.GetComponent<CharacterController>();
                bool controllerWasEnabled = controller != null && controller.enabled;
                if (controllerWasEnabled)
                {
                    controller.enabled = false;
                }
                _target.position -= offset;
                if (controllerWasEnabled)
                {
                    controller.enabled = true;
                }
            }

            // Colliders and other cached physics poses must follow the shift immediately.
            Physics.SyncTransforms();

            RebaseCount++;
            Rebased?.Invoke(Origin);
        }
    }
}
