using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace VoxelComponentDCProtoStage12Exp
{
    [Serializable]
    public sealed class CadcStage12UnifiedConfig
    {
        public string Name;
        public string Expected;
        public int ChannelCount;
        public float[] PlaneD = new float[8];
        public int ReverseTraversal;
        public int RequireMesh = 1;
        public bool RunPolyTests = true;
        public int FieldKind;
        public int Family;
        public int Seed;
        public float[] P = new float[32];
        public float MaxFrequency;
        public float MinThickness;

        public static CadcStage12UnifiedConfig Planes(string name, int count, float[] ys, int reverse, int requireMesh, string expected)
        {
            var c = new CadcStage12UnifiedConfig { Name = name, ChannelCount = count, ReverseTraversal = reverse, RequireMesh = requireMesh, Expected = expected, FieldKind = count > 0 ? 2 : 0 };
            for (int i = 0; i < 8; i++) c.PlaneD[i] = (i < ys.Length) ? ys[i] : 0f;
            return c;
        }

        public static CadcStage12UnifiedConfig Density(string name, int family, float[] p, int seed, float maxFreq, float minThick, int reverse, int requireMesh, string expected)
        {
            var c = new CadcStage12UnifiedConfig { Name = name, FieldKind = 3, Family = family, Seed = seed, MaxFrequency = maxFreq, MinThickness = minThick, ReverseTraversal = reverse, RequireMesh = requireMesh, Expected = expected };
            for (int i = 0; i < 32; i++) c.P[i] = (i < p.Length) ? p[i] : 0f;
            return c;
        }

        public static List<CadcStage12UnifiedConfig> All()
        {
            var l = new List<CadcStage12UnifiedConfig>();
            l.Add(Planes("U1_OneSheet_MixedLOD", 1, new[] { 0.462f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("U2_TwoRoots_TwoContours_TwoSheets_MixedLOD", 2, new[] { 0.450f, 0.470f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("U3_ThreeRoots_ThreeContours_ThreeSheets_MixedLOD", 3, new[] { 0.450f, 0.458f, 0.466f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("U4_FourRoots_FourContours_FourSheets_MixedLOD", 4, new[] { 0.450f, 0.456f, 0.462f, 0.468f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("U4_ReversedTraversal", 4, new[] { 0.450f, 0.456f, 0.462f, 0.468f }, 1, 1, "ACCEPT_MIXED_LOD_MATCH_FORWARD"));
            l.Add(Planes("U5_FiveSheetCapacityOverflow", 5, new[] { 0.445f, 0.452f, 0.459f, 0.466f, 0.473f }, 0, 1, "REJECT_CELL_CAP_ZERO_GEOMETRY"));
            l.Add(Planes("UZero_ExactZeroNode", 1, new[] { 0.5f }, 0, 1, "REJECT_ROOT_NODE_ZERO_GEOMETRY"));
            l.Add(Planes("UNearPos_NearZeroNode", 1, new[] { 0.5001f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("UNearNeg_NearZeroNode", 1, new[] { 0.4999f }, 0, 1, "ACCEPT_MIXED_LOD"));
            l.Add(Planes("U0_EmptyField", 0, new float[0], 0, 1, "REJECT_EMPTY_ZERO_GEOMETRY"));
            l.Add(Planes("UPoly_PolygonTests", 0, new float[0], 0, 0, "GPU_VS_CPU_POLY_TESTS"));
            return l;
        }

        public static List<CadcStage12UnifiedPolyDef> PolyDefs()
        {
            var l = new List<CadcStage12UnifiedPolyDef>();
            Func<string, bool, uint, CadcStage12UnifiedPolyDef> nc = delegate(string n, bool ok, uint flags)
            {
                return new CadcStage12UnifiedPolyDef { Name = n, ExpectedValid = ok, Flags = flags };
            };
            var c0 = nc("Triangle", true, 0); c0.X = new[] { 0f, 1f, 0.5f }; c0.Y = new[] { 0f, 0f, 0.8f }; l.Add(c0);
            var c1 = nc("ConvexQuad", true, 0); c1.X = new[] { 0f, 1f, 1f, 0f }; c1.Y = new[] { 0f, 0f, 1f, 1f }; l.Add(c1);
            var c2 = nc("ConvexPentagon", true, 0);
            for (int i = 0; i < 5; i++) { double a = 2 * Math.PI * i / 5; c2.X[i] = (float)(1.2 + Math.Cos(a)); c2.Y[i] = (float)(1.2 + Math.Sin(a)); }
            l.Add(c2);
            var c3 = nc("ConcavePentagon", true, 0); c3.X = new[] { 0f, 1f, 1f, 0.5f, 0f }; c3.Y = new[] { 0f, 0f, 1f, 0.5f, 1f }; l.Add(c3);
            var c4 = nc("ConcaveSevenGon", true, 0);
            double[] radii = { 1.0, 0.55, 1.0, 1.0, 0.45, 1.0, 1.0 };
            for (int i = 0; i < 7; i++) { double a = 2 * Math.PI * i / 7; c4.X[i] = (float)(1.6 + radii[i] * Math.Cos(a)); c4.Y[i] = (float)(1.6 + radii[i] * Math.Sin(a)); }
            l.Add(c4);
            var c5 = nc("ConcaveEightGon", true, 0);
            double[] r8 = { 1.0, 0.5, 1.0, 1.0, 0.5, 1.0, 1.0, 0.5 };
            for (int i = 0; i < 8; i++) { double a = 2 * Math.PI * i / 8; c5.X[i] = (float)(1.5 + r8[i] * Math.Cos(a)); c5.Y[i] = (float)(1.5 + r8[i] * Math.Sin(a)); }
            l.Add(c5);
            var c6 = nc("CollinearPointPentagon", true, 0); c6.X = new[] { 0f, 0.5f, 1f, 1f, 0f }; c6.Y = new[] { 0f, 0f, 0f, 1f, 1f }; l.Add(c6);
            var c7 = nc("ReversedQuad", false, 0); c7.X = new[] { 0f, 0f, 1f, 1f }; c7.Y = new[] { 0f, 1f, 1f, 0f }; l.Add(c7);
            var c8 = nc("BrokenCycle", false, 1); c8.X = new[] { 0f, 1f, 1f, 0f }; c8.Y = new[] { 0f, 0f, 1f, 0.2f }; l.Add(c8);
            var c9 = nc("MissingBoundaryEdge", false, 2); c9.X = new[] { 0f, 1f, 1f, 0f }; c9.Y = new[] { 0f, 0f, 1f, 1f }; l.Add(c9);
            var c10 = nc("NonSimpleBowtie", false, 0); c10.X = new[] { 0f, 1f, 1f, 0f }; c10.Y = new[] { 0f, 1f, 0f, 1f }; l.Add(c10);
            var c11 = nc("DuplicateAdjacentVertex", false, 0); c11.X = new[] { 0f, 1f, 1f, 0f }; c11.Y = new[] { 0f, 0f, 0f, 1f }; l.Add(c11);
            return l;
        }
    }

    public sealed class CadcStage12UnifiedPolyDef
    {
        public string Name;
        public bool ExpectedValid;
        public uint Flags;
        public float[] X = new float[16];
        public float[] Y = new float[16];
    }

    [Serializable]
    public sealed class CadcStage12UnifiedRoot
    {
        public uint EdgeKey, Ordinal, Sheet, Flags;
        public float T, Px, Py, Pz;
        public float Nx, Ny, Nz, GradLen;
    }

    [Serializable]
    public sealed class CadcStage12DensitySampleResult
    {
        public string Name;
        public int Family, Seed, SampleCount;
        public float[] P = new float[32];
        public float MaxFrequency, MinThickness;
        public List<float> Values = new List<float>();
        public List<float> Sheets = new List<float>();
        public List<float> GradX = new List<float>();
        public List<float> GradY = new List<float>();
        public List<float> GradZ = new List<float>();
        public List<float> GradLen = new List<float>();
        public List<CadcStage12UnifiedBinding> Bindings = new List<CadcStage12UnifiedBinding>();
        public int MaxUavBound, DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    [Serializable]
    public sealed class CadcStage12UnifiedContour
    {
        public uint FaceKey, Sheet, RootCount, Valid, KeyLo, KeyHi;
        public List<uint> RootKeys = new List<uint>();
    }

    [Serializable]
    public sealed class CadcStage12UnifiedSheetVert
    {
        public uint CellKey, Sheet, Component, Status;
        public float X, Y, Z, Residual, MinEig, MaxEig, GeomErr;
        public uint RootCount, ContourCount, Level;
    }

    [Serializable]
    public sealed class CadcStage12UnifiedPoly
    {
        public uint Key, Sheet, Component, Level, Count, SourceEdge, Oriented;
        public List<int> V = new List<int>();
        public List<float> P = new List<float>();
    }

    [Serializable]
    public sealed class CadcStage12UnifiedPolyTest
    {
        public uint CaseId;
        public string Name;
        public bool ExpectedValid;
        public uint Status;
        public uint TriCount;
        public List<int> Triangles = new List<int>();
    }

    [Serializable]
    public sealed class CadcStage12UnifiedBinding
    {
        public string Phase;
        public string Kernel;
        public int Groups;
        public uint UavCount;
        public string Uavs;
        public uint SrvCount;
        public string Srvs;
        public string Audit = "OK";
    }

    [Serializable]
    public sealed class CadcStage12UnifiedPhase
    {
        public string Phase;
        public double CpuWallMs;
        public string GpuTime = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    [Serializable]
    public sealed class CadcStage12UnifiedBufferInfo
    {
        public string Name;
        public int Count;
        public int Stride;
        public long Bytes;
    }

    [Serializable]
    public sealed class CadcStage12UnifiedResult
    {
        public string Name;
        public string Expected;
        public int ChannelCount;
        public float[] PlaneD = new float[8];
        public int ReverseTraversal;
        public int RequireMesh;
        public uint RegionFlags;
        public uint[] Counters = new uint[128];
        public uint[] AcceptedMeta = new uint[8];
        public uint[] DrawArgs = new uint[8];
        public uint AcceptedVertexCount;
        public uint AcceptedTriangleCount;
        public List<float> AcceptedPositions = new List<float>();
        public List<uint> AcceptedProvenance = new List<uint>();
        public List<int> AcceptedIndices = new List<int>();
        public List<uint> AcceptedRootKinds = new List<uint>();
        public int FieldKind, Family, Seed;
        public float[] P = new float[32];
        public float MaxFrequency, MinThickness;
        public List<CadcStage12UnifiedRoot> Roots = new List<CadcStage12UnifiedRoot>();
        public List<CadcStage12UnifiedContour> Contours = new List<CadcStage12UnifiedContour>();
        public List<CadcStage12UnifiedSheetVert> SheetVerts = new List<CadcStage12UnifiedSheetVert>();
        public List<CadcStage12UnifiedPoly> Polys = new List<CadcStage12UnifiedPoly>();
        public List<CadcStage12UnifiedPolyTest> PolyTests = new List<CadcStage12UnifiedPolyTest>();
        public List<CadcStage12UnifiedBinding> Bindings = new List<CadcStage12UnifiedBinding>();
        public List<CadcStage12UnifiedPhase> Phases = new List<CadcStage12UnifiedPhase>();
        public List<CadcStage12UnifiedBufferInfo> Buffers = new List<CadcStage12UnifiedBufferInfo>();
        public int MaxUavBound;
        public int DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
        public string GeometryHash;

        public void BufferInfosAddRange(List<CadcStage12UnifiedBufferInfo> l) { Buffers.AddRange(l); }
    }

    public sealed class CadcStage12UnifiedRunner : IDisposable
    {
        public const int NCELL = 16;
        public const int NNODE = 17;
        public const int LeafCoarse = 256;
        public const int LeafFine = 2048;
        public const int LeafCount = 2304;
        public const int SheetCap = 4;
        public const int EdgeCap = 8;
        public const int ContourCap = 4;
        public const int EdgeCount = 3 * NNODE * NNODE * NNODE;
        public const int FaceCount = 3 * NNODE * NCELL * NCELL;
        public const int CellCount = LeafCount;
        public const int VertSlots = CellCount * SheetCap;
        public const int PolyCap = 65536;
        public const int TriSlots = PolyCap * 2;
        public const int HashSize = 65536;
        public const int TestCap = 16;
        public const int TestMaxVerts = 16;
        public const int TestMaxTri = 14;

        private const int W_Root = 8;
        private const int W_Contour = 16;
        private const int W_SheetVert = 16;
        private const int W_Poly = 24;

        private readonly ComputeShader sh;
        private readonly int kClearCounters, kClearFlags, kClearRoots, kClearFaces, kClearCells, kClearPolys, kClearTri, kClearTest, kClearHash;
        private readonly int kRootDetect, kRootOrder, kFaceContours, kCellQef, kPolygons, kTriPolys;
        private readonly int kScanInitTris, kScanInitVerts, kScanStep, kScanStepV, kTriTests;
        private readonly int kBuildHash, kTallyHash, kCheckHash, kFinalize, kDensitySample;

        private readonly ComputeBuffer Counters = new ComputeBuffer(128, 4);
        private readonly ComputeBuffer RegionFlags = new ComputeBuffer(1, 4);
        private readonly ComputeBuffer EdgeRoots = new ComputeBuffer(EdgeCount * EdgeCap, 32);
        private readonly ComputeBuffer EdgeRootCount = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer EdgeStatus = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer FaceContours = new ComputeBuffer(FaceCount * ContourCap, W_Contour * 4);
        private readonly ComputeBuffer FaceContourCount = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer FaceStatus = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer SheetVerts = new ComputeBuffer(VertSlots, W_SheetVert * 4);
        private readonly ComputeBuffer CellSheetCount = new ComputeBuffer(CellCount, 4);
        private readonly ComputeBuffer Polys = new ComputeBuffer(PolyCap, W_Poly * 4);
        private readonly ComputeBuffer PolyValid = new ComputeBuffer(PolyCap, 4);
        private readonly ComputeBuffer TriOut = new ComputeBuffer(TriSlots, 32);
        private readonly ComputeBuffer TriValid = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer MeshHash = new ComputeBuffer(HashSize, 16);
        private readonly ComputeBuffer ScanA = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanB = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanC = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanD = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer PolyTests = new ComputeBuffer(TestCap, 52 * 4);
        private readonly ComputeBuffer TestTriangles = new ComputeBuffer(TestCap * TestMaxTri * 3, 4);
        private readonly ComputeBuffer TestTriCount = new ComputeBuffer(TestCap, 4);
        private readonly ComputeBuffer TestStatus = new ComputeBuffer(TestCap, 4);
        private readonly ComputeBuffer AcceptedPos = new ComputeBuffer(VertSlots * 3, 4);
        private readonly ComputeBuffer AcceptedProv = new ComputeBuffer(VertSlots, 4);
        private readonly ComputeBuffer AcceptedIdx = new ComputeBuffer(TriSlots * 3, 4);
        private readonly ComputeBuffer AcceptedRoot = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer TriMetaOut = new ComputeBuffer(TriSlots, 32);
        private readonly ComputeBuffer AcceptedMeta = new ComputeBuffer(8, 4);
        private readonly ComputeBuffer DrawArgs = new ComputeBuffer(8, 4);
        private readonly ComputeBuffer RootNormals = new ComputeBuffer(EdgeCount * EdgeCap, 16);
        private readonly ComputeBuffer DensityPoints = new ComputeBuffer(4096, 16);
        private readonly ComputeBuffer DensityValuesOut = new ComputeBuffer(4096, 16);
        private readonly ComputeBuffer DensityGradsOut = new ComputeBuffer(4096, 16);

        private readonly Dictionary<string, ComputeBuffer> buffers = new Dictionary<string, ComputeBuffer>();
        private readonly List<CadcStage12UnifiedBinding> bindings = new List<CadcStage12UnifiedBinding>();
        private readonly List<CadcStage12UnifiedPhase> phases = new List<CadcStage12UnifiedPhase>();
        private readonly List<CadcStage12UnifiedBufferInfo> bufferInfos = new List<CadcStage12UnifiedBufferInfo>();
        private readonly Dictionary<string, double> phaseMs = new Dictionary<string, double>();
        private readonly Dictionary<int, string> kernelNames = new Dictionary<int, string>();
        private int dispatchCount;
        private int maxUavBound;

        public CadcStage12UnifiedRunner()
        {
            sh = Resources.Load<ComputeShader>("CadcStage12UnifiedGpu");
            if (sh == null) throw new Exception("Missing Resources/CadcStage12UnifiedGpu.compute");
            kClearCounters = sh.FindKernel("S11_ClearCounters");
            kClearFlags = sh.FindKernel("S11_ClearFlags");
            kClearRoots = sh.FindKernel("S11_ClearRoots");
            kClearFaces = sh.FindKernel("S11_ClearFaces");
            kClearCells = sh.FindKernel("S11_ClearCells");
            kClearPolys = sh.FindKernel("S11_ClearPolys");
            kClearTri = sh.FindKernel("S11_ClearTri");
            kClearTest = sh.FindKernel("S11_ClearTest");
            kClearHash = sh.FindKernel("S11_ClearHash");
            kRootDetect = sh.FindKernel("S11_RootDetect");
            kRootOrder = sh.FindKernel("S11_RootOrder");
            kFaceContours = sh.FindKernel("S11_FaceContours");
            kCellQef = sh.FindKernel("S11_CellQEF");
            kPolygons = sh.FindKernel("S11_Polygons");
            kTriPolys = sh.FindKernel("S11_TriangulatePolys");
            kScanInitTris = sh.FindKernel("S11_ScanInitTris");
            kScanInitVerts = sh.FindKernel("S11_ScanInitVerts");
            kScanStep = sh.FindKernel("S11_ScanStep");
            kScanStepV = sh.FindKernel("S11_ScanStepV");
            kTriTests = sh.FindKernel("S11_TriangulateTests");
            kBuildHash = sh.FindKernel("S11_BuildMeshHash");
            kTallyHash = sh.FindKernel("S11_TallyMeshHash");
            kCheckHash = sh.FindKernel("S11_CheckMeshHash");
            kFinalize = sh.FindKernel("S11_Finalize");
            kDensitySample = sh.FindKernel("S12_DensitySample");
            Map(kClearCounters, "S11_ClearCounters"); Map(kClearFlags, "S11_ClearFlags"); Map(kClearRoots, "S11_ClearRoots");
            Map(kClearFaces, "S11_ClearFaces"); Map(kClearCells, "S11_ClearCells"); Map(kClearPolys, "S11_ClearPolys");
            Map(kClearTri, "S11_ClearTri"); Map(kClearTest, "S11_ClearTest"); Map(kClearHash, "S11_ClearHash");
            Map(kRootDetect, "S11_RootDetect"); Map(kRootOrder, "S11_RootOrder"); Map(kFaceContours, "S11_FaceContours");
            Map(kCellQef, "S11_CellQEF"); Map(kPolygons, "S11_Polygons"); Map(kTriPolys, "S11_TriangulatePolys");
            Map(kScanInitTris, "S11_ScanInitTris"); Map(kScanInitVerts, "S11_ScanInitVerts");
            Map(kScanStep, "S11_ScanStep"); Map(kScanStepV, "S11_ScanStepV"); Map(kTriTests, "S11_TriangulateTests");
            Map(kBuildHash, "S11_BuildMeshHash"); Map(kTallyHash, "S11_TallyMeshHash"); Map(kCheckHash, "S11_CheckMeshHash"); Map(kFinalize, "S11_Finalize");
            Register("Counters", Counters);
            Register("RegionFlags", RegionFlags);
            Register("EdgeRoots", EdgeRoots);
            Register("EdgeRootCount", EdgeRootCount);
            Register("EdgeStatus", EdgeStatus);
            Register("FaceContours", FaceContours);
            Register("FaceContourCount", FaceContourCount);
            Register("FaceStatus", FaceStatus);
            Register("SheetVerts", SheetVerts);
            Register("CellSheetCount", CellSheetCount);
            Register("Polys", Polys);
            Register("PolyValid", PolyValid);
            Register("TriOut", TriOut);
            Register("TriValid", TriValid);
            Register("MeshHash", MeshHash);
            Register("ScanA", ScanA);
            Register("ScanB", ScanB);
            Register("ScanC", ScanC);
            Register("ScanD", ScanD);
            Register("PolyTests", PolyTests);
            Register("TestTriangles", TestTriangles);
            Register("TestTriCount", TestTriCount);
            Register("TestStatus", TestStatus);
            Register("AcceptedPos", AcceptedPos);
            Register("AcceptedProv", AcceptedProv);
            Register("AcceptedIdx", AcceptedIdx);
            Register("AcceptedRoot", AcceptedRoot);
            Register("TriMetaOut", TriMetaOut);
            Register("AcceptedMeta", AcceptedMeta);
            Register("DrawArgs", DrawArgs);
            Register("RootNormals", RootNormals);
            Register("DensityPoints", DensityPoints);
            Register("DensityValuesOut", DensityValuesOut);
            Register("DensityGradsOut", DensityGradsOut);

            int totalBytes = 0;
            foreach (var kv in buffers)
            {
                var info = new CadcStage12UnifiedBufferInfo
                {
                    Name = kv.Key,
                    Count = kv.Value.count,
                    Stride = kv.Value.stride,
                    Bytes = (long)kv.Value.count * kv.Value.stride
                };
                bufferInfos.Add(info);
                totalBytes += (int)info.Bytes;
            }
            var total = new CadcStage12UnifiedBufferInfo { Name = "TOTAL_DECLARED", Count = buffers.Count, Stride = 0, Bytes = totalBytes };
            bufferInfos.Add(total);
        }

        private void Register(string n, ComputeBuffer b) { buffers[n] = b; }
        private void Map(int k, string n) { kernelNames[k] = n; }

        private ComputeBuffer B(string n) { return buffers[n]; }

        private static double CpuMs(Stopwatch sw) { return sw.Elapsed.TotalMilliseconds; }

        private void UploadDensity(CadcStage12UnifiedConfig c)
        {
            var pd = new float[32];
            for (int i = 0; i < 32; i++) pd[i] = (c.P != null && i < c.P.Length) ? c.P[i] : 0f;
            sh.SetInt("S12Family", c.Family);
            sh.SetInt("S12Seed", c.Seed);
            sh.SetFloats("S12Params", pd);
            sh.SetFloat("S12MaxFrequency", c.MaxFrequency);
            sh.SetFloat("S12MinThickness", c.MinThickness);
        }

        public CadcStage12DensitySampleResult SampleDensity(CadcStage12UnifiedConfig c, float[] xyz)
        {
            int n = xyz.Length / 3;
            if (n > 4096) n = 4096;
            var pts = new float[4096 * 4];
            for (int i = 0; i < n; i++)
            {
                pts[i * 4 + 0] = xyz[i * 3 + 0];
                pts[i * 4 + 1] = xyz[i * 3 + 1];
                pts[i * 4 + 2] = xyz[i * 3 + 2];
                pts[i * 4 + 3] = 1f;
            }
            DensityPoints.SetData(pts);
            sh.SetInt("S11FieldKind", 3);
            UploadDensity(c);
            sh.SetInt("S12SampleCount", n);
            sh.SetBuffer(kDensitySample, "R_DensityPoints", DensityPoints);
            sh.SetBuffer(kDensitySample, "DensityValuesOut", DensityValuesOut);
            sh.SetBuffer(kDensitySample, "DensityGradsOut", DensityGradsOut);
            sh.Dispatch(kDensitySample, (n + 63) / 64, 1, 1);
            var vals = new float[4096 * 4]; DensityValuesOut.GetData(vals);
            var grs = new float[4096 * 4]; DensityGradsOut.GetData(grs);
            var r = new CadcStage12DensitySampleResult
            {
                Name = c.Name, Family = c.Family, Seed = c.Seed, SampleCount = n,
                P = (float[])c.P.Clone(), MaxFrequency = c.MaxFrequency, MinThickness = c.MinThickness,
                MaxUavBound = 2, DispatchCount = 1
            };
            for (int i = 0; i < n; i++)
            {
                r.Values.Add(vals[i * 4 + 0]); r.Sheets.Add(vals[i * 4 + 1]);
                r.GradX.Add(grs[i * 4 + 0]); r.GradY.Add(grs[i * 4 + 1]); r.GradZ.Add(grs[i * 4 + 2]); r.GradLen.Add(grs[i * 4 + 3]);
            }
            r.Bindings.Add(new CadcStage12UnifiedBinding { Phase = "C1_DENSITY_ORACLE", Kernel = "S12_DensitySample", Groups = (n + 63) / 64, UavCount = 2, Uavs = "DensityValuesOut,DensityGradsOut", SrvCount = 1, Srvs = "R_DensityPoints", Audit = "OK" });
            return r;
        }

        private void Timed(string phase, int kernel, int groups, string[] uavs, string[] srvs, ComputeBuffer src = null, ComputeBuffer dst = null)
        {
            if (uavs.Length > 8) throw new Exception("UAV limit exceeded in " + phase + ": " + uavs.Length);
            for (int i = 0; i < uavs.Length; i++)
            {
                ComputeBuffer b = B(uavs[i]);
                if (dst != null && (uavs[i] == "ScanB" || uavs[i] == "ScanD")) b = dst;
                sh.SetBuffer(kernel, uavs[i], b);
            }
            for (int i = 0; i < srvs.Length; i++)
            {
                ComputeBuffer b = B(srvs[i]);
                if (src != null && srvs[i] == "ScanA") b = src;
                if (src != null && srvs[i] == "ScanC") b = src;
                if (dst != null && srvs[i] == "ScanD") b = dst;
                sh.SetBuffer(kernel, "R_" + srvs[i], b);
            }
            var sw = Stopwatch.StartNew();
            sh.Dispatch(kernel, groups, 1, 1);
            sw.Stop();
            if (!phaseMs.ContainsKey(phase)) phaseMs[phase] = 0.0;
            phaseMs[phase] += CpuMs(sw);
            dispatchCount++;
            if (uavs.Length > maxUavBound) maxUavBound = uavs.Length;
            bindings.Add(new CadcStage12UnifiedBinding
            {
                Phase = phase,
                Kernel = kernelNames.ContainsKey(kernel) ? kernelNames[kernel] : ("kernel_" + kernel),
                Groups = groups,
                UavCount = (uint)uavs.Length,
                Uavs = string.Join(",", uavs),
                SrvCount = (uint)srvs.Length,
                Srvs = string.Join(",", srvs),
                Audit = uavs.Length <= 8 ? "OK" : "FAIL"
            });
        }

        private static string[] U(params string[] a) { return a; }

        public CadcStage12UnifiedResult Build(CadcStage12UnifiedConfig c)
        {
            bindings.Clear(); phases.Clear(); phaseMs.Clear(); dispatchCount = 0; maxUavBound = 0;
            int uavLimitGroupsTr = (TriSlots + 63) / 64;
            int uavLimitGroupsVert = (VertSlots + 63) / 64;

            // Upload uniforms and test inputs.
            int fieldKind = c.FieldKind != 0 ? c.FieldKind : (c.ChannelCount > 0 ? 2 : 0);
            sh.SetInt("S11FieldKind", fieldKind);
            UploadDensity(c);
            sh.SetInt("S11ChannelCount", c.ChannelCount);
            sh.SetInt("S11ReverseTraversal", c.ReverseTraversal);
            sh.SetInt("S11RequireMesh", c.RequireMesh);
            var defs = CadcStage12UnifiedConfig.PolyDefs();
            sh.SetInt("S11PolyTestCount", defs.Count);
            var planeN = new float[32];
            var planeD = new float[32];
            for (int ch = 0; ch < 8; ch++)
            {
                planeN[ch * 4 + 0] = 0f; planeN[ch * 4 + 1] = 1f; planeN[ch * 4 + 2] = 0f; planeN[ch * 4 + 3] = 0f;
                planeD[ch * 4 + 0] = c.PlaneD[ch]; planeD[ch * 4 + 1] = 0f; planeD[ch * 4 + 2] = 0f; planeD[ch * 4 + 3] = 0f;
            }
            sh.SetFloat("S11Regularizer", 0.05f);
            sh.SetFloat("S11EMax", 0.005f);
            sh.SetFloats("PlaneN", planeN);
            sh.SetFloats("PlaneD", planeD);
            var testWords = new uint[TestCap * 52];
            for (int ci = 0; ci < TestCap; ci++)
            {
                int b = ci * 52;
                if (ci < defs.Count)
                {
                    var d = defs[ci];
                    testWords[b + 0] = (uint)ci; testWords[b + 1] = 4u; testWords[b + 2] = 0u; testWords[b + 3] = d.Flags;
                    int n = 0;
                    int len = Math.Max(d.X.Length, d.Y.Length);
                    for (int k = 0; k < len && k < 16; k++)
                    {
                        float xv = k < d.X.Length ? d.X[k] : 0f;
                        float yv = k < d.Y.Length ? d.Y[k] : 0f;
                        if (xv != 0f || yv != 0f) n = k + 1;
                    }
                    if (d.Name == "Triangle") n = 3; else if (d.Name == "ConcavePentagon" || d.Name == "CollinearPointPentagon") n = 5;
                    else if (d.Name == "ConcaveSevenGon") n = 7; else if (d.Name == "ConcaveEightGon") n = 8;
                    else if (d.Name == "ConvexPentagon") n = 5;
                    testWords[b + 1] = (uint)n;
                    for (int k = 0; k < 16; k++)
                    {
                        float xv = (k < n && k < d.X.Length) ? d.X[k] : 0f;
                        float yv = (k < n && k < d.Y.Length) ? d.Y[k] : 0f;
                        testWords[b + 4 + k] = BitConverter.ToUInt32(BitConverter.GetBytes(xv), 0);
                        testWords[b + 20 + k] = BitConverter.ToUInt32(BitConverter.GetBytes(yv), 0);
                        testWords[b + 36 + k] = 0u;
                    }
                }
            }
            PolyTests.SetData(testWords);

            Timed("CLEAR", kClearCounters, 1, U("Counters"), U());
            Timed("CLEAR", kClearFlags, 1, U("RegionFlags"), U());
            Timed("CLEAR", kClearRoots, (EdgeCount + 63) / 64, U("EdgeRoots", "EdgeRootCount", "EdgeStatus", "RootNormals"), U());
            Timed("CLEAR", kClearFaces, (FaceCount + 63) / 64, U("FaceContourCount", "FaceStatus"), U());
            Timed("CLEAR", kClearCells, (CellCount + 63) / 64, U("SheetVerts", "CellSheetCount"), U());
            Timed("CLEAR", kClearPolys, (PolyCap + 63) / 64, U("Polys", "PolyValid"), U());
            Timed("CLEAR", kClearTri, (TriSlots + 63) / 64, U("TriOut", "TriValid"), U());
            Timed("CLEAR", kClearTest, 1, U("TestTriangles", "TestTriCount", "TestStatus"), U());
            Timed("CLEAR", kClearHash, (HashSize + 63) / 64, U("MeshHash"), U());

            Timed("ROOT_EXTRACT", kRootDetect, (EdgeCount + 63) / 64,
                U("Counters", "RegionFlags", "EdgeRoots", "EdgeRootCount", "EdgeStatus", "RootNormals"), U());
            Timed("ROOT_SORT", kRootOrder, (EdgeCount + 63) / 64,
                U("EdgeRoots", "EdgeStatus", "RootNormals"), U("EdgeRootCount"));
            Timed("CONTOUR_EXTRACT", kFaceContours, (FaceCount + 63) / 64,
                U("Counters", "RegionFlags", "FaceContours", "FaceContourCount", "FaceStatus"), U("EdgeRoots", "EdgeRootCount"));
            Timed("SHEET_QEF", kCellQef, (CellCount + 63) / 64,
                U("Counters", "RegionFlags", "SheetVerts", "CellSheetCount"), U("EdgeRoots", "EdgeRootCount", "RootNormals"));
            Timed("POLYGONS", kPolygons, (EdgeCount + 63) / 64,
                U("Counters", "RegionFlags", "Polys", "PolyValid"), U("EdgeRoots", "EdgeRootCount", "SheetVerts", "RootNormals"));
            Timed("TRIANGULATE", kTriPolys, (PolyCap + 63) / 64,
                U("Counters", "RegionFlags", "TriOut", "TriValid"), U("Polys", "PolyValid"));

            // Triangle prefix scan: 17 steps (power of two) ends in ScanB.
            Timed("SCAN_TRI", kScanInitTris, uavLimitGroupsTr, U("ScanA"), U("TriValid"));
            ComputeBuffer srcT = ScanA, dstT = ScanB;
            for (int off = 1; off < TriSlots; off <<= 1)
            {
                sh.SetInt("S11ScanOffset", off); sh.SetInt("S11ScanCount", TriSlots);
                Timed("SCAN_TRI", kScanStep, uavLimitGroupsTr, U("ScanB"), U("ScanA"), srcT, dstT);
                var tmp = srcT; srcT = dstT; dstT = tmp;
            }

            Timed("MESH_VALIDATE", kBuildHash, uavLimitGroupsTr,
                U("Counters", "RegionFlags", "TriOut", "TriValid", "MeshHash"), U());
            Timed("MESH_VALIDATE", kTallyHash, uavLimitGroupsTr,
                U("Counters", "RegionFlags", "TriOut", "TriValid", "MeshHash"), U());
            Timed("MESH_VALIDATE", kCheckHash, (HashSize + 63) / 64,
                U("Counters", "RegionFlags"), U("MeshHash", "SheetVerts"));

            // Vertex prefix scan: 14 steps (VertSlots not power of two) ends in ScanC.
            Timed("SCAN_VERT", kScanInitVerts, uavLimitGroupsVert, U("ScanC"), U("SheetVerts"));
            ComputeBuffer srcV = ScanC, dstV = ScanD;
            for (int off = 1; off < VertSlots; off <<= 1)
            {
                sh.SetInt("S11ScanOffset", off); sh.SetInt("S11ScanCount", VertSlots);
                Timed("SCAN_VERT", kScanStepV, uavLimitGroupsVert, U("ScanD"), U("ScanC"), srcV, dstV);
                var tmp = srcV; srcV = dstV; dstV = tmp;
            }

            Timed("FINALIZE", kFinalize, 1,
                U("Counters", "RegionFlags", "AcceptedPos", "AcceptedProv", "AcceptedIdx", "AcceptedRoot", "AcceptedMeta", "DrawArgs"),
                U("RegionFlags", "ScanB", "ScanC", "SheetVerts", "TriOut", "TriValid"));
            Timed("POLY_TESTS", kTriTests, 1,
                U("Counters", "TestTriangles", "TestTriCount", "TestStatus"), U("PolyTests"));

            // Readback.
            var r = new CadcStage12UnifiedResult
            {
                Name = c.Name, Expected = c.Expected, ChannelCount = c.ChannelCount,
                PlaneD = (float[])c.PlaneD.Clone(),
                ReverseTraversal = c.ReverseTraversal, RequireMesh = c.RequireMesh,
                FieldKind = fieldKind, Family = c.Family, Seed = c.Seed,
                P = (float[])c.P.Clone(), MaxFrequency = c.MaxFrequency, MinThickness = c.MinThickness
            };
            Counters.GetData(r.Counters);
            var fl = new uint[1]; RegionFlags.GetData(fl); r.RegionFlags = fl[0];
            AcceptedMeta.GetData(r.AcceptedMeta);
            DrawArgs.GetData(r.DrawArgs);
            r.AcceptedVertexCount = r.Counters[60];
            r.AcceptedTriangleCount = r.Counters[61];

            var erc = new uint[EdgeCount]; EdgeRootCount.GetData(erc);
            var rootWords = new uint[EdgeCount * EdgeCap * W_Root]; EdgeRoots.GetData(rootWords);
            var normWords = new float[EdgeCount * EdgeCap * 4]; RootNormals.GetData(normWords);
            for (int e = 0; e < EdgeCount; e++)
            {
                int n = (int)erc[e];
                for (int k = 0; k < n && k < EdgeCap; k++)
                {
                    int b = (e * EdgeCap + k) * W_Root;
                    int nb = (e * EdgeCap + k) * 4;
                    r.Roots.Add(new CadcStage12UnifiedRoot
                    {
                        EdgeKey = rootWords[b], Ordinal = rootWords[b + 1], Sheet = rootWords[b + 2], Flags = rootWords[b + 3],
                        T = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 4]), 0),
                        Px = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 5]), 0),
                        Py = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 6]), 0),
                        Pz = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 7]), 0),
                        Nx = normWords[nb + 0], Ny = normWords[nb + 1], Nz = normWords[nb + 2], GradLen = normWords[nb + 3]
                    });
                }
            }
            var fcc = new uint[FaceCount]; FaceContourCount.GetData(fcc);
            var cWords = new uint[FaceCount * ContourCap * W_Contour]; FaceContours.GetData(cWords);
            for (int f = 0; f < FaceCount; f++)
            {
                int n = (int)fcc[f];
                for (int k = 0; k < n && k < ContourCap; k++)
                {
                    int b = (f * ContourCap + k) * W_Contour;
                    var co = new CadcStage12UnifiedContour
                    {
                        FaceKey = cWords[b], Sheet = cWords[b + 1], RootCount = cWords[b + 2], Valid = cWords[b + 3],
                        KeyLo = cWords[b + 4], KeyHi = cWords[b + 5]
                    };
                    for (int q = 0; q < 8; q++) co.RootKeys.Add(cWords[b + 8 + q]);
                    r.Contours.Add(co);
                }
            }
            var svWords = new uint[VertSlots * W_SheetVert]; SheetVerts.GetData(svWords);
            for (int v = 0; v < VertSlots; v++)
            {
                int b = v * W_SheetVert;
                uint st = svWords[b + 3];
                if (st == 0xFFFFFFFFu) continue;
                r.SheetVerts.Add(new CadcStage12UnifiedSheetVert
                {
                    CellKey = svWords[b], Sheet = svWords[b + 1], Component = svWords[b + 2], Status = st,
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
            var pWords = new uint[PolyCap * W_Poly]; Polys.GetData(pWords);
            for (int s = 0; s < PolyCap; s++)
            {
                if (pv[s] == 0u) continue;
                int b = s * W_Poly;
                var po = new CadcStage12UnifiedPoly
                {
                    Key = pWords[b], Sheet = pWords[b + 1], Component = pWords[b + 2], Level = pWords[b + 3],
                    Count = pWords[b + 4], SourceEdge = pWords[b + 5], Oriented = pWords[b + 6]
                };
                for (int k = 0; k < 4; k++) po.V.Add((int)pWords[b + 8 + k]);
                for (int k = 0; k < 12; k++) po.P.Add(BitConverter.ToSingle(BitConverter.GetBytes(pWords[b + 12 + k]), 0));
                r.Polys.Add(po);
            }
            var ts = new uint[TestCap]; TestStatus.GetData(ts);
            var tc = new uint[TestCap]; TestTriCount.GetData(tc);
            var tt = new uint[TestCap * TestMaxTri * 3]; TestTriangles.GetData(tt);
            for (int ci = 0; ci < defs.Count; ci++)
            {
                var pt = new CadcStage12UnifiedPolyTest
                {
                    CaseId = (uint)ci, Name = defs[ci].Name, ExpectedValid = defs[ci].ExpectedValid,
                    Status = ts[ci], TriCount = tc[ci]
                };
                for (int k = 0; k < (int)tc[ci] * 3; k++) pt.Triangles.Add((int)tt[ci * TestMaxTri * 3 + k]);
                r.PolyTests.Add(pt);
            }

            if (r.AcceptedVertexCount > 0)
            {
                var pos = new float[VertSlots * 3]; AcceptedPos.GetData(pos);
                for (int i = 0; i < r.AcceptedVertexCount * 3; i++) r.AcceptedPositions.Add(pos[i]);
                var prov = new uint[VertSlots]; AcceptedProv.GetData(prov);
                for (int i = 0; i < r.AcceptedVertexCount; i++) r.AcceptedProvenance.Add(prov[i]);
            }
            if (r.AcceptedTriangleCount > 0)
            {
                var idx = new int[TriSlots * 3]; AcceptedIdx.GetData(idx);
                for (int i = 0; i < r.AcceptedTriangleCount * 3; i++) r.AcceptedIndices.Add(idx[i]);
                var rk = new uint[TriSlots]; AcceptedRoot.GetData(rk);
                for (int i = 0; i < r.AcceptedTriangleCount; i++) r.AcceptedRootKinds.Add(rk[i]);
            }

            r.MaxUavBound = maxUavBound;
            r.DispatchCount = dispatchCount;
            r.Bindings.AddRange(bindings);
            r.BufferInfosAddRange(bufferInfos);
            foreach (var kv in phaseMs)
                r.Phases.Add(new CadcStage12UnifiedPhase { Phase = kv.Key, CpuWallMs = kv.Value });
            r.GeometryHash = ComputeGeometryHash(r);
            return r;
        }

        public static string ComputeGeometryHash(CadcStage12UnifiedResult r)
        {
            ulong h = 1469598103934665603UL;
            Action<ulong> mix = delegate(ulong x)
            {
                for (int i = 0; i < 8; i++)
                {
                    h ^= (byte)((x >> (i * 8)) & 0xFF);
                    h *= 1099511628211UL;
                }
            };
            mix(r.RegionFlags);
            mix(r.AcceptedVertexCount);
            mix(r.AcceptedTriangleCount);
            for (int i = 0; i < r.AcceptedPositions.Count; i++)
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(r.AcceptedPositions[i]), 0));
            for (int i = 0; i < r.AcceptedProvenance.Count; i++) mix(r.AcceptedProvenance[i]);
            for (int i = 0; i < r.AcceptedIndices.Count; i++) mix((uint)r.AcceptedIndices[i]);
            for (int i = 0; i < r.AcceptedRootKinds.Count; i++) mix(r.AcceptedRootKinds[i]);
            return h.ToString("x16");
        }

        public void Dispose()
        {
            foreach (var kv in buffers) kv.Value.Release();
        }
    }
}
