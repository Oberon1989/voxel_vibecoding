using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VoxelComponentDCProtoStage10Exp
{
    /// <summary>
    /// Stage 9 render-only wire data builder. It reads the actual accepted
    /// triangle indices, positions, provenance and root keys. It never changes
    /// geometry or polygon connectivity. Vertex expansion is used only to carry
    /// per-triangle-corner barycentric coordinates and display colours.
    /// </summary>
    public sealed class CadcStage10WireData
    {
        public int TriangleCount;
        public int ExpandedVertexCount;
        public int EdgeCount;
        public int ComponentCount;
        public Vector3[] Positions;
        public Vector3[] Normals;
        public Vector3[] Barycentric;
        public Color[] LodColors;
        public Color[] ComponentColors;
        public string[] TriangleLod = new string[0];
        public int[] TriangleComponent = new int[0];
        public int[] TriangleIndices = new int[0];
        public List<string> EdgeKeys = new List<string>();
        public string ExpandedPositionsSha256 = "";
    }

    public static class CadcStage10WireBuilder
    {
        public static readonly Color L5Color = new Color(1.00f, 0.55f, 0.15f, 1f);
        public static readonly Color L6Color = new Color(0.22f, 0.68f, 1.00f, 1f);
        public static readonly Color MixedColor = new Color(0.95f, 0.25f, 0.86f, 1f);
        public static readonly Color[] ComponentPalette = new Color[]
        {
            new Color(0.95f, 0.30f, 0.25f, 1f),
            new Color(0.25f, 0.75f, 0.95f, 1f),
            new Color(0.40f, 0.85f, 0.35f, 1f),
            new Color(0.98f, 0.78f, 0.20f, 1f),
            new Color(0.75f, 0.45f, 0.95f, 1f),
            new Color(0.20f, 0.85f, 0.75f, 1f),
            new Color(0.95f, 0.55f, 0.75f, 1f),
            new Color(0.65f, 0.75f, 0.95f, 1f)
        };

        public static Color ComponentColor(int id)
        {
            return ComponentPalette[((id % ComponentPalette.Length) + ComponentPalette.Length) % ComponentPalette.Length];
        }

        public static string Hex(Color c)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}",
                Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255));
        }

        public static CadcStage10WireData BuildFromResult(CadcRunResult r)
        {
            if (r == null || !r.RegionValid || r.AcceptedVertexCount <= 0 || r.AcceptedTriangleCount <= 0 || r.AcceptedIndices == null)
                return new CadcStage10WireData();
            var verts = new Vector3[r.AcceptedVertexCount];
            for (int i = 0; i < verts.Length; i++)
                verts[i] = new Vector3(r.AcceptedPositions[i * 3], r.AcceptedPositions[i * 3 + 1], r.AcceptedPositions[i * 3 + 2]);
            return Build(verts, r.AcceptedIndices, r.AcceptedProv, r.AcceptedRootKeys);
        }

        public static CadcStage10WireData Build(Vector3[] verts, int[] indices, uint[] prov, uint[] rootKeys)
        {
            var d = new CadcStage10WireData();
            if (verts == null || indices == null || indices.Length == 0) return d;
            int T = indices.Length / 3;
            d.TriangleCount = T;
            d.TriangleIndices = new int[indices.Length];
            Array.Copy(indices, d.TriangleIndices, indices.Length);

            // Smooth vertex normals from the actual triangle stream.
            var normals = new Vector3[verts.Length];
            var faceN = new Vector3[T];
            for (int t = 0; t < T; t++)
            {
                int a = indices[t * 3], b = indices[t * 3 + 1], c = indices[t * 3 + 2];
                Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                faceN[t] = n;
                normals[a] += n; normals[b] += n; normals[c] += n;
            }
            for (int i = 0; i < normals.Length; i++)
            {
                float m = normals[i].magnitude;
                normals[i] = m > 1e-12f ? normals[i] / m : Vector3.up;
            }

            // Per-polygon LOD class from actual root ownership and vertex provenance.
            var polyMin = new Dictionary<uint, int>();
            var polyMax = new Dictionary<uint, int>();
            if (prov != null && rootKeys != null && rootKeys.Length >= T)
            {
                for (int t = 0; t < T; t++)
                {
                    uint rk = rootKeys[t];
                    for (int j = 0; j < 3; j++)
                    {
                        int vi = indices[t * 3 + j];
                        int lvl = vi < prov.Length ? (int)(prov[vi] & 7u) : 0;
                        if (!polyMin.TryGetValue(rk, out int mn) || lvl < mn) polyMin[rk] = lvl;
                        if (!polyMax.TryGetValue(rk, out int mx) || lvl > mx) polyMax[rk] = lvl;
                    }
                }
            }
            d.TriangleLod = new string[T];
            var lodClass = new int[T];
            for (int t = 0; t < T; t++)
            {
                int cls = 0;
                if (rootKeys != null && rootKeys.Length >= T && polyMin.TryGetValue(rootKeys[t], out int mn))
                {
                    int mx = polyMax[rootKeys[t]];
                    cls = mx > mn ? -1 : mn;
                }
                else if (prov != null)
                {
                    int l0 = (int)(prov[indices[t * 3]] & 7u);
                    int l1 = (int)(prov[indices[t * 3 + 1]] & 7u);
                    int l2 = (int)(prov[indices[t * 3 + 2]] & 7u);
                    int mn2 = Mathf.Min(l0, Mathf.Min(l1, l2));
                    int mx2 = Mathf.Max(l0, Mathf.Max(l1, l2));
                    cls = mx2 > mn2 ? -1 : mn2;
                }
                lodClass[t] = cls;
                d.TriangleLod[t] = cls < 0 ? "mixed" : cls.ToString(CultureInfo.InvariantCulture);
            }

            // Deterministic connected components from actual triangle indices.
            var parent = new int[verts.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x)
            {
                while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
                return x;
            }
            for (int t = 0; t < T; t++)
            {
                int a = Find(indices[t * 3]), b = Find(indices[t * 3 + 1]), c = Find(indices[t * 3 + 2]);
                if (b != a) parent[b] = a;
                c = Find(c);
                if (c != a) parent[c] = a;
            }
            var minVertexByRoot = new Dictionary<int, int>();
            for (int i = 0; i < verts.Length; i++)
            {
                int r = Find(i);
                if (!minVertexByRoot.TryGetValue(r, out int mv) || i < mv) minVertexByRoot[r] = i;
            }
            var rootsOrdered = new List<KeyValuePair<int, int>>(minVertexByRoot);
            rootsOrdered.Sort((a, b) => a.Value.CompareTo(b.Value));
            var compMap = new Dictionary<int, int>();
            for (int i = 0; i < rootsOrdered.Count; i++) compMap[rootsOrdered[i].Key] = i;
            d.ComponentCount = rootsOrdered.Count;
            d.TriangleComponent = new int[T];
            for (int t = 0; t < T; t++) d.TriangleComponent[t] = compMap[Find(indices[t * 3])];

            // Render-only expanded stream (3 vertices per actual triangle).
            int N = T * 3;
            d.ExpandedVertexCount = N;
            d.Positions = new Vector3[N];
            d.Normals = new Vector3[N];
            d.Barycentric = new Vector3[N];
            d.LodColors = new Color[N];
            d.ComponentColors = new Color[N];
            var seenEdges = new HashSet<long>();
            var edgeKeys = new List<string>();
            for (int t = 0; t < T; t++)
            {
                Color lc = lodClass[t] < 0 ? MixedColor : (lodClass[t] == 5 ? L5Color : L6Color);
                Color cc = ComponentColor(d.TriangleComponent[t]);
                for (int j = 0; j < 3; j++)
                {
                    int vi = indices[t * 3 + j];
                    int o = t * 3 + j;
                    d.Positions[o] = verts[vi];
                    d.Normals[o] = normals[vi];
                    d.Barycentric[o] = j == 0 ? new Vector3(1, 0, 0) : (j == 1 ? new Vector3(0, 1, 0) : new Vector3(0, 0, 1));
                    d.LodColors[o] = lc;
                    d.ComponentColors[o] = cc;
                    int u = indices[t * 3 + j], v = indices[t * 3 + (j + 1) % 3];
                    int lo = Mathf.Min(u, v), hi = Mathf.Max(u, v);
                    long key = ((long)lo << 32) | (uint)hi;
                    if (seenEdges.Add(key)) edgeKeys.Add(lo.ToString(CultureInfo.InvariantCulture) + "-" + hi.ToString(CultureInfo.InvariantCulture));
                }
            }
            edgeKeys.Sort(StringComparer.Ordinal);
            d.EdgeKeys = edgeKeys;
            d.EdgeCount = edgeKeys.Count;

            using (var sha = SHA256.Create())
            {
                var hs = new StringBuilder();
                for (int t = 0; t < T; t++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        Vector3 p = d.Positions[t * 3 + j];
                        hs.Append(string.Format(CultureInfo.InvariantCulture, "{0:F8},{1:F8},{2:F8};", p.x, p.y, p.z));
                    }
                }
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(hs.ToString()));
                var sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
                d.ExpandedPositionsSha256 = sb.ToString();
            }
            return d;
        }
    }
}
