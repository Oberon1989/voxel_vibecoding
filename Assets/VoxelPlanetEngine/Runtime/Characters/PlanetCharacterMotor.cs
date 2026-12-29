using UnityEngine;
using VoxelPlanetEngine.Core;

namespace VoxelPlanetEngine.Characters
{
    /// <summary>
    /// First-person motor for a spherical planet. Gravity points at the planet centre, the body is
    /// kept upright against that radial up (no roll, heading is the only rotation) and movement is
    /// projected onto the local tangent plane, so walking works anywhere on the sphere.
    ///
    /// <b>Flight (F)</b> toggles the inspection mode taken from the old fly-camera script: W/S along
    /// the view direction (pitch included), A/D strafe, E/Space up, Q/Ctrl down, Shift boost, mouse
    /// wheel changes the cruise speed. While flying gravity and the character controller's ground
    /// snapping are off, so the character hovers wherever it was left.
    ///
    /// The CPU only drives the CharacterController; nothing here touches the voxel pipeline.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [AddComponentMenu("Voxel Planet/Planet Character Motor")]
    public sealed class PlanetCharacterMotor : MonoBehaviour
    {
        [Header("Planet")]
        [SerializeField]
        [Tooltip("Optional explicit planet root. When empty, the VoxelPlanetManager in the scene supplies the centre.")]
        Transform _planet;

        [SerializeField]
        [Tooltip("Offset of the planet centre inside the planet root transform.")]
        Vector3 _planetCenterLocal = Vector3.zero;

        [Header("Movement")]
        [SerializeField] float _walkSpeed = 4.5f;
        [SerializeField] float _sprintMultiplier = 1.9f;
        [SerializeField] float _jumpHeight = 1.1f;
        [SerializeField] float _gravity = 9.81f;
        [SerializeField] float _groundStick = 2f;

        [Header("Look")]
        [SerializeField] float _startYaw;

        [Header("Flight")]
        [SerializeField]
        [Tooltip("Toggle key for flight. Same behaviour as the fly camera that used to be in the demo scene.")]
        KeyCode _flyToggleKey = KeyCode.F;

        [SerializeField]
        [Tooltip("Start the scene already flying (the demo hovers 50 m above the surface instead of falling).")]
        bool _startInFlight;

        [SerializeField, Min(0.1f)] float _flySpeed = 400f;
        [SerializeField, Min(1f)] float _flyBoostMultiplier = 8f;
        [SerializeField] KeyCode _flyBoostKey = KeyCode.LeftShift;
        [SerializeField, Min(0.1f)] float _minFlySpeed = 5f;
        [SerializeField, Min(1f)] float _maxFlySpeed = 200000f;

        CharacterController _controller;
        VoxelPlanetManager _manager;
        Transform _view;
        Vector3 _velocity;
        float _yaw;

        /// <summary>Horizontal speed on the tangent plane in m/s, used by the walk animation.</summary>
        public float HorizontalSpeed { get; private set; }

        /// <summary>Current radial up (gravity direction).</summary>
        public Vector3 Up { get; private set; } = Vector3.up;

        public bool IsGrounded { get; private set; }

        /// <summary>True while the fly mode is active (gravity off, free movement along the view).</summary>
        public bool IsFlying { get; private set; }

        /// <summary>Cruise speed of the fly mode, m/s (mouse wheel changes it).</summary>
        public float FlySpeed => _flySpeed;

        public float Yaw => _yaw;

        public Vector3 PlanetCenter
        {
            get
            {
                if (_planet != null)
                {
                    return _planet.TransformPoint(_planetCenterLocal);
                }
                if (_manager != null && _manager.IsInitialized)
                {
                    return _manager.transform.position +
                           PlanetCoordinates.ToVector3(_manager.Planet.Center);
                }
                return _planetCenterLocal;
            }
        }

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _yaw = _startYaw;
            IsFlying = _startInFlight;
            _manager = FindAnyObjectByType<VoxelPlanetManager>();

