using UnityEngine;

namespace VoxelPlanetEngine.Examples
{
    /// <summary>
    /// Free-fly inspection camera for the planet demos.
    ///
    /// Controls:
    ///   W/S   - forward / back along the view direction
    ///   A/D   - strafe left / right
    ///   E/Spc - up, Q/Ctrl - down (world-relative to the camera's up)
    ///   Shift - boost (multiplied by <see cref="BoostMultiplier"/>)
    ///   Mouse - look (pitch clamped to +/-89 degrees, no roll)
    ///   Wheel - adjust cruise speed
    ///   R     - reset to the pose captured on enable
    ///   Esc   - release the cursor, left click - capture it again
    ///
    /// The movement maths lives in static helpers so it can be unit-tested without input
    /// devices or a graphics device (see FlyCameraTests).
    /// </summary>
    [AddComponentMenu("Voxel Planet/Fly Camera")]
    public sealed class PlanetFlyCamera : MonoBehaviour
    {
        [Header("Movement")]
        [Tooltip("Cruise speed in metres per second.")]
        [SerializeField, Min(0.1f)]
        float _moveSpeed = 400f;

        [Tooltip("Speed multiplier while the boost key is held.")]
        [SerializeField, Min(1f)]
        float _boostMultiplier = 8f;

        [SerializeField]
        KeyCode _boostKey = KeyCode.LeftShift;

        [Header("Look")]
        [Tooltip("Degrees of rotation per unit of mouse movement.")]
        [SerializeField, Min(0.01f)]
        float _mouseSensitivity = 2.5f;

        [SerializeField]
        bool _lockCursorOnEnable = true;

        [Header("Limits")]
        [SerializeField, Min(0.01f)]
        float _minSpeed = 5f;

        [SerializeField, Min(1f)]
        float _maxSpeed = 200000f;

        Vector3 _homePosition;
        Quaternion _homeRotation;
        float _yaw;
        float _pitch;
        bool _legacyInputAvailable = true;
        bool _cursorWarningLogged;

        /// <summary>Speed currently applied, boost included (metres per second).</summary>
        public float CurrentSpeed => _moveSpeed;

        public float BoostMultiplier => _boostMultiplier;

        public bool LegacyInputAvailable => _legacyInputAvailable;

        void OnEnable()
        {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            Vector3 euler = _homeRotation.eulerAngles;
            _yaw = euler.y;
            _pitch = NormalizePitch(euler.x);

            if (_lockCursorOnEnable && Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        void OnDisable()
        {
            if (Application.isPlaying)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        void Update()
        {
            if (!_legacyInputAvailable)
            {
                return;
            }

            try
            {
                HandleCursor();
                UpdateLook();
                UpdateMovement();
            }
            catch (System.InvalidOperationException exception)
            {
                _legacyInputAvailable = false;
                if (!_cursorWarningLogged)
                {
                    _cursorWarningLogged = true;
                    Debug.LogError("[VoxelPlanetEngine] Fly camera disabled: the legacy Input Manager is not active " +
                                   "(Project Settings > Player > Active Input Handling). Set it to 'Input Manager (Old)' " +
                                   "or 'Both'. Reason: " + exception.Message);
                }
            }
        }

        void HandleCursor()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                transform.position = _homePosition;
                Vector3 euler = _homeRotation.eulerAngles;
                _yaw = euler.y;
                _pitch = NormalizePitch(euler.x);
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                _moveSpeed = Mathf.Clamp(_moveSpeed * Mathf.Pow(1.25f, wheel), _minSpeed, _maxSpeed);
            }
        }

        void UpdateLook()
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                float mouseX = Input.GetAxisRaw("Mouse X") * _mouseSensitivity;
                float mouseY = Input.GetAxisRaw("Mouse Y") * _mouseSensitivity;
                _yaw = WrapYaw(_yaw + mouseX);
                _pitch = ClampPitch(_pitch - mouseY);
            }

            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        void UpdateMovement()
        {
            var axes = new Vector3(
                (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
                (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space) ? 1f : 0f) -
                (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl) ? 1f : 0f),
                (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));

            bool boost = Input.GetKey(_boostKey);
            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector3 localDelta = MoveDelta(axes, _moveSpeed, boost, _boostMultiplier, deltaTime);
            transform.position += transform.rotation * localDelta;
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperRight,
                fontSize = 11,
                wordWrap = false
            };

            var rect = new Rect(Screen.width - 340f, 8f, 332f, 74f);
            GUI.Box(rect, GUIContent.none);
            GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, rect.height - 8f),
                $"Fly camera: WASD move, E/Q up/down, Shift x{_boostMultiplier:0.#} boost ({_moveSpeed * _boostMultiplier:0} m/s)\n" +
                $"Cruise {_moveSpeed:0} m/s (mouse wheel), mouse look, R reset, Esc release cursor",
                style);
        }

        // ----- Testable maths -------------------------------------------------

        /// <summary>Pitch is clamped so the camera can never flip over the poles.</summary>
        public static float ClampPitch(float pitchDegrees)
        {
            if (pitchDegrees < -89f)
            {
                return -89f;
            }
            return pitchDegrees > 89f ? 89f : pitchDegrees;
        }

        /// <summary>Converts a raw Euler x angle (0..360) into a signed pitch.</summary>
        public static float NormalizePitch(float eulerX)
        {
            float pitch = eulerX % 360f;
            if (pitch > 180f)
            {
                pitch -= 360f;
            }
            return ClampPitch(pitch);
        }

        public static float WrapYaw(float yawDegrees)
        {
            float yaw = yawDegrees % 360f;
            return yaw < 0f ? yaw + 360f : yaw;
        }

        /// <summary>
        /// Camera-local movement for this frame. Diagonal input is normalised so it never
        /// moves faster than a single axis, and boost multiplies the cruise speed.
        /// </summary>
        public static Vector3 MoveDelta(Vector3 axes, float cruiseSpeed, bool boost, float boostMultiplier,
            float deltaTime)
        {
            if (axes.sqrMagnitude < 1e-8f || deltaTime <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 direction = axes.sqrMagnitude > 1f ? axes.normalized : axes;
            float speed = cruiseSpeed * (boost ? Mathf.Max(boostMultiplier, 1f) : 1f);
            return direction * (speed * deltaTime);
        }
    }
}
