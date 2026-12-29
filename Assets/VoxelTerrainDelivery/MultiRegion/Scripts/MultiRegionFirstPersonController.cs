using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>
    /// First-person capsule controller for the 3x3 multi-region scene. It reuses
    /// the playable-demo movement pattern: radial gravity, radial-up body
    /// orientation, capsule probes against the same deterministic density field
    /// on the CPU for collision only, and a clamp inside the rendered domain.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MultiRegionFirstPersonController : MonoBehaviour
    {
        [Header("References")]
        public Camera playerCamera;
        public MultiRegionTerrainRenderer terrainRenderer;
        public MultiRegionUI ui;

        [Header("Spawn")]
        public Vector3 spawnDirection = new Vector3(-7f, 24f, -7f);
        public Vector3 spawnLookTarget = new Vector3(0f, 24.5f, 0f);

        [Header("Movement")]
        public float moveSpeed = 5.0f;
        public float sprintSpeed = 8.5f;
        public float acceleration = 34.0f;
        public float deceleration = 26.0f;
        public float airAcceleration = 9.0f;
        public float gravity = 20.0f;
        public float jumpSpeed = 6.2f;
        [Range(0.1f, 6.0f)] public float lookSensitivity = 1.8f;

        [Header("Capsule approximation")]
        public float capsuleRadius = 0.28f;
        public float capsuleHeight = 1.72f;
        public float eyeHeight = 1.55f;
        public int capsuleSamples = 5;

        [Header("Runtime state / test hook")]
        public bool useManualInput = false;
        public bool flashlightOn = true;
        public bool cursorLockOnStart = true;

        private Vector3 feetPosition;
        private Vector3 velocity;
        private Quaternion bodyRotation = Quaternion.identity;
        private float pitch;
        private bool grounded;
        private bool initialized;
        private Vector3 spawnFeetPosition;
        private Quaternion spawnBodyRotation;

        public Vector3 FeetPosition => feetPosition;
        public Vector3 Velocity => velocity;
        public bool IsGrounded => grounded;
        public Vector3 CurrentUp => SafeUp(feetPosition);
        public Vector3 CurrentForward => bodyRotation * Vector3.forward;
        public Camera PlayerCamera => playerCamera;
        public bool FlashlightOn => flashlightOn;
        public float MouseSensitivity { get => lookSensitivity; set => lookSensitivity = Mathf.Clamp(value, 0.1f, 6.0f); }

        public int ActiveScenario => terrainRenderer != null ? terrainRenderer.Scenario : MultiRegionScenarios.DemoComposite;
        public int ActivePreset => terrainRenderer != null ? terrainRenderer.NoisePreset : MultiRegionNoisePresets.Original;

        public int CurrentRegionIndex
        {
            get
            {
                if (terrainRenderer != null) return terrainRenderer.GetRegionIndexAt(feetPosition);
                int rx = Mathf.Clamp(Mathf.FloorToInt((feetPosition.x + 12f) / 8f), 0, 2);
                int rz = Mathf.Clamp(Mathf.FloorToInt((feetPosition.z + 12f) / 8f), 0, 2);
                return rx + 3 * rz;
            }
        }

        public string CurrentRegionLabel
        {
            get
            {
                int r = CurrentRegionIndex;
                if (terrainRenderer == null) return "R" + r;
                int lod = terrainRenderer.RegionLods[r];
                return "R" + r + " " + MultiRegionConfigurations.LodShort(lod) + " h=" + MultiRegionConfigurations.LodStep(lod).ToString("F2");
            }
        }

        public string CurrentLodLabel => CurrentRegionLabel;
        public string CurrentUpAxisLabel => "Planet radial";

        private void Awake()
        {
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
            if (terrainRenderer == null) terrainRenderer = FindAnyObjectByType<MultiRegionTerrainRenderer>();
            if (ui == null) ui = FindAnyObjectByType<MultiRegionUI>();
            ResetToSpawn();
            flashlightOn = true;
            if (terrainRenderer != null) terrainRenderer.FlashlightOn = true;
        }

        private void Start()
        {
            if (!useManualInput && cursorLockOnStart) LockCursor();
        }

        public void ResetToSpawn()
        {
            Vector3 point;
            Vector3 normal;
            MultiRegionCollisionField.FindSurfaceRadial(ActiveScenario, spawnDirection, ActivePreset, out point, out normal);
            Vector3 up = SafeUp(point);
            feetPosition = point + up * 0.04f;
            Vector3 toLook = spawnLookTarget - feetPosition;
            Vector3 forward = Vector3.ProjectOnPlane(toLook, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.Cross(up, Vector3.right);
            bodyRotation = Quaternion.LookRotation(forward.normalized, up);
            pitch = 0f;
            velocity = Vector3.zero;
            grounded = true;
            if (!initialized)
            {
                spawnFeetPosition = feetPosition;
                spawnBodyRotation = bodyRotation;
                initialized = true;
            }
            ApplyTransforms();
        }

        public void SetFacing(Vector3 worldDirection)
        {
            Vector3 up = SafeUp(feetPosition);
            Vector3 forward = Vector3.ProjectOnPlane(worldDirection, up);
            if (forward.sqrMagnitude < 1e-6f) return;
            bodyRotation = Quaternion.LookRotation(forward.normalized, up);
            pitch = 0f;
            ApplyTransforms();
        }

        public void ToggleFlashlight()
        {
            SetFlashlight(!flashlightOn);
        }

        public void SetFlashlight(bool on)
        {
            flashlightOn = on;
            if (terrainRenderer != null) terrainRenderer.FlashlightOn = on;
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Update()
        {
            if (useManualInput) return;

            if (Input.GetKeyDown(KeyCode.Escape)) UnlockCursor();
            if (Input.GetKeyDown(KeyCode.R)) ResetToSpawn();
            if (Input.GetKeyDown(KeyCode.L)) ToggleFlashlight();
            if (terrainRenderer != null)
            {
                if (Input.GetKeyDown(KeyCode.F1)) terrainRenderer.CycleRenderMode();
                if (Input.GetKeyDown(KeyCode.F3)) terrainRenderer.ToggleRegionBoundaries();
                if (Input.GetKeyDown(KeyCode.F5)) terrainRenderer.CycleConfiguration();
                if (Input.GetKeyDown(KeyCode.F6))
                {
                    terrainRenderer.CycleNoisePreset();
                    ResetToSpawn();
                }
            }

            Vector2 move = Vector2.zero;
            Vector2 look = Vector2.zero;
            bool jump = false;
            bool sprint = false;

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * lookSensitivity;
                jump = Input.GetKeyDown(KeyCode.Space);
                sprint = Input.GetKey(KeyCode.LeftShift);
            }
            else if (Input.GetMouseButtonDown(0) && !MultiRegionUI.IsPointerOverPanel(Input.mousePosition))
            {
                LockCursor();
            }

            StepSimulation(Time.deltaTime, move, look, jump, sprint);
        }

        /// <summary>Advance one frame of movement, looking, jumping, gravity and collision.</summary>
        public void StepSimulation(float deltaTime, Vector2 moveInput, Vector2 lookInput, bool jumpPressed, bool sprintHeld)
        {
            if (deltaTime <= 0f) return;
            float dt = Mathf.Min(deltaTime, 0.1f);
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(dt / (1f / 60f)), 1, 4);
            float h = dt / subSteps;
            for (int i = 0; i < subSteps; i++)
            {
                SimulateStep(h, moveInput, lookInput / subSteps, jumpPressed && i == 0, sprintHeld);
            }
        }

        private void SimulateStep(float h, Vector2 moveInput, Vector2 lookInput, bool jumpPressed, bool sprintHeld)
        {
            Vector3 up = SafeUp(feetPosition);
            AlignBodyToUp(up);

            if (lookInput.sqrMagnitude > 1e-8f)
            {
                bodyRotation = Quaternion.AngleAxis(lookInput.x, up) * bodyRotation;
                AlignBodyToUp(up);
                pitch = Mathf.Clamp(pitch - lookInput.y, -85f, 85f);
            }

            Vector3 forward = bodyRotation * Vector3.forward;
            Vector3 right = bodyRotation * Vector3.right;
            Vector3 wish = forward * moveInput.y + right * moveInput.x;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            float speed = sprintHeld ? sprintSpeed : moveSpeed;

            float vUp = Vector3.Dot(velocity, up);
            Vector3 vTangent = velocity - up * vUp;

            Vector3 targetTangent = wish * speed;
            float accel = grounded ? acceleration : airAcceleration;
            if (wish.sqrMagnitude > 1e-5f)
                vTangent = Vector3.MoveTowards(vTangent, targetTangent, accel * h);
            else
                vTangent = Vector3.MoveTowards(vTangent, Vector3.zero, (grounded ? deceleration : airAcceleration * 0.5f) * h);

            vUp -= gravity * h;
            vUp = Mathf.Max(vUp, -45f);

            if (jumpPressed && grounded)
            {
                vUp = jumpSpeed;
                grounded = false;
            }

            velocity = vTangent + up * vUp;
            feetPosition += velocity * h;

            ResolveCapsuleCollision(h, ref up);
            ApplyTransforms();
        }

        private void ResolveCapsuleCollision(float h, ref Vector3 up)
        {
            bool floorContact = false;
            int scenario = ActiveScenario;
            int preset = ActivePreset;
            for (int iter = 0; iter < 5; iter++)
            {
                bool any = false;
                up = SafeUp(feetPosition);
                for (int s = 0; s < capsuleSamples; s++)
                {
                    float t = capsuleSamples > 1
                        ? Mathf.Lerp(capsuleRadius, capsuleHeight - capsuleRadius, s / (float)(capsuleSamples - 1))
                        : capsuleRadius;
                    Vector3 sample = feetPosition + up * t;
                    float d = MultiRegionCollisionField.Density(scenario, sample, preset);
                    if (d >= capsuleRadius) continue;

                    float pen = Mathf.Min(capsuleRadius - d, 0.45f);
                    Vector3 n = MultiRegionCollisionField.Gradient(scenario, sample, preset);
                    feetPosition += n * pen;
                    any = true;

                    if (Vector3.Dot(n, up) > 0.35f) floorContact = true;
                    float vn = Vector3.Dot(velocity, n);
                    if (vn < 0f) velocity -= n * vn;
                }
                if (!any) break;
            }

            // Keep the capsule inside the fixed rendered multi-region domain.
            const float margin = 0.45f;
            Vector3 pmin = MultiRegionCollisionField.PMin;
            Vector3 pmax = MultiRegionCollisionField.PMax;
            if (feetPosition.x < pmin.x + margin) { feetPosition.x = pmin.x + margin; if (velocity.x < 0f) velocity.x = 0f; }
            if (feetPosition.x > pmax.x - margin) { feetPosition.x = pmax.x - margin; if (velocity.x > 0f) velocity.x = 0f; }
            if (feetPosition.z < pmin.z + margin) { feetPosition.z = pmin.z + margin; if (velocity.z < 0f) velocity.z = 0f; }
            if (feetPosition.z > pmax.z - margin) { feetPosition.z = pmax.z - margin; if (velocity.z > 0f) velocity.z = 0f; }
            if (feetPosition.y < pmin.y + margin) { feetPosition.y = pmin.y + margin; if (velocity.y < 0f) velocity.y = 0f; }
            if (feetPosition.y > pmax.y - margin) { feetPosition.y = pmax.y - margin; if (velocity.y > 0f) velocity.y = 0f; }

            grounded = floorContact;
        }

        private void AlignBodyToUp(Vector3 up)
        {
            Vector3 forward = Vector3.ProjectOnPlane(bodyRotation * Vector3.forward, up);
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.ProjectOnPlane(bodyRotation * Vector3.right, up);
                if (forward.sqrMagnitude < 1e-6f) forward = Vector3.Cross(up, Vector3.forward);
            }
            bodyRotation = Quaternion.LookRotation(forward.normalized, up);
        }

        private void ApplyTransforms()
        {
            transform.position = feetPosition;
            transform.rotation = bodyRotation;
            if (playerCamera != null)
            {
                playerCamera.transform.localPosition = new Vector3(0f, eyeHeight, 0f);
                playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        private static Vector3 SafeUp(Vector3 p)
        {
            return p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.up;
        }
    }
}