            Camera viewCamera = GetComponentInChildren<Camera>(true);
            _view = viewCamera != null ? viewCamera.transform : null;
        }

        void Update()
        {
            if (Input.GetKeyDown(_flyToggleKey))
            {
                ToggleFlight();
            }

            float dt = Time.deltaTime;
            Up = SphericalGravity.UpAt(PlanetCenter, transform.position);

            // Heading only: the body is rebuilt every frame from yaw + radial up, so nothing
            // (physics, animation, parenting) can twist it around its own vertical axis.
            transform.rotation = SphericalGravity.BuildRotation(_yaw, Up);

            if (IsFlying)
            {
                UpdateFlight(dt);
            }
            else
            {
                UpdateWalk(dt);
            }
        }

        void UpdateWalk(float dt)
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Up).normalized;
            Vector3 right = Vector3.Cross(Up, forward);
            Vector3 wish = forward * InputZ + right * InputX;
            if (wish.sqrMagnitude > 1f)
            {
                wish = wish.normalized;
            }

            float speed = _walkSpeed * (Input.GetKey(KeyCode.LeftShift) ? _sprintMultiplier : 1f);
            Vector3 horizontal = wish * speed;
            HorizontalSpeed = horizontal.magnitude;

            IsGrounded = _controller.isGrounded;
            if (IsGrounded && _velocity.sqrMagnitude < 0.01f)
            {
                _velocity = -Up * _groundStick;      // stay glued on slopes while walking
            }
            if (IsGrounded && Input.GetKeyDown(KeyCode.Space))
            {
                _velocity = Up * Mathf.Sqrt(2f * _gravity * _jumpHeight);
            }
            _velocity += -Up * (_gravity * dt);

            CollisionFlags flags = _controller.Move((horizontal + _velocity) * dt);
            if ((flags & CollisionFlags.Below) != 0 || _controller.isGrounded)
            {
                _velocity = Vector3.zero;
            }
        }

        /// <summary>
        /// Fly mode of the old PlanetFlyCamera: movement follows the view (pitch included), so the
        /// camera looks where it flies. No gravity, no walk cycle, cruise speed on the mouse wheel.
        /// </summary>
        void UpdateFlight(float dt)
        {
            HorizontalSpeed = 0f;
            IsGrounded = false;
            _velocity = Vector3.zero;

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                _flySpeed = Mathf.Clamp(_flySpeed * Mathf.Pow(1.25f, wheel), _minFlySpeed, _maxFlySpeed);
            }

            Vector3 forward = _view != null ? _view.forward : transform.forward;
            Vector3 right = _view != null ? _view.right : transform.right;
            Vector3 up = _view != null ? _view.up : transform.up;

            float verticalInput = (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space) ? 1f : 0f) -
                                  (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl) ? 1f : 0f);
            Vector3 wish = forward * InputZ + right * InputX + up * verticalInput;
            if (wish.sqrMagnitude > 1f)
            {
                wish = wish.normalized;
            }

            float speed = _flySpeed * (Input.GetKey(_flyBoostKey) ? Mathf.Max(_flyBoostMultiplier, 1f) : 1f);
            if (dt > 0f)
            {
                _controller.Move(wish * (speed * dt));
            }
        }

        static float InputX =>
            (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);

        static float InputZ =>
            (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);

        /// <summary>Enables or disables the fly mode (same switch as pressing F).</summary>
        public void SetFlying(bool flying)
        {
            if (IsFlying == flying)
            {
                return;
            }
            IsFlying = flying;
            _velocity = Vector3.zero;
            HorizontalSpeed = 0f;
        }

        /// <summary>Flips between walking (gravity) and flying (free movement).</summary>
        public void ToggleFlight() => SetFlying(!IsFlying);

        /// <summary>Sets the heading in degrees (0 = north on the tangent plane).</summary>
        public void SetYaw(float yaw) => _yaw = yaw;

        /// <summary>Mouse look entry point.</summary>
        public void AddYaw(float degrees) => _yaw += degrees;
    }
}
