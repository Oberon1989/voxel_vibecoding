using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelPlanetStage16
{
    /// <summary>
    /// Isolated Stage 16 demo. Builds the actual GPU-generated Stage 16 mesh via
    /// CadcStage16UnifiedRunner and displays it with fly camera, shaded/wireframe toggle and HUD.
    /// Only validated Stage 16 modes are exposed here: Phase C exterior terrain+craters and
    /// Phase A sphere variants (mixed L5/L6, uniform L5, uniform L6). Phase D cave/tunnel/overhang
    /// meshes are rejected by Stage 16 validation and are intentionally not shown as playable.
    /// </summary>
    public sealed class Stage16DemoController : MonoBehaviour
    {
        public Camera cam;
        public float moveSpeed = 320f;
        public float boostMultiplier = 4f;
        public float mouseSensitivity = 2.2f;
        public bool showHud = true;

        private sealed class ModeDef
        {
            public string Label;
            public string Name;
            public int LeafMode;
            public int FieldMode;
            public float Amplitude;
            public float CraterDepth;
            public float MaxFrequency;
            public float MinThickness;
        }

        private readonly ModeDef[] modes =
        {
            new ModeDef { Label = "Terrain + Craters (Phase C, validated)", Name = "P16_Demo_Terrain_Craters", LeafMode = 0, FieldMode = 1, Amplitude = 55f, CraterDepth = 35f, MaxFrequency = 1.85f, MinThickness = 0.112f },
            new ModeDef { Label = "Sphere mixed L5/L6 (Phase A, validated)", Name = "P16_Demo_MixedL5L6", LeafMode = 0, FieldMode = 0, Amplitude = 0f, CraterDepth = 0f, MaxFrequency = 1.85f, MinThickness = 0.112f },
            new ModeDef { Label = "Sphere uniform L5 (Phase A, validated)", Name = "P16_Demo_UniformL5", LeafMode = 1, FieldMode = 0, Amplitude = 0f, CraterDepth = 0f, MaxFrequency = 1.85f, MinThickness = 0.112f },
            new ModeDef { Label = "Sphere uniform L6 (Phase A, validated)", Name = "P16_Demo_UniformL6", LeafMode = 2, FieldMode = 0, Amplitude = 0f, CraterDepth = 0f, MaxFrequency = 1.85f, MinThickness = 0.112f },
        };

        private int modeIndex = 0;
        private GameObject planetObject;
        private GameObject wireObject;
        private Mesh planetMesh;
        private Mesh wireMesh;
        private Material planetMat;
        private Material wireMat;
        private string lastInfo = "Not built";
        private string lastError = "";
        private float yaw;
        private float pitch;

        public const float PlanetRadiusMetres = 500f;
        public const float Seed = 1602f;

        private void Start()
        {
            if (cam == null) cam = Camera.main;
            if (cam != null)
            {
                var e = cam.transform.eulerAngles;
                yaw = e.y; pitch = e.x;
            }
            Build(0);
        }

        private void Build(int idx)
        {
            modeIndex = Mathf.Clamp(idx, 0, modes.Length - 1);
            var def = modes[modeIndex];
            try
            {
                var cfg = new CadcStage16UnifiedConfig
                {
                    Name = def.Name,
                    Expected = "ACCEPT",
                    RequireMesh = 1,
                    FieldKind = 3,
                    Family = 100,
                    Seed = (int)Seed,
                    MaxFrequency = def.MaxFrequency,
                    MinThickness = def.MinThickness,
                    LeafMode = def.LeafMode,
                    PatchCap = 8,
                    P = new float[32],
                };
                cfg.P[0] = 0f; cfg.P[1] = 0f; cfg.P[2] = 0f;
                cfg.P[3] = PlanetRadiusMetres;
                cfg.P[4] = def.FieldMode;
                cfg.P[5] = def.Amplitude;
                cfg.P[6] = def.CraterDepth;
                cfg.P[7] = 1f;
                CadcStage16UnifiedResult r;
                using (var runner = new CadcStage16UnifiedRunner())
                {
                    r = runner.Build(cfg);
                }
                if (r.RegionFlags != 0 || r.AcceptedVertexCount == 0 || r.AcceptedTriangleCount == 0)
                {
                    lastError = "GPU build returned flags=0x" + r.RegionFlags.ToString("X") + " roots=" + r.Counters[0] + " v=" + r.AcceptedVertexCount + " t=" + r.AcceptedTriangleCount + "; nothing displayed.";
                    lastInfo = def.Label;
                    if (planetObject != null) planetObject.SetActive(false);
                    if (wireObject != null) wireObject.SetActive(false);
                    Debug.LogWarning("[Stage16Demo] " + lastError);
                    return;
                }
                lastError = "";
                var vcount = (int)r.AcceptedVertexCount;
                var tcount = (int)r.AcceptedTriangleCount;
                var verts = new Vector3[vcount];
                float ox = r.P[0], oy = r.P[1], oz = r.P[2];
                for (int i = 0; i < vcount; i++)
                {
                    verts[i] = new Vector3(
                        ox + (r.AcceptedPositions[i * 3 + 0] - 0.5f) * 1024f,
                        oy + (r.AcceptedPositions[i * 3 + 1] - 0.5f) * 1024f,
                        oz + (r.AcceptedPositions[i * 3 + 2] - 0.5f) * 1024f);
                }
                var tris = new int[tcount * 3];
                for (int i = 0; i < tcount * 3; i++) tris[i] = r.AcceptedIndices[i];
                if (planetMesh != null) Destroy(planetMesh);
                if (wireMesh != null) Destroy(wireMesh);
                planetMesh = new Mesh { name = "Stage16PlanetMesh" };
                planetMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                planetMesh.vertices = verts;
                planetMesh.triangles = tris;
                planetMesh.RecalculateNormals();
                planetMesh.RecalculateBounds();

                // Presentation-only wireframe line index from already GPU-generated triangle indices.
                // This does not generate or repair production topology; it is a display overlay.
                var edges = new HashSet<long>();
                var lineIdx = new List<int>(tcount * 6);
                for (int t = 0; t < tcount; t++)
                {
                    int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
                    AddEdge(edges, lineIdx, a, b);
                    AddEdge(edges, lineIdx, b, c);
                    AddEdge(edges, lineIdx, c, a);
                }
                wireMesh = new Mesh { name = "Stage16PlanetWireOverlay" };
                wireMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                wireMesh.vertices = verts;
                wireMesh.SetIndices(lineIdx.ToArray(), MeshTopology.Lines, 0);

                if (planetObject == null)
                {
                    planetObject = new GameObject("Stage16Planet_GPU_Mesh");
                    planetObject.transform.position = Vector3.zero;
                    planetObject.AddComponent<MeshFilter>();
                    planetObject.AddComponent<MeshRenderer>();
                }
                planetObject.SetActive(true);
                planetObject.GetComponent<MeshFilter>().sharedMesh = planetMesh;
                var mr = planetObject.GetComponent<MeshRenderer>();
                if (planetMat == null)
                {
                    var sh = Shader.Find("Standard");
                    if (sh == null) sh = Shader.Find("Diffuse");
                    planetMat = new Material(sh);
                    planetMat.color = new Color(0.55f, 0.67f, 0.78f, 1f);
                    if (planetMat.HasProperty("_Glossiness")) planetMat.SetFloat("_Glossiness", 0.12f);
                }
                mr.sharedMaterial = planetMat;

                if (wireObject == null)
                {
                    wireObject = new GameObject("Stage16Planet_WireOverlay");
                    wireObject.transform.position = Vector3.zero;
                    wireObject.AddComponent<MeshFilter>();
                    wireObject.AddComponent<MeshRenderer>();
                }
                wireObject.SetActive(true);
                wireObject.GetComponent<MeshFilter>().sharedMesh = wireMesh;
                var wr = wireObject.GetComponent<MeshRenderer>();
                if (wireMat == null)
                {
                    var wsh = Resources.Load<Shader>("Stage16WireOverlay");
                    if (wsh == null) wsh = Shader.Find("Sprites/Default");
                    wireMat = new Material(wsh);
                    if (wireMat.HasProperty("_Color")) wireMat.color = new Color(0.15f, 0.95f, 1f, 0.85f);
                }
                wr.sharedMaterial = wireMat;
                wr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                wr.receiveShadows = false;

                lastInfo = def.Label + "\nflags=0x" + r.RegionFlags.ToString("X") + " V=" + vcount + " T=" + tcount +
                            " geomHash=" + r.GeometryHash + "\nleafMode=" + def.LeafMode + " radius=" + PlanetRadiusMetres + "m seed=" + Seed;
                if (cam != null && modeIndex == 0 && Time.frameCount < 2) cam.transform.position = new Vector3(0f, 260f, 1500f);
                Debug.Log("[Stage16Demo] " + lastInfo.Replace("\n", " | "));
            }
            catch (Exception ex)
            {
                lastError = "Exception: " + ex.Message;
                Debug.LogException(ex);
            }
        }

        private static void AddEdge(HashSet<long> seen, List<int> lineIdx, int a, int b)
        {
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            long key = ((long)lo << 32) | (uint)hi;
            if (seen.Add(key)) { lineIdx.Add(a); lineIdx.Add(b); }
        }

        private void Update()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;

            if (Input.GetKeyDown(KeyCode.Alpha1)) Build(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Build(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Build(2);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Build(3);
            if (Input.GetKeyDown(KeyCode.R)) Build(modeIndex);
            if (Input.GetKeyDown(KeyCode.F) && wireObject != null) wireObject.SetActive(!wireObject.activeSelf);
            if (Input.GetKeyDown(KeyCode.H)) showHud = !showHud;

            if (Input.GetMouseButton(1))
            {
                yaw += Input.GetAxisRaw("Mouse X") * mouseSensitivity;
                pitch -= Input.GetAxisRaw("Mouse Y") * mouseSensitivity;
                pitch = Mathf.Clamp(pitch, -89f, 89f);
            }
            cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            float speed = moveSpeed * (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? boostMultiplier : 1f);
            Vector3 dir = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) dir += cam.transform.forward;
            if (Input.GetKey(KeyCode.S)) dir -= cam.transform.forward;
            if (Input.GetKey(KeyCode.D)) dir += cam.transform.right;
            if (Input.GetKey(KeyCode.A)) dir -= cam.transform.right;
            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space)) dir += Vector3.up;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl)) dir -= Vector3.up;
            if (dir.sqrMagnitude > 0.001f)
                cam.transform.position += dir.normalized * speed * Time.deltaTime;
        }

        private void OnGUI()
        {
            if (!showHud) return;
            var style = new GUIStyle(GUI.skin.box);
            style.alignment = TextAnchor.UpperLeft;
            style.fontSize = 12;
            style.wordWrap = true;
            string hud =
                "STAGE 16 GPU VOXEL PLANET DEMO (isolated prototype)\n" +
                "Mode [" + (modeIndex + 1) + "/" + modes.Length + "]: " + modes[modeIndex].Label + "\n" +
                lastInfo + "\n" +
                (lastError.Length > 0 ? "ERROR: " + lastError + "\n" : "") +
                "Contacts: Right Mouse = look | WASD = move | Q/E or Ctrl/Space = down/up | Shift = boost\n" +
                "Keys: 1 Terrain+Craters | 2 Mixed L5/L6 | 3 Uniform L5 | 4 Uniform L6 | R rebuild | F wireframe | H HUD\n" +
                "LOD: only validated leaf modes L5/L6 exist; L0-L4 hierarchy and camera-driven 2:1 balancing are NOT implemented.\n" +
                "Volumetric features: caves, tunnels and overhang were REJECTED by topology validation in Phase D and are not shown.\n" +
                "Collision: none (free-fly). This is not an exact volumetric collision representation.\n" +
                "Geometry: actual GPU readback (CadcStage16UnifiedRunner); wire overlay is presentation-only.";
            GUI.Box(new Rect(10, 10, 560, 250), hud, style);
        }
    }
}
