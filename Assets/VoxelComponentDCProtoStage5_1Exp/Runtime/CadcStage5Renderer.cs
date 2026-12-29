using System.Collections.Generic;
using UnityEngine;

namespace VoxelComponentDCProtoStage5_1Exp
{
    // Stage 5 Unity rendering bridge. Accepted GPU geometry is bound to a real
    // MeshRenderer. Diagnostic overlays are separate objects and never carry
    // accepted geometry. Rejected regions clear the accepted mesh.
    [ExecuteAlways]
    public sealed class CadcStage5Renderer : MonoBehaviour
    {
        public bool ShowWireframe = false;
        public bool ShowLODBoundaries = true;
        public bool ShowRejectedDiagnostic = true;
        public Color TerrainColor = new Color(0.42f, 0.56f, 0.34f, 1f);
        public Color WireColor = new Color(0.08f, 0.08f, 0.08f, 1f);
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

        private Mesh acceptedMesh;
        private Mesh wireMesh;
        private Mesh lodMesh;
        private Mesh rejectedMesh;
        private Material wireMat;
        private Material lodMat;
        private Material rejectedMat;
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
            // Avoid asset serialization; these are runtime/debug materials.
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
            if (wireMat == null) wireMat = MakeMaterial(null, WireColor);
            if (lodMat == null) lodMat = MakeMaterial(null, LodColor);
            if (rejectedMat == null) rejectedMat = MakeMaterial(null, RejectedColor);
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
            var m = new Mesh { name = "Stage5Wireframe" };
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
            var m = new Mesh { name = "Stage5LODBoundary" };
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
            var m = new Mesh { name = "Stage5RejectedDiagnosticBox" };
            m.SetVertices(v);
            var idx = new int[v.Count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            m.SetIndices(idx, MeshTopology.Lines, 0);
            m.RecalculateBounds();
            return m;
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
                // Rejected regions never receive accepted geometry.
                LastAcceptedBinding = false;
                LastStatus = "REJECTED code " + r.RejectCode + " (rejected cells " + r.RejectedCells + ")";
                AcceptedMeshRenderer.enabled = false;
                AcceptedMeshFilter.sharedMesh = null;
                if (acceptedMesh != null) { DestroyObject(acceptedMesh); acceptedMesh = null; }
                if (WireframeOverlay != null) WireframeOverlay.SetActive(false);
                if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(false);
                if (ShowRejectedDiagnostic)
                {
                    if (rejectedMesh == null) rejectedMesh = new Mesh { name = "RejectedDiagnostic_Mesh" };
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
            acceptedMesh = new Mesh { name = "Stage5AcceptedMesh" };
            if (verts.Length > 65000) acceptedMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            acceptedMesh.SetVertices(verts);
            acceptedMesh.SetTriangles(r.AcceptedIndices, 0, true);
            acceptedMesh.RecalculateNormals();
            acceptedMesh.RecalculateBounds();
            AcceptedMeshFilter.sharedMesh = acceptedMesh;
            AcceptedMeshRenderer.sharedMaterial = AcceptedMaterial;
            AcceptedMeshRenderer.enabled = true;

            if (ShowWireframe)
            {
                if (wireMesh == null) wireMesh = new Mesh { name = "WireframeOverlay_Mesh" };
                WireframeOverlay = EnsureOverlay(WireframeOverlay, "WireframeOverlay", wireMat, wireMesh);
                wireMesh = BuildWireMesh(verts, r.AcceptedIndices);
                WireframeOverlay.GetComponent<MeshFilter>().sharedMesh = wireMesh;
                WireframeOverlay.SetActive(true);
            }
            else if (WireframeOverlay != null) WireframeOverlay.SetActive(false);

            if (ShowLODBoundaries)
            {
                if (lodMesh == null) lodMesh = new Mesh { name = "LODBoundaryOverlay_Mesh" };
                LodBoundaryOverlay = EnsureOverlay(LodBoundaryOverlay, "LODBoundaryOverlay", lodMat, lodMesh);
                lodMesh = BuildLodBoundaryMesh(verts, r.AcceptedIndices, r.AcceptedProv);
                LodBoundaryOverlay.GetComponent<MeshFilter>().sharedMesh = lodMesh;
                LodBoundaryOverlay.SetActive(true);
            }
            else if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(false);
        }

        public void SetWireframe(bool value)
        {
            ShowWireframe = value;
            if (!LastAcceptedBinding || lastVerts == null) { if (WireframeOverlay != null) WireframeOverlay.SetActive(false); return; }
            if (value)
            {
                if (wireMesh != null) { DestroyObject(wireMesh); wireMesh = null; }
                wireMesh = BuildWireMesh(lastVerts, lastIndices);
                WireframeOverlay = EnsureOverlay(WireframeOverlay, "WireframeOverlay", wireMat, wireMesh);
                WireframeOverlay.GetComponent<MeshFilter>().sharedMesh = wireMesh;
                WireframeOverlay.SetActive(true);
            }
            else if (WireframeOverlay != null) WireframeOverlay.SetActive(false);
        }

        public void SetLODBoundary(bool value)
        {
            ShowLODBoundaries = value;
            if (!LastAcceptedBinding || lastVerts == null) { if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(false); return; }
            if (value)
            {
                if (lodMesh != null) { DestroyObject(lodMesh); lodMesh = null; }
                lodMesh = BuildLodBoundaryMesh(lastVerts, lastIndices, lastProv);
                LodBoundaryOverlay = EnsureOverlay(LodBoundaryOverlay, "LODBoundaryOverlay", lodMat, lodMesh);
                LodBoundaryOverlay.GetComponent<MeshFilter>().sharedMesh = lodMesh;
                LodBoundaryOverlay.SetActive(true);
            }
            else if (LodBoundaryOverlay != null) LodBoundaryOverlay.SetActive(false);
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(10, 10, 560, 110),
                "Stage 5 GPU Terrain: " + LastStatus + "\n" +
                "Cells: " + LastCellCount + "  RejectedCells: " + LastRejectedCells + "\n" +
                "Buffer bytes: " + LastBufferBytes + "  Total ms: " + LastTotalMs.ToString("F2"));
        }
    }
}
