using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

namespace VoxelComponentDCProtoStage11Exp
{
    public sealed class CadcStage11PolyCase
    {
        public string Name;
        public uint Flags; // bit0 broken cycle, bit1 missing boundary edge (malformed test inputs)
        public List<Vector2> Points = new List<Vector2>();
        public bool ExpectedValid;
        public string ExpectedReason;
    }

    public sealed class CadcStage11Config
    {
        public string Name;
        public string Kind; // ROOT, FACE, CELL, MESH, POLY, MIXED, EMPTY
        public int FieldKind; // 0 empty, 1 wave, 2 plane sheets
        public int RootK;
        public int ChannelCount;
        public int Level = 6;
        public float Regularizer = 0.05f;
        public float EMax = 0.005f;
        public int RequireMesh = 1;
        public int MixedLodMode = 0;
        public int ReverseTraversal = 0;
        public Vector4[] PlaneN = new Vector4[5];
        public float[] PlaneD = new float[5];
        public List<CadcStage11PolyCase> PolyCases = new List<CadcStage11PolyCase>();
        public string Expected;
    }

    public static class CadcStage11Configs
    {
        public const int RootCap = 8;
        public const int ContourCap = 4;
        public const int SheetCap = 4;

        public static CadcStage11Config RootWave(int roots, int reverse = 0)
        {
            var c = new CadcStage11Config
            {
                Name = "S9_Root_" + roots + (reverse != 0 ? "_Reversed" : ""),
                Kind = "ROOT", FieldKind = 1, RootK = roots, ChannelCount = 0,
                RequireMesh = 0, ReverseTraversal = reverse,
                Expected = roots > 8 ? "EXPLICIT_ROOT_OVERFLOW" : "ROOTS_" + roots
            };
            return c;
        }

        public static float[] PlaneOffsets(int n)
        {
            switch (n)
            {
                case 1: return new[] { 0.35f };
                case 2: return new[] { 0.33f, 0.37f };
                case 3: return new[] { 0.32f, 0.35f, 0.38f };
                case 4: return new[] { 0.31f, 0.33f, 0.35f, 0.37f };
                case 5: return new[] { 0.305f, 0.325f, 0.345f, 0.365f, 0.385f };
                default: return new float[0];
            }
        }

        public static CadcStage11Config PlaneSheets(int n, string kind = "MESH", string name = null)
        {
            var c = new CadcStage11Config
            {
                Name = name ?? ("S9_" + kind + "_" + n + "Sheets"),
                Kind = kind, FieldKind = 2, RootK = 0, ChannelCount = n,
                Level = 6, Regularizer = 0.05f, EMax = 0.005f, RequireMesh = 1,
                Expected = n > SheetCap ? "EXPLICIT_CAPACITY_OVERFLOW" : "ACCEPT"
            };
            float[] offs = PlaneOffsets(n);
            for (int i = 0; i < 5; i++)
            {
                c.PlaneN[i] = new Vector4(1f, 0f, 0f, 0f);
                c.PlaneD[i] = i < offs.Length ? offs[i] : 0f;
            }
            return c;
        }

        public static CadcStage11Config MixedLodUnsupported()
        {
            var c = PlaneSheets(2, "MIXED", "S9_MixedLod_MultiContour_Unsupported");
            c.MixedLodMode = 1;
            c.RequireMesh = 1;
            c.Expected = "EXPLICIT_MIXED_LOD_UNSUPPORTED";
            return c;
        }

