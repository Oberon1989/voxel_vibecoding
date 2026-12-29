using UnityEngine;

public class NoisyTestFlyCamera : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 20f;
    [SerializeField] private float fastMultiplier = 5f;
    [SerializeField] private float lookSensitivity = 2f;

    private float yaw;
    private float pitch;
    private bool looking;

    private void Start()
    {
        var euler = transform.rotation.eulerAngles;
        yaw = euler.y;
        pitch = euler.x;
    }

    private void Update()
    {
        if (Input.GetMouseButtonDown(1))
        {
            looking = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (Input.GetMouseButtonUp(1))
        {
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (looking)
        {
            yaw += Input.GetAxis("Mouse X") * lookSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * lookSensitivity;
            pitch = Mathf.Clamp(pitch, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        float speed = moveSpeed;
        if (Input.GetKey(KeyCode.LeftShift))
            speed *= fastMultiplier;

        Vector3 movement = Vector3.zero;
        if (Input.GetKey(KeyCode.W)) movement += transform.forward;
        if (Input.GetKey(KeyCode.S)) movement -= transform.forward;
        if (Input.GetKey(KeyCode.D)) movement += transform.right;
        if (Input.GetKey(KeyCode.A)) movement -= transform.right;
        if (Input.GetKey(KeyCode.E)) movement += transform.up;
        if (Input.GetKey(KeyCode.Q)) movement -= transform.up;

        transform.position += movement * speed * Time.deltaTime;
    }
}
