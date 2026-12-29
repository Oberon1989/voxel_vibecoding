using UnityEngine;

namespace VoxelTerrainDelivery.PlayableDemo
{
    /// <summary>
    /// Small IMGUI runtime overlay for the playable demo: render mode buttons,
    /// current mode label, flashlight state, approximate LOD, FPS and controls.
    /// F2 hides/shows the overlay. No project packages or scene assets are required.
    /// </summary>
    public sealed class PlayableDemoUI : MonoBehaviour
    {
        public PlayableFirstPersonController controller;
        public PlayableDemoTerrainRenderer terrainRenderer;

        public bool overlayVisible = true;
        public static bool OverlayVisible { get; private set; } = true;

        private const float VirtualWidth = 440f;
        private const float VirtualHeight = 392f;
        private const float VirtualMargin = 18f;

        private GUIStyle panelStyle;
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle hintStyle;
        private GUIStyle buttonStyle;
        private GUIStyle activeButtonStyle;
        private Texture2D panelTexture;
        private Texture2D buttonTexture;
        private Texture2D activeButtonTexture;
        private bool stylesReady;

        private void Awake()
        {
            if (controller == null) controller = FindAnyObjectByType<PlayableFirstPersonController>();
            if (terrainRenderer == null) terrainRenderer = FindAnyObjectByType<PlayableDemoTerrainRenderer>();
            OverlayVisible = overlayVisible;
        }

        private void OnEnable()
        {
            OverlayVisible = overlayVisible;
        }

        private void OnDisable()
        {
            OverlayVisible = false;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) ToggleOverlay();
        }

        public void ToggleOverlay()
        {
            overlayVisible = !overlayVisible;
            OverlayVisible = overlayVisible;
        }

        public string CurrentModeLabel => terrainRenderer != null ? terrainRenderer.CurrentModeName : "Shaded";

        public static bool IsPointerOverPanel(Vector2 mousePositionBottomLeft)
        {
            if (!OverlayVisible) return false;
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            float x = mousePositionBottomLeft.x;
            float yTop = Screen.height - mousePositionBottomLeft.y;
            Rect panel = new Rect(VirtualMargin * scale, VirtualMargin * scale, VirtualWidth * scale, VirtualHeight * scale);
            return panel.Contains(new Vector2(x, yTop));
        }

        private void EnsureStyles()
        {
            if (stylesReady) return;
            panelTexture = MakeTexture(new Color(0.035f, 0.055f, 0.08f, 0.86f));
            buttonTexture = MakeTexture(new Color(0.12f, 0.17f, 0.23f, 0.96f));
            activeButtonTexture = MakeTexture(new Color(0.16f, 0.42f, 0.62f, 0.98f));

            panelStyle = new GUIStyle { normal = { background = panelTexture } };
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.92f, 0.97f, 1.0f) }
            };
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                normal = { textColor = new Color(0.86f, 0.90f, 0.95f) }
            };
            hintStyle = new GUIStyle(labelStyle)
            {
                fontSize = 14,
                normal = { textColor = new Color(0.70f, 0.78f, 0.86f) }
            };
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = buttonTexture, textColor = new Color(0.92f, 0.96f, 1.0f) },
                hover = { background = activeButtonTexture, textColor = Color.white },
                active = { background = activeButtonTexture, textColor = Color.white }
            };
            activeButtonStyle = new GUIStyle(buttonStyle)
            {
                fontStyle = FontStyle.Bold,
                normal = { background = activeButtonTexture, textColor = Color.white }
            };
            stylesReady = true;
        }

        private static Texture2D MakeTexture(Color color)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, color);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        private void OnGUI()
        {
            if (!overlayVisible) return;
            if (terrainRenderer == null || controller == null) return;
            EnsureStyles();

            float scale = Mathf.Max(1f, Screen.height / 1080f);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            Rect panel = new Rect(VirtualMargin, VirtualMargin, VirtualWidth, VirtualHeight);
            GUI.DrawTexture(panel, panelTexture);

            float x = VirtualMargin + 14f;
            float y = VirtualMargin + 10f;
            float innerWidth = VirtualWidth - 28f;

            GUI.Label(new Rect(x, y, innerWidth, 26f), "VOXEL PLANET — PLAYABLE DEMO", titleStyle);
            y += 30f;
            GUI.Label(new Rect(x, y, innerWidth, 24f), "Render mode: " + terrainRenderer.CurrentModeName, titleStyle);
            y += 28f;

            // Five runtime rendering mode buttons (2 columns, 3 rows).
            float buttonW = (innerWidth - 8f) * 0.5f;
            float buttonH = 30f;
            for (int i = 0; i < 5; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect r = new Rect(x + col * (buttonW + 8f), y + row * (buttonH + 4f), buttonW, buttonH);
                DemoRenderMode mode = (DemoRenderMode)i;
                bool active = terrainRenderer.CurrentMode == mode;
                if (GUI.Button(r, terrainRenderer.GetType() != null ? PlayableDemoTerrainRenderer.GetModeName(mode) : mode.ToString(), active ? activeButtonStyle : buttonStyle))
                {
                    terrainRenderer.SetRenderMode(mode);
                }
            }
            y += 3f * (buttonH + 4f) + 2f;

            string flashText = "Flashlight: " + (controller.FlashlightOn ? "ON" : "OFF") + "  [L]";
            if (GUI.Button(new Rect(x, y, innerWidth * 0.58f, 28f), flashText, controller.FlashlightOn ? activeButtonStyle : buttonStyle))
            {
                controller.ToggleFlashlight();
            }
            GUI.Label(new Rect(x + innerWidth * 0.60f, y + 4f, innerWidth * 0.40f, 22f), "LOD: " + controller.CurrentLodLabel, labelStyle);
            y += 34f;
            GUI.Label(new Rect(x, y, innerWidth, 22f), "Up: " + controller.CurrentUpAxisLabel + "   FPS: " + Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 0.0001f)), hintStyle);
            y += 24f;

            GUI.Label(new Rect(x, y, innerWidth, 20f), "WASD move  •  Mouse look  •  Space jump", labelStyle); y += 20f;
            GUI.Label(new Rect(x, y, innerWidth, 20f), "Left Shift sprint  •  L flashlight  •  R reset spawn", labelStyle); y += 20f;
            GUI.Label(new Rect(x, y, innerWidth, 20f), "F1 cycle render mode  •  F2 hide/show overlay", labelStyle); y += 20f;
            GUI.Label(new Rect(x, y, innerWidth, 20f), "Escape release cursor  •  Click scene to recapture mouse", labelStyle); y += 24f;

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                GUI.Label(new Rect(x, y, innerWidth, 20f), "Cursor free — use buttons or click the scene to look.", hintStyle);
            }

            GUI.matrix = previous;
        }

        private void OnDestroy()
        {
            if (panelTexture != null) Destroy(panelTexture);
            if (buttonTexture != null) Destroy(buttonTexture);
            if (activeButtonTexture != null) Destroy(activeButtonTexture);
        }
    }
}
