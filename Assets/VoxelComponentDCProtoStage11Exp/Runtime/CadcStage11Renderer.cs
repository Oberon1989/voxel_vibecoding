using System.Collections.Generic;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp
{
    // Stage 9 Unity rendering bridge. The accepted GPU geometry is bound to a
    // real MeshRenderer. The integrated wireframe uses the actual accepted
    // triangle indices and positions; only per-corner render attributes
    // (barycentric + display colour) are expanded. Rejected regions never
    // bind accepted geometry and show only a labelled diagnostic wire box.
    [ExecuteAlways]
    public sealed class CadcStage11Renderer : MonoBehaviour
    {
        public bool ShowWireframe = false;
        public bool ShowLODBoundaries = true;
        public bool ShowRejectedDiagnostic = true;
        public Color TerrainColor = new Color(0.42f, 0.56f, 0.34f, 1f);
        public Color WireColor = new Color(0.06f, 0.06f, 0.07f, 1f);
        public Color LodColor = new Color(1f, 0.75f, 0.1f, 1f);
        public Color RejectedColor = new Color(0.9f, 0.1f, 0.1f, 1f);

        public MeshFilter AcceptedMeshFilter { get; private set; }
        public MeshRenderer AcceptedMeshRenderer { get; private set; }
        public GameObject WireframeOverlay { get; private set; }
        public GameObject LodBoundaryOverlay { get; private set; }
        public GameObject RejectedDiagnostic { get; private set; }

        public string LastStatus { get; private set; } = "EMPTY";
        public uint LastRejectCode { get; private set; }
        public int LastAcceptedVertices { get; private set; }
        public int LastAcceptedTriangles { get; private set; }
        public int LastCellCount { get; private set; }
        public int LastRejectedCells { get; private set; }
        public float LastTotalMs { get; private set; }
        public long LastBufferBytes { get; private set; }
        public bool LastAcceptedBinding { get; private set; }
        public Material AcceptedMaterial { get; private set; }
        public CadcStage11WireData WireData { get; private set; } = new CadcStage11WireData();
        public string LastVisualMode { get; private set; } = "SHADED";
        public string LastWireDescription { get; private set; } = "none";

        private Mesh acceptedMesh;
        private Mesh integratedMesh;
        private Mesh wireMesh;
        private Mesh lodMesh;
        private Mesh rejectedMesh;
        private Material wireMat;
        private Material wireOnlyMat;
        private Material lodMat;
        private Material rejectedMat;
        private Material integratedMat;
        private Vector3[] lastVerts;
        private int[] lastIndices;
        private uint[] lastProv;

        private static Material MakeMaterial(Shader fallback, Color c)
        {
            Shader sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = fallback;
            var m = new Material(sh);
            m.color = c;
            m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }


        private static Material MakeUnlit(Color c)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh);
            m.color = c;
            m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }

        private static Material MakeIntegrated()
        {
            Shader sh = Resources.Load<Shader>("CadcStage11IntegratedWire");
            if (sh == null) sh = Shader.Find("Stage11/IntegratedTriangleWire");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh);
            m.color = Color.white;
            m.hideFlags = HideFlags.HideAndDontSave;
            return m;
        }

        public void EnsureComponents()
        {
            if (AcceptedMeshFilter == null) AcceptedMeshFilter = gameObject.GetComponent<MeshFilter>();
            if (AcceptedMeshFilter == null) AcceptedMeshFilter = gameObject.AddComponent<MeshFilter>();
            if (AcceptedMeshRenderer == null) AcceptedMeshRenderer = gameObject.GetComponent<MeshRenderer>();
            if (AcceptedMeshRenderer == null) AcceptedMeshRenderer = gameObject.AddComponent<MeshRenderer>();
            if (AcceptedMaterial == null) AcceptedMaterial = MakeMaterial(null, TerrainColor);
            if (wireMat == null) wireMat = MakeUnlit(WireColor);
            if (wireOnlyMat == null) wireOnlyMat = MakeUnlit(new Color(0.86f, 0.88f, 0.92f, 1f));
            if (lodMat == null) lodMat = MakeUnlit(LodColor);
            if (rejectedMat == null) rejectedMat = MakeUnlit(RejectedColor);
            if (integratedMat == null) integratedMat = MakeIntegrated();
        }

        private static void DestroyObject(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        private GameObject EnsureOverlay(GameObject overlay, string overlayName, Material mat, Mesh mesh)
        {
            if (overlay == null)
            {
                overlay = new GameObject(overlayName);
                overlay.transform.SetParent(transform, false);
                overlay.AddComponent<MeshFilter>();
                overlay.AddComponent<MeshRenderer>();
            }
            if (mesh == null) mesh = new Mesh { name = overlayName + "_Mesh" };
            var mf = overlay.GetComponent<MeshFilter>();
            var mr = overlay.GetComponent<MeshRenderer>();
            mf.sharedMesh = mesh;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return overlay;
        }

        private static Mesh BuildWireMesh(Vector3[] vertices, int[] triangles)
        {
            var set = new HashSet<long>();
            var lines = new List<Vector3>();
            int triCount = triangles.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                int a = triangles[t * 3], b = triangles[t * 3 + 1], c = triangles[t * 3 + 2];
                for (int e = 0; e < 3; e++)
                {
                    int u = e == 0 ? a : (e == 1 ? b : c);
                    int v = e == 0 ? b : (e == 1 ? c : a);
                    int lo = Mathf.Min(u, v), hi = Mathf.Max(u, v);
                    long key = ((long)lo << 32) | (uint)hi;
                    if (!set.Add(key)) continue;
                    lines.Add(vertices[lo]);
                    lines.Add(vertices[hi]);
                }
            }
            var m = new Mesh { name = "Stage11WireframeLines" };
            if (lines.Count > 0)
            {
                m.SetVertices(lines);
                var idx = new int[lines.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                m.SetIndices(idx, MeshTopology.Lines, 0);
            }
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildLodBoundaryMesh(Vector3[] vertices, int[] triangles, uint[] prov)
        {
            var lines = new List<Vector3>();
            if (prov != null && prov.Length == vertices.Length)
            {
                var seen = new HashSet<long>();
                int triCount = triangles.Length / 3;
                for (int t = 0; t < triCount; t++)
                {
                    int a = triangles[t * 3], b = triangles[t * 3 + 1], c = triangles[t * 3 + 2];
                    for (int e = 0; e < 3; e++)
                    {
                        int u = e == 0 ? a : (e == 1 ? b : c);
                        int v = e == 0 ? b : (e == 1 ? c : a);
                        uint lu = prov[u] & 7u, lv = prov[v] & 7u;
                        if (lu == lv) continue;
                        int lo = Mathf.Min(u, v), hi = Mathf.Max(u, v);
                        long key = ((long)lo << 32) | (uint)hi;
                        if (!seen.Add(key)) continue;
                        lines.Add(vertices[lo]);
                        lines.Add(vertices[hi]);
                    }
                }
            }
            var m = new Mesh { name = "Stage11LODBoundaryLines" };
            if (lines.Count > 0)
            {
                m.SetVertices(lines);
                var idx = new int[lines.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                m.SetIndices(idx, MeshTopology.Lines, 0);
            }
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildRejectedDiagnosticMesh()
        {
            // Diagnostic wire box only. Never assigned to the accepted renderer.
            var v = new List<Vector3>();
            float s = 0.5f;
            Vector3[] c = new Vector3[8];
            for (int i = 0; i < 8; i++)
                c[i] = new Vector3(((i & 1) == 0 ? -s : s), ((i & 2) == 0 ? -s : s), ((i & 4) == 0 ? -s : s));
            int[,] edges = { {0,1},{2,3},{4,5},{6,7},{0,2},{1,3},{4,6},{5,7},{0,4},{1,5},{2,6},{3,7} };
            for (int i = 0; i < 12; i++) { v.Add(c[edges[i,0]]); v.Add(c[edges[i,1]]); }
            var m = new Mesh { name = "Stage11RejectedDiagnosticBox" };
            m.SetVertices(v);
            var idx = new int[v.Count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            m.SetIndices(idx, MeshTopology.Lines, 0);
            m.RecalculateBounds();
            return m;
        }

        private void BuildIntegratedMesh(CadcStage11WireData wd, Color[] colors)
        {
            if (integratedMesh != null) { DestroyObject(integratedMesh); integratedMesh = null; }
            integratedMesh = new Mesh { name = "Stage11IntegratedWireMesh" };
            int N = wd.ExpandedVertexCount;
            if (N > 65000) integratedMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            integratedMesh.SetVertices(wd.Positions);
            integratedMesh.SetNormals(wd.Normals);
            var uv = new List<Vector3>(wd.Barycentric);
            integratedMesh.SetUVs(0, uv);
            var cols = new List<Color>(colors);
            integratedMesh.SetColors(cols);
            var idx = new int[N];
            for (int i = 0; i < N; i++) idx[i] = i;
            integratedMesh.SetTriangles(idx, 0, true);
            integratedMesh.RecalculateBounds();
        }

        public void ApplyResult(CadcRunResult r, float domainExtent = 0.75f)
        {
            EnsureComponents();
            LastAcceptedVertices = r.AcceptedVertexCount;
            LastAcceptedTriangles = r.AcceptedTriangleCount;
            LastCellCount = r.CellCountFinal;
            LastRejectedCells = r.RejectedCells;
            LastTotalMs = r.TotalTicksMs;
            LastBufferBytes = r.BufferMemoryBytes;
            LastRejectCode = r.RejectCode;

            if (!r.RegionValid)
            {
                LastAcceptedBinding = false;
                LastStatus = "REJECTED code " + r.RejectCode + " (rejected cells " + r.RejectedCells + ")";
                WireData = new CadcStage11WireData();
                LastWireDescription = "none (rejected)";
                AcceptedMeshRenderer.enabled = false;
                AcceptedMeshFilter.sharedMesh = null;
                if (acceptedMesh != null) { DestroyObject(acceptedMesh); acceptedMesh = null; }
                if (integratedMesh != null) { DestroyObject(integratedMesh); integratedMesh = null; }
                if (WireframeOverlay != null) WireframeOverlay.SetActive(false);
                if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(false);
                if (ShowRejectedDiagnostic)
                {
                    if (rejectedMesh == null) rejectedMesh = BuildRejectedDiagnosticMesh();
                    RejectedDiagnostic = EnsureOverlay(RejectedDiagnostic, "RejectedDiagnostic", rejectedMat, rejectedMesh);
                    RejectedDiagnostic.transform.localPosition = new Vector3(domainExtent * 0.5f, domainExtent * 0.5f, domainExtent * 0.5f);
                    RejectedDiagnostic.transform.localScale = new Vector3(domainExtent, domainExtent, domainExtent);
                    RejectedDiagnostic.SetActive(true);
                }
                else if (RejectedDiagnostic != null) RejectedDiagnostic.SetActive(false);
                return;
            }

            if (RejectedDiagnostic != null) RejectedDiagnostic.SetActive(false);
            LastAcceptedBinding = true;
            LastStatus = "ACCEPTED V=" + r.AcceptedVertexCount + " T=" + r.AcceptedTriangleCount;

            if (acceptedMesh != null) { DestroyObject(acceptedMesh); acceptedMesh = null; }
            if (wireMesh != null) { DestroyObject(wireMesh); wireMesh = null; }
            if (lodMesh != null) { DestroyObject(lodMesh); lodMesh = null; }

            var verts = new Vector3[r.AcceptedVertexCount];
            for (int i = 0; i < verts.Length; i++)
                verts[i] = new Vector3(r.AcceptedPositions[i * 3], r.AcceptedPositions[i * 3 + 1], r.AcceptedPositions[i * 3 + 2]);
            lastVerts = verts; lastIndices = r.AcceptedIndices; lastProv = r.AcceptedProv;
            acceptedMesh = new Mesh { name = "Stage11AcceptedMesh" };
            if (verts.Length > 65000) acceptedMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            acceptedMesh.SetVertices(verts);
            acceptedMesh.SetTriangles(r.AcceptedIndices, 0, true);
            acceptedMesh.RecalculateNormals();
            acceptedMesh.RecalculateBounds();
            AcceptedMeshFilter.sharedMesh = acceptedMesh;
            AcceptedMeshRenderer.sharedMaterial = AcceptedMaterial;
            AcceptedMeshRenderer.enabled = true;

            WireData = CadcStage11WireBuilder.BuildFromResult(r);
            BuildIntegratedMesh(WireData, WireData.LodColors);
            wireMesh = BuildWireMesh(verts, r.AcceptedIndices);
            WireframeOverlay = EnsureOverlay(WireframeOverlay, "WireframeOverlay", wireMat, wireMesh);
            WireframeOverlay.SetActive(false);
            lodMesh = BuildLodBoundaryMesh(verts, r.AcceptedIndices, r.AcceptedProv);
            LodBoundaryOverlay = EnsureOverlay(LodBoundaryOverlay, "LODBoundaryOverlay", lodMat, lodMesh);
            LodBoundaryOverlay.SetActive(false);
            LastVisualMode = "SHADED";
        }

        public void SetVisualMode(string mode, Material normalMaterial)
        {
            if (!LastAcceptedBinding || acceptedMesh == null || WireData == null || WireData.TriangleCount <= 0)
            {
                LastVisualMode = mode;
                return;
            }
            LastVisualMode = mode;
            bool useIntegrated = false;
            bool useVertexColor = false;
            bool wireOnly = false;
            Color[] cols = WireData.LodColors;
            if (mode == "SHADED_WIREFRAME") { useIntegrated = true; useVertexColor = false; }
            else if (mode == "LOD_SHADED_WIREFRAME") { useIntegrated = true; useVertexColor = true; cols = WireData.LodColors; }
            else if (mode == "COMPONENT_SHADED_WIREFRAME") { useIntegrated = true; useVertexColor = true; cols = WireData.ComponentColors; }
            else if (mode == "WIREFRAME_ONLY" || mode == "WIREFRAME") { wireOnly = true; }
            else if (mode == "NORMAL") { useIntegrated = false; }

            if (wireOnly)
            {
                AcceptedMeshRenderer.enabled = false;
                if (WireframeOverlay != null)
                {
                    var mr = WireframeOverlay.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = wireOnlyMat;
                    WireframeOverlay.SetActive(true);
                }
                LastWireDescription = "wireframe-only line overlay from actual " + WireData.TriangleCount + " triangles / " + WireData.EdgeCount + " unique edges";
                return;
            }

            AcceptedMeshRenderer.enabled = true;
            if (WireframeOverlay != null) WireframeOverlay.SetActive(false);
            if (useIntegrated)
            {
                BuildIntegratedMesh(WireData, cols);
                AcceptedMeshFilter.sharedMesh = integratedMesh;
                AcceptedMeshRenderer.sharedMaterial = integratedMat;
                integratedMat.SetColor("_TerrainColor", TerrainColor);
                integratedMat.SetColor("_WireColor", WireColor);
                integratedMat.SetFloat("_UseVertexColor", useVertexColor ? 1f : 0f);
                integratedMat.SetFloat("_WireOnly", 0f);
                integratedMat.SetFloat("_WireWidth", 1.35f);
                LastWireDescription = "integrated shaded + actual triangle wire; triangles=" + WireData.TriangleCount +
                    " expandedVertices=" + WireData.ExpandedVertexCount + " uniqueEdges=" + WireData.EdgeCount +
                    " mode=" + (useVertexColor ? (mode == "LOD_SHADED_WIREFRAME" ? "LOD provenance colours" : "component colours") : "shaded surface");
            }
            else if (mode == "NORMAL")
            {
                AcceptedMeshFilter.sharedMesh = acceptedMesh;
                if (normalMaterial != null) AcceptedMeshRenderer.sharedMaterial = normalMaterial;
                LastWireDescription = "normal visualisation of actual accepted mesh";
            }
            else
            {
                AcceptedMeshFilter.sharedMesh = acceptedMesh;
                AcceptedMeshRenderer.sharedMaterial = AcceptedMaterial;
                LastWireDescription = "shaded actual accepted mesh";
            }
        }

        public void SetWireframe(bool value)
        {
            if (!LastAcceptedBinding) return;
            SetVisualMode(value ? "WIREFRAME_ONLY" : "SHADED", null);
        }

        public void SetLODBoundary(bool value)
        {
            ShowLODBoundaries = value;
            if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(value && LastAcceptedBinding);
        }

        private void OnGUI()
        {
            string msg = "Stage 9 GPU Terrain: " + LastStatus + "\n" +
                "Cells: " + LastCellCount + "  RejectedCells: " + LastRejectedCells + "  Mode: " + LastVisualMode + "\n" +
                "Wire: " + LastWireDescription + "\n" +
                "LOD legend: L5 " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L5Color) +
                "  L6 " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.L6Color) +
                "  Mixed " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.MixedColor) + "\n" +
                "Component legend: 0 " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(0)) +
                "  1 " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(1)) +
                "  2 " + CadcStage11WireBuilder.Hex(CadcStage11WireBuilder.ComponentColor(2));
            GUI.Label(new Rect(10, 10, 720, 128), msg);
        }
    }
}
