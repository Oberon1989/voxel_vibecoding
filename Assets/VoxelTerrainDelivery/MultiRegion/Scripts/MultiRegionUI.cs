using UnityEngine;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>
    /// IMGUI overlay for the multi-region inspection scene. F2 hides/shows the
    /// overlay; F4 toggles projected region and LOD labels. No project packages
    /// or scene assets are required.
    /// </summary>
    public sealed class MultiRegionUI : MonoBehaviour
    {
        public MultiRegionFirstPersonController controller;
        public MultiRegionTerrainRenderer terrainRenderer;

        public bool overlayVisible = true;
        public bool showRegionLabels = true;

        public static bool OverlayVisible { get; private set; } = true;
        public static bool LabelsVisible { get; private set; } = true;

        private const float VirtualWidth = 470f;
        private const float VirtualHeight = 668f;
        private const float VirtualMargin = 18f;

        private GUIStyle panelStyle;
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle hintStyle;
        private GUIStyle buttonStyle;
        private GUIStyle activeButtonStyle;
        private GUIStyle regionLabelStyle;
        private Texture2D panelTexture;
        private Texture2D buttonTexture;
        private Texture2D activeButtonTexture;
        private Texture2D labelBackgroundTexture;
        private bool stylesReady;

        public bool ShowRegionLabels => showRegionLabels;
        public string CurrentModeLabel => terrainRenderer != null ? terrainRenderer.CurrentModeName : "Shaded";
        public string CurrentConfigLabel => terrainRenderer != null ? terrainRenderer.CurrentConfigurationName : "Unknown";
        public string CurrentScenarioLabel => terrainRenderer != null ? terrainRenderer.CurrentScenarioName : "Unknown";
        public string CurrentNoisePresetLabel => terrainRenderer != null ? terrainRenderer.CurrentNoisePresetName : "Original";
        public string CurrentLodLayoutLabel
        {
            get
            {
                if (terrainRenderer == null) return "LOD layout: unknown";
                return "LOD layout: [" + string.Join(",", terrainRenderer.RegionLods) + "]  (0=0.25 1=0.50 2=1.00)";
            }
        }

        /// <summary>Selects a noise preset from UI/test code and resets the player to that surface.</summary>
        public void SelectNoisePreset(int index)
        {
            if (terrainRenderer == null) return;
            if (!terrainRenderer.SetNoisePreset(index)) return;
            if (controller != null) controller.ResetToSpawn();
        }

        /// <summary>Selects one of the A-E LOD configurations.</summary>
        public void SelectConfiguration(int index)
        {
            if (terrainRenderer != null) terrainRenderer.SetConfiguration(index);
        }

        private void Awake()
        {
            if (controller == null) controller = FindAnyObjectByType<MultiRegionFirstPersonController>();
            if (terrainRenderer == null) terrainRenderer = FindAnyObjectByType<MultiRegionTerrainRenderer>();
            OverlayVisible = overlayVisible;
            LabelsVisible = showRegionLabels;
        }

        private void OnEnable()
        {
            OverlayVisible = overlayVisible;
            LabelsVisible = showRegionLabels;
        }

        private void OnDisable()
        {
            OverlayVisible = false;
            LabelsVisible = false;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) ToggleOverlay();
            if (Input.GetKeyDown(KeyCode.F4)) ToggleLabels();
        }

        public void ToggleOverlay()
        {
            overlayVisible = !overlayVisible;
            OverlayVisible = overlayVisible;
        }

        public void ToggleLabels()
        {
            showRegionLabels = !showRegionLabels;
            LabelsVisible = showRegionLabels;
        }

        public void SetLabels(bool visible)
        {
            showRegionLabels = visible;
            LabelsVisible = visible;
        }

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
            panelTexture = MakeTexture(new Color(0.035f, 0.055f, 0.08f, 0.88f));
            buttonTexture = MakeTexture(new Color(0.12f, 0.17f, 0.23f, 0.96f));
            activeButtonTexture = MakeTexture(new Color(0.16f, 0.42f, 0.62f, 0.98f));
            labelBackgroundTexture = MakeTexture(new Color(0.02f, 0.03f, 0.05f, 0.78f));

            panelStyle = new GUIStyle { normal = { background = panelTexture } };
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.92f, 0.97f, 1.0f) }
            };
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                normal = { textColor = new Color(0.86f, 0.90f, 0.95f) }
            };
            hintStyle = new GUIStyle(labelStyle)
            {
                fontSize = 13,
                normal = { textColor = new Color(0.70f, 0.78f, 0.86f) }
            };
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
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
            regionLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = labelBackgroundTexture, textColor = new Color(1.0f, 0.95f, 0.65f) }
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

            GUI.Label(new Rect(x, y, innerWidth, 26f), "MULTI-REGION GPU VOXEL — LOD STRESS DEMO", titleStyle);
            y += 28f;
            GUI.Label(new Rect(x, y, innerWidth, 22f), "LOD config: " + terrainRenderer.CurrentConfigurationName, labelStyle);
            y += 21f;
            GUI.Label(new Rect(x, y, innerWidth, 20f), CurrentLodLayoutLabel, hintStyle);
            y += 21f;
            GUI.Label(new Rect(x, y, innerWidth, 22f), "Scenario: " + terrainRenderer.CurrentScenarioName, labelStyle);
            y += 22f;
            GUI.Label(new Rect(x, y, innerWidth, 22f), "Noise preset: " + terrainRenderer.CurrentNoisePresetName, labelStyle);
            y += 24f;

            // Three fixed noise detail presets (Original / Detailed / High Detail).
            float presetW = (innerWidth - 16f) / 3f;
            for (int i = 0; i < MultiRegionNoisePresets.Count; i++)
            {
                Rect r = new Rect(x + i * (presetW + 8f), y, presetW, 28f);
                bool active = terrainRenderer.NoisePreset == i;
                if (GUI.Button(r, MultiRegionNoisePresets.All[i].name, active ? activeButtonStyle : buttonStyle))
                    SelectNoisePreset(i);
            }
            y += 34f;
            GUI.Label(new Rect(x, y, innerWidth, 22f), "Render mode: " + terrainRenderer.CurrentModeName, labelStyle);
            y += 26f;

            // Five rendering mode buttons.
            float buttonW = (innerWidth - 8f) * 0.5f;
            float buttonH = 28f;
            for (int i = 0; i < 5; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect r = new Rect(x + col * (buttonW + 8f), y + row * (buttonH + 4f), buttonW, buttonH);
                MultiRegionRenderMode mode = (MultiRegionRenderMode)i;
                bool active = terrainRenderer.CurrentMode == mode;
                if (GUI.Button(r, MultiRegionTerrainRenderer.GetModeName(mode), active ? activeButtonStyle : buttonStyle))
                    terrainRenderer.SetRenderMode(mode);
            }
            y += 3f * (buttonH + 4f) + 4f;

            // Five LOD configuration buttons A-E.
            for (int i = 0; i < MultiRegionConfigurations.All.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect r = new Rect(x + col * (buttonW + 8f), y + row * (buttonH + 4f), buttonW, buttonH);
                bool active = terrainRenderer.CurrentConfigurationIndex == i;
                string label = MultiRegionConfigurations.All[i].id + " — " + MultiRegionConfigurations.All[i].name.Substring(4);
                if (GUI.Button(r, label, active ? activeButtonStyle : buttonStyle))
                    SelectConfiguration(i);
            }
            y += 3f * (buttonH + 4f) + 4f;

            float halfW = (innerWidth - 8f) * 0.5f;
            if (GUI.Button(new Rect(x, y, halfW, 28f), "Boundaries: " + (terrainRenderer.ShowRegionBoundaries ? "ON" : "OFF") + " [F3]", terrainRenderer.ShowRegionBoundaries ? activeButtonStyle : buttonStyle))
                terrainRenderer.ToggleRegionBoundaries();
            if (GUI.Button(new Rect(x + halfW + 8f, y, halfW, 28f), "Labels: " + (showRegionLabels ? "ON" : "OFF") + " [F4]", showRegionLabels ? activeButtonStyle : buttonStyle))
                ToggleLabels();
            y += 34f;

            if (GUI.Button(new Rect(x, y, halfW, 28f), "Flashlight: " + (controller.FlashlightOn ? "ON" : "OFF") + " [L]", controller.FlashlightOn ? activeButtonStyle : buttonStyle))
                controller.ToggleFlashlight();
            GUI.Label(new Rect(x + halfW + 10f, y + 4f, halfW - 4f, 22f), "Region: " + controller.CurrentRegionLabel, labelStyle);
            y += 34f;

            GUI.Label(new Rect(x, y, innerWidth, 20f), "Up: " + controller.CurrentUpAxisLabel + "   FPS: " + Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 0.0001f)), hintStyle);
            y += 22f;

            GUI.Label(new Rect(x, y, innerWidth, 19f), "WASD move  •  Mouse look  •  Space jump  •  Left Shift sprint", labelStyle); y += 19f;
            GUI.Label(new Rect(x, y, innerWidth, 19f), "F1 render mode  •  F2 UI visibility  •  F3 region boundaries", labelStyle); y += 19f;
            GUI.Label(new Rect(x, y, innerWidth, 19f), "F4 labels  •  F5 LOD config A–E  •  F6 noise preset", labelStyle); y += 19f;
            GUI.Label(new Rect(x, y, innerWidth, 19f), "R reset player  •  L flashlight  •  Escape release cursor", labelStyle); y += 19f;
            GUI.Label(new Rect(x, y, innerWidth, 19f), "Click the scene to recapture the mouse.", hintStyle); y += 22f;

            if (Cursor.lockState != CursorLockMode.Locked)
                GUI.Label(new Rect(x, y, innerWidth, 19f), "Cursor free — use buttons or click the scene to look.", hintStyle);

            // Projected region and LOD labels (F4).
            if (showRegionLabels)
            {
                Camera cam = terrainRenderer.viewCamera != null ? terrainRenderer.viewCamera : Camera.main;
                if (cam != null)
                {
                    for (int r = 0; r < MultiRegionTerrainRenderer.RegionCount; r++)
                    {
                        Vector3 origin = terrainRenderer.GetRegionOrigin(r);
                        Vector3 world = origin + new Vector3(4f, 13.5f, 4f);
                        Vector3 sp = cam.WorldToScreenPoint(world);
                        if (sp.z <= 0.05f) continue;
                        float vx = sp.x / scale;
                        float vy = (Screen.height - sp.y) / scale;
                        int lod = terrainRenderer.RegionLods[r];
                        string text = "R" + r + " " + MultiRegionConfigurations.LodShort(lod) + " h=" + MultiRegionConfigurations.LodStep(lod).ToString("F2");
                        Rect lr = new Rect(vx - 62f, vy - 11f, 124f, 22f);
                        GUI.Label(lr, text, regionLabelStyle);
                    }
                }
            }

            GUI.matrix = previous;
        }

        private void OnDestroy()
        {
            if (panelTexture != null) Destroy(panelTexture);
            if (buttonTexture != null) Destroy(buttonTexture);
            if (activeButtonTexture != null) Destroy(activeButtonTexture);
            if (labelBackgroundTexture != null) Destroy(labelBackgroundTexture);
        }
    }
}