        public static List<CadcStage11PolyCase> BuildPolyCases()
        {
            var l = new List<CadcStage11PolyCase>();
            Func<string, bool, string, CadcStage11PolyCase> nc = delegate(string n, bool ok, string why)
            {
                return new CadcStage11PolyCase { Name = n, ExpectedValid = ok, ExpectedReason = why };
            };
            var c0 = nc("Triangle", true, "convex_simple"); c0.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0.8f) }); l.Add(c0);
            var c1 = nc("ConvexQuad", true, "convex_simple"); c1.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }); l.Add(c1);
            var c2 = nc("ConcavePentagon", true, "concave_simple"); c2.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(0, 1) }); l.Add(c2);
            var c3 = nc("ConcaveSevenGon", true, "concave_simple");
            double[] radii = { 1.0, 0.55, 1.0, 1.0, 0.45, 1.0, 1.0 };
            for (int i = 0; i < 7; i++)
            {
                double a = 2.0 * Math.PI * i / 7.0;
                c3.Points.Add(new Vector2((float)(1.6 + radii[i] * Math.Cos(a)), (float)(1.6 + radii[i] * Math.Sin(a))));
            }
            l.Add(c3);
            var c4 = nc("ConvexOctagon", true, "convex_simple");
            for (int i = 0; i < 8; i++)
            {
                double a = 2.0 * Math.PI * i / 8.0;
                c4.Points.Add(new Vector2((float)(1.5 + Math.Cos(a)), (float)(1.5 + Math.Sin(a))));
            }
            l.Add(c4);
            var c5 = nc("NonSimpleBowtie", false, "self_intersecting"); c5.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 1) }); l.Add(c5);
            var c6 = nc("ReversedQuad", false, "reversed_cycle"); c6.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }); l.Add(c6);
            var c7 = nc("BrokenCycle", false, "broken_cycle"); c7.Flags = 1; c7.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0.2f) }); l.Add(c7);
            var c8 = nc("MissingBoundaryEdge", false, "missing_boundary_edge"); c8.Flags = 2; c8.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }); l.Add(c8);
            var c9 = nc("DuplicateAdjacentVertex", false, "broken_cycle"); c9.Points.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(0, 1) }); l.Add(c9);
            return l;
        }

        public static CadcStage11Config PolygonTests()
        {
            var c = new CadcStage11Config { Name = "S9_PolygonTests", Kind = "POLY", FieldKind = 0, ChannelCount = 0, RequireMesh = 0, Expected = "GPU_VS_CPU_EARCLIP" };
            c.PolyCases = BuildPolyCases();
            return c;
        }

        public static CadcStage11Config Empty()
        {
            return new CadcStage11Config { Name = "S9_EmptyField", Kind = "EMPTY", FieldKind = 0, ChannelCount = 0, RequireMesh = 1, Expected = "ZERO_GEOMETRY_REJECT" };
        }

        public static List<CadcStage11Config> All()
        {
            var l = new List<CadcStage11Config>();
            for (int k = 0; k <= 9; k++) l.Add(RootWave(k));
            l.Add(RootWave(3, 1));
            for (int n = 1; n <= 5; n++) l.Add(PlaneSheets(n, "FACE", "S9_Face_" + n + "Contours"));
            for (int n = 1; n <= 5; n++) l.Add(PlaneSheets(n, "CELL", "S9_Cell_" + n + "Sheets"));
            l.Add(PlaneSheets(1, "MESH", "S9_Mesh_1Sheet"));
            l.Add(PlaneSheets(3, "MESH", "S9_Mesh_3Sheets"));
            l.Add(PlaneSheets(4, "MESH", "S9_Mesh_4Sheets"));
            l.Add(MixedLodUnsupported());
            l.Add(PolygonTests());
            l.Add(Empty());
            return l;
        }
    }

    public sealed class CadcStage11BindingRecord
    {
        public string Phase;
        public string Kernel;
        public int Groups;
        public int UavCount;
        public int SrvCount;
        public string[] Uavs;
        public string[] Srvs;
        public double WallMs;
    }

    public sealed class CadcStage11RootInfo
    {
        public int EdgeIndex;
        public uint EdgeKey;
        public uint Status;
        public List<uint> Sheets = new List<uint>();
        public List<float> Ts = new List<float>();
        public List<uint> Ordinals = new List<uint>();
        public List<float> Positions = new List<float>();
    }

    public sealed class CadcStage11ContourInfo
    {
        public int FaceIndex;
        public uint FaceKey;
        public uint Sheet;
        public uint RootCount;
        public uint KeyLo, KeyHi;
        public List<uint> RootLo = new List<uint>();
        public List<uint> RootHi = new List<uint>();
    }

    public sealed class CadcStage11SheetVertInfo
    {
        public int Slot;
        public uint CellKey, Sheet, Component, Status, RootCount, ContourCount, Level;
        public float X, Y, Z, Residual, MinEig, MaxEig, GeomErr;
    }

    public sealed class CadcStage11PolyInfo
    {
        public int Slot;
        public uint Key, Sheet, Component, Level, SourceEdge, Ordinal;
        public int[] V;
        public float[] P;
    }

    public sealed class CadcStage11Result
    {
        public string Name;
        public bool RegionValid;
        public uint RejectCode;
        public uint RegionFlags;
        public uint[] Counters;
        public uint[] EdgeRootCount;
        public uint[] EdgeStatus;
        public List<CadcStage11RootInfo> Roots = new List<CadcStage11RootInfo>();
        public uint[] FaceContourCount;
        public uint[] FaceStatus;
        public List<CadcStage11ContourInfo> Contours = new List<CadcStage11ContourInfo>();
        public List<CadcStage11SheetVertInfo> SheetVerts = new List<CadcStage11SheetVertInfo>();
        public uint[] CellSheetCount;
        public List<CadcStage11PolyInfo> Polys = new List<CadcStage11PolyInfo>();
        public int AcceptedVertexCount;
        public int AcceptedTriangleCount;
        public float[] AcceptedPositions;
        public int[] AcceptedIndices;
        public uint[] AcceptedProv;
        public uint[] AcceptedRootKeys;
        public uint[] AcceptedMeta;
        public uint[] DrawArgs;
        public uint[] TestStatus;
        public uint[] TestTriCount;
        public uint[] TestTriangles;
        public List<CadcStage11BindingRecord> Bindings = new List<CadcStage11BindingRecord>();
        public Dictionary<string, double> PassMs = new Dictionary<string, double>();
        public double TotalWallMs;
        public long BufferMemoryBytes;
        public long PeakScratchBytes;
        public int DispatchCount;
        public uint HashInputTriangles;
        public int[] DebugMeshIndices = new int[0];
        public uint[] DebugMeshTriMeta = new uint[0];
    }

    public sealed class CadcStage11MultiRootRunner : IDisposable
    {
        public const int NCELL = 10;
        public const int NNODE = 11;
        public const int EdgeCap = 8;
        public const int ContourCap = 4;
        public const int SheetCap = 4;
        public const int EdgeCount = 3 * NNODE * NNODE * NNODE;
        public const int FaceCount = 3 * NNODE * NCELL * NCELL;
        public const int CellCount = NCELL * NCELL * NCELL;
        public const int VertSlots = CellCount * SheetCap;
        public const int PolySlots = EdgeCount * EdgeCap;
        public const int PolyCap = 32768;
        public const int MeshMaxTri = PolyCap * 2;
        public const int HashSize = 65536;
        public const int TestCap = 32;
        public const int TestMaxVerts = 16;
        public const int TestMaxTri = 14;

        private const int W_Root = 8;
        private const int W_Contour = 24;
        private const int W_SheetVert = 16;
        private const int W_Poly = 40;
        private const int W_Hash = 4;
        private const int W_TriMeta = 4;
        private const int W_TestIn = 52;

        private readonly ComputeShader sh;
        private readonly int kClearCounters, kClearFlags, kClearEdges, kClearFaces, kClearCells, kClearPolySlots, kClearHash, kClearTest;
        private readonly int kRootDetect, kRootOrder, kFaceContours, kCellQef, kPolygons;
        private readonly int kScanInitVerts, kScanInitPolys, kScanStep, kTriPolys, kTriTests;
        private readonly int kBuildHash, kCheckHash, kSetMeshCount, kValidateMesh, kFinalize;

        private readonly ComputeBuffer Counters = new ComputeBuffer(256, 4);
        private readonly ComputeBuffer RegionFlags = new ComputeBuffer(1, 4);
        private readonly ComputeBuffer EdgeRoots = new ComputeBuffer(EdgeCount * EdgeCap, 32);
        private readonly ComputeBuffer EdgeRootCount = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer EdgeStatus = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer FaceContours = new ComputeBuffer(FaceCount * ContourCap, 96);
        private readonly ComputeBuffer FaceContourCount = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer FaceStatus = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer SheetVerts = new ComputeBuffer(VertSlots, 64);
        private readonly ComputeBuffer CellSheetCount = new ComputeBuffer(CellCount, 4);
        private readonly ComputeBuffer Polys = new ComputeBuffer(PolyCap, 160);
        private readonly ComputeBuffer PolyValid = new ComputeBuffer(PolyCap, 4);
        private readonly ComputeBuffer MeshHash = new ComputeBuffer(HashSize, 16);
        private readonly ComputeBuffer MeshIndices = new ComputeBuffer(MeshMaxTri * 3, 4);
        private readonly ComputeBuffer TriMetaOut = new ComputeBuffer(MeshMaxTri, 16);
        private readonly ComputeBuffer ScanA = new ComputeBuffer(PolyCap, 4);
        private readonly ComputeBuffer ScanB = new ComputeBuffer(PolyCap, 4);
        private readonly ComputeBuffer PolyTests = new ComputeBuffer(TestCap, 208);
        private readonly ComputeBuffer TestTriangles = new ComputeBuffer(TestCap * TestMaxTri * 3, 4);
        private readonly ComputeBuffer TestTriCount = new ComputeBuffer(TestCap, 4);
        private readonly ComputeBuffer TestStatus = new ComputeBuffer(TestCap, 4);
        private readonly ComputeBuffer AcceptedPos = new ComputeBuffer(VertSlots * 3, 4);
        private readonly ComputeBuffer AcceptedProv = new ComputeBuffer(VertSlots, 4);
        private readonly ComputeBuffer AcceptedIdx = new ComputeBuffer(MeshMaxTri * 3, 4);
        private readonly ComputeBuffer AcceptedRoot = new ComputeBuffer(MeshMaxTri, 4);
        private readonly ComputeBuffer AcceptedMeta = new ComputeBuffer(8, 4);
        private readonly ComputeBuffer DrawArgs = new ComputeBuffer(8, 4);

        private readonly List<CadcStage11BindingRecord> bindings = new List<CadcStage11BindingRecord>();
        private readonly Dictionary<string, double> passMs = new Dictionary<string, double>();
        private readonly Stopwatch totalWatch = new Stopwatch();
        private int dispatchCount;
        private readonly uint[] probeCounters = new uint[256];

        private static readonly string[] U_ClearCounters = { "Counters" };
        private static readonly string[] U_ClearFlags = { "RegionFlags" };
        private static readonly string[] U_ClearEdges = { "EdgeRoots", "EdgeRootCount", "EdgeStatus" };
        private static readonly string[] U_ClearFaces = { "FaceContours", "FaceContourCount", "FaceStatus" };
        private static readonly string[] U_ClearCells = { "SheetVerts", "CellSheetCount" };
        private static readonly string[] U_ClearPolySlots = { "Polys", "PolyValid" };
        private static readonly string[] U_ClearHash = { "MeshHash" };
        private static readonly string[] U_ClearTest = { "TestTriangles", "TestTriCount", "TestStatus" };
        private static readonly string[] U_RootDetect = { "EdgeRoots", "EdgeRootCount", "EdgeStatus", "Counters", "RegionFlags" };
        private static readonly string[] S_RootDetect = { };
        private static readonly string[] U_RootOrder = { "EdgeRoots", "EdgeStatus", "Counters", "RegionFlags" };
        private static readonly string[] S_RootOrder = { "EdgeRootCount" };
        private static readonly string[] U_FaceContours = { "FaceContours", "FaceContourCount", "FaceStatus", "Counters", "RegionFlags" };
        private static readonly string[] S_FaceContours = { "EdgeRoots", "EdgeRootCount" };
        private static readonly string[] U_CellQef = { "SheetVerts", "CellSheetCount", "Counters", "RegionFlags" };
        private static readonly string[] S_CellQef = { "EdgeRoots", "EdgeRootCount", "FaceContours", "FaceContourCount" };
        private static readonly string[] U_Polygons = { "Polys", "PolyValid", "Counters", "RegionFlags" };
        private static readonly string[] S_Polygons = { "EdgeRoots", "EdgeRootCount", "SheetVerts" };
        private static readonly string[] U_ScanInitPolys = { "ScanA" };
        private static readonly string[] S_ScanInitPolys = { "PolyValid" };
        private static readonly string[] U_ScanStep = { "ScanB" };
        private static readonly string[] S_ScanStep = { "ScanA" };
        private static readonly string[] U_SetMeshCount = { "Counters" };
        private static readonly string[] U_TriPolys = { "MeshIndices", "TriMetaOut", "Counters", "RegionFlags" };
        private static readonly string[] S_TriPolys = { "Polys", "PolyValid", "ScanB" };
        private static readonly string[] U_BuildHash = { "MeshHash", "Counters", "RegionFlags" };
        private static readonly string[] S_BuildHash = { "MeshIndices" };
        private static readonly string[] U_CheckHash = { "Counters", "RegionFlags" };
        private static readonly string[] S_CheckHash = { "MeshHash", "SheetVerts" };
        private static readonly string[] U_ValidateMesh = { "Counters", "RegionFlags" };
        private static readonly string[] S_ValidateMesh = { "MeshIndices", "SheetVerts", "TriMetaOut" };
        private static readonly string[] U_ScanInitVerts = { "ScanA" };
        private static readonly string[] S_ScanInitVerts = { "SheetVerts" };
        private static readonly string[] U_TriTests = { "TestTriangles", "TestTriCount", "TestStatus", "Counters" };
        private static readonly string[] S_TriTests = { "PolyTests" };
        private static readonly string[] U_Finalize = { "AcceptedPos", "AcceptedProv", "AcceptedIdx", "AcceptedRoot", "AcceptedMeta", "DrawArgs", "Counters" };
        private static readonly string[] S_Finalize = { "RegionFlags", "ScanA", "SheetVerts", "MeshIndices", "TriMetaOut" };

        public CadcStage11MultiRootRunner()
        {
            sh = Resources.Load<ComputeShader>("CadcStage11MultiRootGpu");
            if (sh == null) throw new InvalidOperationException("Stage11 multi-root compute shader not found");
            kClearCounters = sh.FindKernel("S9_ClearCounters");
            kClearFlags = sh.FindKernel("S9_ClearFlags");
            kClearEdges = sh.FindKernel("S9_ClearEdges");
            kClearFaces = sh.FindKernel("S9_ClearFaces");
            kClearCells = sh.FindKernel("S9_ClearCells");
            kClearPolySlots = sh.FindKernel("S9_ClearPolySlots");
            kClearHash = sh.FindKernel("S9_ClearHash");
            kClearTest = sh.FindKernel("S9_ClearTest");
            kRootDetect = sh.FindKernel("S9_RootDetect");
            kRootOrder = sh.FindKernel("S9_RootOrder");
            kFaceContours = sh.FindKernel("S9_FaceContours");
            kCellQef = sh.FindKernel("S9_CellQEF");
            kPolygons = sh.FindKernel("S9_Polygons");
            kScanInitVerts = sh.FindKernel("S9_ScanInitVerts");
            kScanInitPolys = sh.FindKernel("S9_ScanInitPolys");
            kScanStep = sh.FindKernel("S9_ScanStep");
            kTriPolys = sh.FindKernel("S9_TriangulatePolys");
            kTriTests = sh.FindKernel("S9_TriangulateTests");
            kBuildHash = sh.FindKernel("S9_BuildMeshHash");
            kCheckHash = sh.FindKernel("S9_CheckMeshHash");
            kSetMeshCount = sh.FindKernel("S9_SetMeshCount");
            kValidateMesh = sh.FindKernel("S9_ValidateMesh");
            kFinalize = sh.FindKernel("S9_Finalize");
        }

        public long BufferBytes
        {
            get
            {
                ComputeBuffer[] all = { Counters, RegionFlags, EdgeRoots, EdgeRootCount, EdgeStatus, FaceContours, FaceContourCount, FaceStatus,
                    SheetVerts, CellSheetCount, Polys, PolyValid, MeshHash, MeshIndices, TriMetaOut, ScanA, ScanB, PolyTests,
                    TestTriangles, TestTriCount, TestStatus, AcceptedPos, AcceptedProv, AcceptedIdx, AcceptedRoot, AcceptedMeta, DrawArgs };
                long n = 0;
                foreach (var b in all) n += (long)b.count * (long)b.stride;
                return n;
            }
        }

        private ComputeBuffer GetBuffer(string n)
        {
            if (n.StartsWith("R_")) n = n.Substring(2);
            switch (n)
            {
                case "Counters": return Counters;
                case "RegionFlags": return RegionFlags;
                case "EdgeRoots": return EdgeRoots;
                case "EdgeRootCount": return EdgeRootCount;
                case "EdgeStatus": return EdgeStatus;
                case "FaceContours": return FaceContours;
                case "FaceContourCount": return FaceContourCount;
                case "FaceStatus": return FaceStatus;
                case "SheetVerts": return SheetVerts;
                case "CellSheetCount": return CellSheetCount;
                case "Polys": return Polys;
                case "PolyValid": return PolyValid;
                case "MeshHash": return MeshHash;
                case "MeshIndices": return MeshIndices;
                case "TriMetaOut": return TriMetaOut;
                case "ScanA": return ScanA;
                case "ScanB": return ScanB;
                case "PolyTests": return PolyTests;
                case "TestTriangles": return TestTriangles;
                case "TestTriCount": return TestTriCount;
                case "TestStatus": return TestStatus;
                case "AcceptedPos": return AcceptedPos;
                case "AcceptedProv": return AcceptedProv;
                case "AcceptedIdx": return AcceptedIdx;
                case "AcceptedRoot": return AcceptedRoot;
                case "AcceptedMeta": return AcceptedMeta;
                case "DrawArgs": return DrawArgs;
                default: throw new ArgumentException("Unknown Stage11 buffer " + n);
            }
        }

        private void Timed(string phase, int kernel, int groups, string[] uavs, string[] srvs, ComputeBuffer scanSource = null, ComputeBuffer scanTarget = null)
        {
            if (uavs.Length > 8) throw new InvalidOperationException("UAV budget exceeded in " + phase + ": " + uavs.Length);
            foreach (string s in srvs) sh.SetBuffer(kernel, "R_" + s, scanSource != null && s == "ScanA" ? scanSource : GetBuffer(s));
            foreach (string u in uavs) sh.SetBuffer(kernel, u, scanTarget != null && u == "ScanB" ? scanTarget : GetBuffer(u));
            var rec = new CadcStage11BindingRecord
            {
                Phase = phase, Kernel = phase, Groups = groups,
                UavCount = uavs.Length, SrvCount = srvs.Length, Uavs = (string[])uavs.Clone(), Srvs = (string[])srvs.Clone()
            };
            var sw = Stopwatch.StartNew();
            sh.Dispatch(kernel, Mathf.Max(1, groups), 1, 1);
            // Diagnostic-only synchronization to measure phase completion wall time.
            Counters.GetData(probeCounters);
            sw.Stop();
            rec.WallMs = sw.Elapsed.TotalMilliseconds;
            bindings.Add(rec);
            dispatchCount++;
            double prev;
            if (!passMs.TryGetValue(phase, out prev)) prev = 0.0;
            passMs[phase] = prev + sw.Elapsed.TotalMilliseconds;
        }

        public CadcStage11Result Build(CadcStage11Config c)
        {
            bindings.Clear(); passMs.Clear(); dispatchCount = 0;
            totalWatch.Restart();
            SetupUniforms(c);

            // Clear phase.
            Timed("S9_ClearCounters", kClearCounters, 1, U_ClearCounters, new string[0]);
            Timed("S9_ClearFlags", kClearFlags, 1, U_ClearFlags, new string[0]);
            Timed("S9_ClearEdges", kClearEdges, (EdgeCount + 63) / 64, U_ClearEdges, new string[0]);
            Timed("S9_ClearFaces", kClearFaces, (FaceCount + 63) / 64, U_ClearFaces, new string[0]);
            Timed("S9_ClearCells", kClearCells, (CellCount + 63) / 64, U_ClearCells, new string[0]);
            Timed("S9_ClearPolySlots", kClearPolySlots, (PolyCap + 63) / 64, U_ClearPolySlots, new string[0]);
            Timed("S9_ClearHash", kClearHash, (HashSize + 63) / 64, U_ClearHash, new string[0]);
            Timed("S9_ClearTest", kClearTest, (TestCap + 63) / 64, U_ClearTest, new string[0]);

            // GPU topology phases.
            Timed("S9_RootDetect", kRootDetect, (EdgeCount + 63) / 64, U_RootDetect, S_RootDetect);
            Timed("S9_RootOrder", kRootOrder, (EdgeCount + 63) / 64, U_RootOrder, S_RootOrder);
            Timed("S9_FaceContours", kFaceContours, (FaceCount + 63) / 64, U_FaceContours, S_FaceContours);
            Timed("S9_CellQEF", kCellQef, (CellCount + 63) / 64, U_CellQef, S_CellQef);
            Timed("S9_Polygons", kPolygons, (EdgeCount + 63) / 64, U_Polygons, S_Polygons);

            // Polygon-slot prefix scan (15 steps over 32768 slots; ends in ScanB).
            Timed("S9_ScanInitPolys", kScanInitPolys, (PolyCap + 63) / 64, U_ScanInitPolys, S_ScanInitPolys);
            ComputeBuffer src = ScanA, dst = ScanB;
            for (int off = 1; off < PolyCap; off <<= 1)
            {
                sh.SetInt("S9ScanOffset", off); sh.SetInt("S9ScanCount", PolyCap);
                Timed("S9_ScanStep", kScanStep, (PolyCap + 63) / 64, U_ScanStep, S_ScanStep, src, dst);
                ComputeBuffer t = src; src = dst; dst = t;
            }
            // After 15 steps src == ScanB.
            int polyFinalScan = 0;
            Timed("S9_SetMeshCount", kSetMeshCount, 1, U_SetMeshCount, new string[0]);
            Timed("S9_TriangulatePolys", kTriPolys, (PolyCap + 63) / 64, U_TriPolys, S_TriPolys);
            Counters.GetData(probeCounters);
            int triCount = (int)(probeCounters[53] = probeCounters[50] * 2u);
            if (triCount > MeshMaxTri) triCount = MeshMaxTri;

            if (triCount > 0)
            {
                Timed("S9_BuildMeshHash", kBuildHash, (triCount * 3 + 63) / 64, U_BuildHash, S_BuildHash);
                Timed("S9_CheckMeshHash", kCheckHash, (HashSize + 63) / 64, U_CheckHash, S_CheckHash);
                Timed("S9_ValidateMesh", kValidateMesh, (triCount + 63) / 64, U_ValidateMesh, S_ValidateMesh);
            }

            // Vertex-slot prefix scan (12 steps over 4096 slots; ends in ScanA).
            Timed("S9_ScanInitVerts", kScanInitVerts, (VertSlots + 63) / 64, U_ScanInitVerts, S_ScanInitVerts);
            src = ScanA; dst = ScanB;
            for (int off = 1; off < VertSlots; off <<= 1)
            {
                sh.SetInt("S9ScanOffset", off); sh.SetInt("S9ScanCount", VertSlots);
                Timed("S9_ScanStep", kScanStep, (VertSlots + 63) / 64, U_ScanStep, S_ScanStep, src, dst);
                ComputeBuffer t = src; src = dst; dst = t;
            }
            // After 12 steps src == ScanA.

            if (c.PolyCases != null && c.PolyCases.Count > 0)
            {
                UploadPolyTests(c);
                Timed("S9_TriangulateTests", kTriTests, TestCap, U_TriTests, S_TriTests);
            }

            Timed("S9_Finalize", kFinalize, (VertSlots + 63) / 64, U_Finalize, S_Finalize);
            totalWatch.Stop();

            var r = Readback(c);
            return r;
        }

        private void SetupUniforms(CadcStage11Config c)
        {
            sh.SetInt("S9FieldKind", c.FieldKind);
            sh.SetInt("S9RootK", c.RootK);
            sh.SetInt("S9ChannelCount", c.ChannelCount);
            sh.SetInt("S9GridN", NCELL);
            sh.SetFloat("S9Regularizer", c.Regularizer);
            sh.SetFloat("S9EMax", c.EMax);
            sh.SetInt("S9Level", c.Level);
            sh.SetInt("S9RequireMesh", c.RequireMesh);
            sh.SetInt("S9MixedLodMode", c.MixedLodMode);
            sh.SetInt("S9ReverseTraversal", c.ReverseTraversal);
            sh.SetVectorArray("PlaneN", c.PlaneN);
            var pd = new Vector4[5];
            for (int i = 0; i < 5; i++) pd[i] = new Vector4(c.PlaneD[i], 0f, 0f, 0f);
            sh.SetVectorArray("PlaneD", pd);
        }

        private void UploadPolyTests(CadcStage11Config c)
        {
            var words = new uint[TestCap * W_TestIn];
            for (int ci = 0; ci < c.PolyCases.Count && ci < TestCap; ci++)
            {
                var pc = c.PolyCases[ci];
                int b = ci * W_TestIn;
                words[b + 0] = (uint)ci;
                words[b + 1] = (uint)pc.Points.Count;
                words[b + 2] = 1u;
                words[b + 3] = pc.Flags;
                for (int i = 0; i < pc.Points.Count && i < TestMaxVerts; i++)
                {
                    words[b + 4 + i] = BitConverter.ToUInt32(BitConverter.GetBytes(pc.Points[i].x), 0);
                    words[b + 20 + i] = BitConverter.ToUInt32(BitConverter.GetBytes(pc.Points[i].y), 0);
                    words[b + 36 + i] = BitConverter.ToUInt32(BitConverter.GetBytes(0f), 0);
                }
            }
            PolyTests.SetData(words);
        }

        private CadcStage11Result Readback(CadcStage11Config c)
        {
            var r = new CadcStage11Result { Name = c.Name };
            r.Counters = new uint[256]; Counters.GetData(r.Counters);
            var flags = new uint[1]; RegionFlags.GetData(flags); r.RegionFlags = flags[0];
            r.AcceptedMeta = new uint[8]; AcceptedMeta.GetData(r.AcceptedMeta);
            r.DrawArgs = new uint[8]; DrawArgs.GetData(r.DrawArgs);
            r.AcceptedVertexCount = (int)r.AcceptedMeta[0];
            r.AcceptedTriangleCount = (int)r.AcceptedMeta[1];
            r.RegionValid = r.AcceptedMeta[2] == 1u;
            r.RejectCode = r.AcceptedMeta[3];
            r.BufferMemoryBytes = BufferBytes;
            r.PeakScratchBytes = r.BufferMemoryBytes;
            r.TotalWallMs = totalWatch.Elapsed.TotalMilliseconds;
            r.DispatchCount = dispatchCount;
            r.HashInputTriangles = r.Counters[53];
            foreach (var b in bindings) r.Bindings.Add(b);
            foreach (var kv in passMs) r.PassMs[kv.Key] = kv.Value;

            r.EdgeRootCount = new uint[EdgeCount]; EdgeRootCount.GetData(r.EdgeRootCount);
            r.EdgeStatus = new uint[EdgeCount]; EdgeStatus.GetData(r.EdgeStatus);
            var rootWords = new uint[EdgeCount * EdgeCap * W_Root]; EdgeRoots.GetData(rootWords);
            for (int e = 0; e < EdgeCount; e++)
            {
                int n = (int)r.EdgeRootCount[e];
                if (n <= 0) continue;
                var ri = new CadcStage11RootInfo { EdgeIndex = e, Status = r.EdgeStatus[e], EdgeKey = rootWords[e * EdgeCap * W_Root] };
                for (int k = 0; k < n && k < EdgeCap; k++)
                {
                    int b = (e * EdgeCap + k) * W_Root;
                    ri.EdgeKey = rootWords[b + 0];
                    ri.Ordinals.Add(rootWords[b + 1]);
                    ri.Sheets.Add(rootWords[b + 2]);
                    ri.Ts.Add(BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 4]), 0));
                    ri.Positions.Add(BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 5]), 0));
                    ri.Positions.Add(BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 6]), 0));
                    ri.Positions.Add(BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 7]), 0));
                }
                r.Roots.Add(ri);
            }

            r.FaceContourCount = new uint[FaceCount]; FaceContourCount.GetData(r.FaceContourCount);
            r.FaceStatus = new uint[FaceCount]; FaceStatus.GetData(r.FaceStatus);
            var contourWords = new uint[FaceCount * ContourCap * W_Contour]; FaceContours.GetData(contourWords);
            for (int f = 0; f < FaceCount; f++)
            {
                int n = (int)r.FaceContourCount[f];
                for (int ci = 0; ci < n && ci < ContourCap; ci++)
                {
                    int b = (f * ContourCap + ci) * W_Contour;
                    var co = new CadcStage11ContourInfo
                    {
                        FaceIndex = f, FaceKey = contourWords[b + 0], Sheet = contourWords[b + 1],
                        RootCount = contourWords[b + 2], KeyLo = contourWords[b + 4], KeyHi = contourWords[b + 5]
                    };
                    for (int k = 0; k < (int)co.RootCount; k++)
                    {
                        co.RootLo.Add(contourWords[b + 8 + k]);
                        co.RootHi.Add(contourWords[b + 16 + k]);
                    }
                    r.Contours.Add(co);
                }
            }

            r.CellSheetCount = new uint[CellCount]; CellSheetCount.GetData(r.CellSheetCount);
            var svWords = new uint[VertSlots * W_SheetVert]; SheetVerts.GetData(svWords);
            for (int v = 0; v < VertSlots; v++)
            {
                int b = v * W_SheetVert;
                uint status = svWords[b + 3];
                if (status == 0xFFFFFFFFu) continue;
                r.SheetVerts.Add(new CadcStage11SheetVertInfo
                {
                    Slot = v, CellKey = svWords[b + 0], Sheet = svWords[b + 1], Component = svWords[b + 2], Status = status,
                    X = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 4]), 0),
                    Y = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 5]), 0),
                    Z = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 6]), 0),
                    Residual = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 7]), 0),
                    MinEig = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 8]), 0),
                    MaxEig = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 9]), 0),
                    GeomErr = BitConverter.ToSingle(BitConverter.GetBytes(svWords[b + 10]), 0),
                    RootCount = svWords[b + 12], ContourCount = svWords[b + 13], Level = svWords[b + 14]
                });
            }

            var pv = new uint[PolyCap]; PolyValid.GetData(pv);
            var polyWords = new uint[PolyCap * W_Poly]; Polys.GetData(polyWords);
            for (int s = 0; s < PolyCap; s++)
            {
                if (pv[s] == 0u) continue;
                int b = s * W_Poly;
                var pi = new CadcStage11PolyInfo
                {
                    Slot = s, Key = polyWords[b + 0], Sheet = polyWords[b + 1], Component = polyWords[b + 2],
                    Level = polyWords[b + 3], SourceEdge = polyWords[b + 5], Ordinal = polyWords[b + 7],
                    V = new int[4], P = new float[12]
                };
                for (int i = 0; i < 4; i++) pi.V[i] = (int)polyWords[b + 8 + i];
                for (int i = 0; i < 12; i++) pi.P[i] = BitConverter.ToSingle(BitConverter.GetBytes(polyWords[b + 16 + i]), 0);
                r.Polys.Add(pi);
            }

            int av = r.AcceptedVertexCount, at = r.AcceptedTriangleCount;
            if (av > 0)
            {
                var pos = new float[VertSlots * 3]; AcceptedPos.GetData(pos);
                r.AcceptedPositions = new float[av * 3]; Array.Copy(pos, r.AcceptedPositions, av * 3);
                var prov = new uint[VertSlots]; AcceptedProv.GetData(prov);
                r.AcceptedProv = new uint[av]; Array.Copy(prov, r.AcceptedProv, av);
            }
            else
            {
                r.AcceptedPositions = new float[0]; r.AcceptedProv = new uint[0];
            }
            if (at > 0)
            {
                var idx = new int[MeshMaxTri * 3]; AcceptedIdx.GetData(idx);
                r.AcceptedIndices = new int[at * 3]; Array.Copy(idx, r.AcceptedIndices, at * 3);
                var rk = new uint[MeshMaxTri]; AcceptedRoot.GetData(rk);
                r.AcceptedRootKeys = new uint[at]; Array.Copy(rk, r.AcceptedRootKeys, at);
            }
            else
            {
                r.AcceptedIndices = new int[0]; r.AcceptedRootKeys = new uint[0];
            }

            var dbgIdx = new int[MeshMaxTri * 3]; MeshIndices.GetData(dbgIdx);
            int dbgCount = (int)Math.Min(r.Counters[53], (uint)MeshMaxTri);
            r.DebugMeshIndices = new int[dbgCount * 3]; Array.Copy(dbgIdx, r.DebugMeshIndices, r.DebugMeshIndices.Length);
            var dbgMeta = new uint[MeshMaxTri * W_TriMeta]; TriMetaOut.GetData(dbgMeta);
            r.DebugMeshTriMeta = new uint[dbgCount * W_TriMeta]; Array.Copy(dbgMeta, r.DebugMeshTriMeta, r.DebugMeshTriMeta.Length);
            r.TestStatus = new uint[TestCap]; TestStatus.GetData(r.TestStatus);
            r.TestTriCount = new uint[TestCap]; TestTriCount.GetData(r.TestTriCount);
            r.TestTriangles = new uint[TestCap * TestMaxTri * 3]; TestTriangles.GetData(r.TestTriangles);
            return r;
        }

        public void Dispose()
        {
            ComputeBuffer[] all = { Counters, RegionFlags, EdgeRoots, EdgeRootCount, EdgeStatus, FaceContours, FaceContourCount, FaceStatus,
                SheetVerts, CellSheetCount, Polys, PolyValid, MeshHash, MeshIndices, TriMetaOut, ScanA, ScanB, PolyTests,
                TestTriangles, TestTriCount, TestStatus, AcceptedPos, AcceptedProv, AcceptedIdx, AcceptedRoot, AcceptedMeta, DrawArgs };
            foreach (var b in all) if (b != null) b.Dispose();
        }
    }
}
