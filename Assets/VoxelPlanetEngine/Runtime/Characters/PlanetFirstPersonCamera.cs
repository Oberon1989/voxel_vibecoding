using UnityEngine;

namespace VoxelPlanetEngine.Characters
{
    /// <summary>
    /// First-person look for spherical gravity. Yaw is applied to the motor (which rebuilds the body
    /// from radial up), pitch is a separate rotation about the body's right axis, so the view can
    /// never roll and the character can never spin about its own vertical axis on its own.
    ///
    /// Pitch is clamped to +/-80 degrees: the camera looks up and down, the body keeps the heading.
    /// </summary>
    [AddComponentMenu("Voxel Planet/Planet First Person Camera")]
    public sealed class PlanetFirstPersonCamera : MonoBehaviour
    {
        [SerializeField] PlanetCharacterMotor _motor;
        [SerializeField] Transform _eye;
        [SerializeField] float _sensitivity = 2.2f;
        [SerializeField] float _minPitch = -80f;
        [SerializeField] float _maxPitch = 80f;
        [SerializeField] bool _lockCursorOnPlay = true;
        [SerializeField] KeyCode _releaseKey = KeyCode.Escape;

        float _pitch;

        public float Pitch => _pitch;

        void Start()
        {
            if (_eye == null)
            {
                Camera child = GetComponentInChildren<Camera>();
                _eye = child != null ? child.transform : transform;
            }
            if (_motor == null)
            {
                _motor = GetComponentInParent<PlanetCharacterMotor>();
            }
            if (_lockCursorOnPlay)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        void LateUpdate()
        {
            if (_motor == null)
            {
                return;
            }

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (Input.GetKeyDown(_releaseKey))
            {
                locked = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_lockCursorOnPlay && !locked && Input.GetMouseButtonDown(0))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                locked = true;
            }

            if (locked)
            {
                _motor.AddYaw(Input.GetAxisRaw("Mouse X") * _sensitivity);
                _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * _sensitivity, _minPitch, _maxPitch);
            }

            // Motor rotation already carries the exact radial up; adding pitch about its right axis
            // keeps up intact, so there is no roll at any heading.
            if (_eye != null)
            {
                _eye.rotation = Quaternion.AngleAxis(_pitch, _motor.transform.right) * _motor.transform.rotation;
            }
        }

        public void SetPitch(float pitch) => _pitch = Mathf.Clamp(pitch, _minPitch, _maxPitch);
    }
}
