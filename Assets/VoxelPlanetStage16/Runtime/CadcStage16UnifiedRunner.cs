using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace VoxelPlanetStage16
{
    [Serializable]
    public sealed class CadcStage16UnifiedConfig
    {
        public string Name;
        public string Expected;
        public int ChannelCount;
        public float[] PlaneD = new float[8];
        public int ReverseTraversal;
        public int RequireMesh = 1;
        public bool RunPolyTests = false;
        public int FieldKind;
        public int Family;
        public int Seed;
        public float[] P = new float[32];
        public float MaxFrequency;
        public float MinThickness;
        public int PatchCap = 8;
        public int LeafMode = 0; // 0 mixed L5/L6, 1 uniform L5, 2 uniform L6

        public static CadcStage16UnifiedConfig Planes(string name, int count, float[] ys, int reverse, int requireMesh, string expected)
        {
            var c = new CadcStage16UnifiedConfig { Name = name, ChannelCount = count, ReverseTraversal = reverse, RequireMesh = requireMesh, Expected = expected, FieldKind = count > 0 ? 2 : 0 };
            for (int i = 0; i < 8; i++) c.PlaneD[i] = (i < ys.Length) ? ys[i] : 0f;
            return c;
        }

        public static CadcStage16UnifiedConfig Density(string name, int family, float[] p, int seed, float maxFreq, float minThick, int reverse, int requireMesh, string expected)
        {
            var c = new CadcStage16UnifiedConfig { Name = name, FieldKind = 3, Family = family, Seed = seed, MaxFrequency = maxFreq, MinThickness = minThick, ReverseTraversal = reverse, RequireMesh = requireMesh, Expected = expected };
            for (int i = 0; i < 32; i++) c.P[i] = (i < p.Length) ? p[i] : 0f;
            return c;
        }

        public static List<CadcStage16UnifiedConfig> All()
        {
            var l = new List<CadcStage16UnifiedConfig>();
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
            return l;
        }
    }

    [Serializable]
    public sealed class CadcStage16UnifiedRoot
    {
        public int Slot;
        public uint EdgeKey, Ordinal, Sheet, Flags;
        public float T, Px, Py, Pz;
        public float Nx, Ny, Nz, GradLen;
    }

    [Serializable]
    public sealed class CadcStage16FaceArc
    {
        public int FaceIndex, Slot;
        public uint FaceKey, Sheet, RootA, RootB, HashLo, HashHi, Flags, FaceStatus;
    }

    [Serializable]
    public sealed class CadcStage16RootPatchEntry
    {
        public int Slot;
        public uint RootKey;
        public uint[] Rings = new uint[4];
    }

    [Serializable]
    public sealed class CadcStage16PatchVert
    {
        public int Slot, PatchOrdinal;
        public uint CellKey, Sheet, Component, Status;
        public float X, Y, Z, Residual, MinEig, MaxEig, GeomErr, RMax;
        public uint RootCount, ContourCount, Level;
    }

    [Serializable]
    public sealed class CadcStage16UnifiedPoly
    {
        public uint Key, Sheet, Component, Level, Count, SourceEdge, Oriented, HashHi;
        public List<int> V = new List<int>();
        public List<float> P = new List<float>();
    }

    [Serializable]
    public sealed class CadcStage16UnifiedBinding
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
    public sealed class CadcStage16UnifiedPhase
    {
        public string Phase;
        public double CpuWallMs;
        public string GpuTime = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    [Serializable]
    public sealed class CadcStage16UnifiedBufferInfo
    {
        public string Name;
        public int Count;
        public int Stride;
        public long Bytes;
    }

    [Serializable]
    public sealed class CadcStage16DensitySampleResult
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
        public List<CadcStage16UnifiedBinding> Bindings = new List<CadcStage16UnifiedBinding>();
        public int MaxUavBound, DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
    }

    [Serializable]
    public sealed class CadcStage16UnifiedResult
    {
        public string Name;
        public string Expected;
        public int ChannelCount;
        public float[] PlaneD = new float[8];
        public int ReverseTraversal;
        public int RequireMesh;
        public int PatchCap;
        public int LeafMode;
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
        public List<CadcStage16UnifiedRoot> Roots = new List<CadcStage16UnifiedRoot>();
        public List<CadcStage16FaceArc> FaceArcs = new List<CadcStage16FaceArc>();
        public List<uint> FaceStatusAll = new List<uint>();
        public List<CadcStage16RootPatchEntry> RootPatchEntries = new List<CadcStage16RootPatchEntry>();
        public List<CadcStage16PatchVert> PatchVerts = new List<CadcStage16PatchVert>();
        public List<CadcStage16UnifiedPoly> Polys = new List<CadcStage16UnifiedPoly>();
        public List<CadcStage16UnifiedBinding> Bindings = new List<CadcStage16UnifiedBinding>();
        public List<CadcStage16UnifiedPhase> Phases = new List<CadcStage16UnifiedPhase>();
        public List<CadcStage16UnifiedBufferInfo> Buffers = new List<CadcStage16UnifiedBufferInfo>();
        public int MaxUavBound;
        public int DispatchCount;
        public string GpuTimestamps = "GPU_TIMESTAMPS_UNAVAILABLE";
        public string GeometryHash;
        public string RawTopologyHash;

        public void BufferInfosAddRange(List<CadcStage16UnifiedBufferInfo> l) { Buffers.AddRange(l); }
    }

    public sealed class CadcStage16UnifiedRunner : IDisposable
    {
        public const int NCELL = 16;
        public const int NNODE = 17;
        public const int LeafCoarse = 256;
        public const int LeafFine = 2048;
        public const int LeafCount = 4096; // max over leaf modes (mixed=2304, uniform L5=512, uniform L6=4096)
        public const int SheetCap = 4;
        public const int EdgeCap = 8;
        public const int EdgeCount = 3 * NNODE * NNODE * NNODE;
        public const int FaceCount = 3 * NNODE * NCELL * NCELL;
        public const int CellCount = LeafCount;
        public const int PatchCapMax = 8;
        public const int VertSlots = CellCount * PatchCapMax;
        public const int PolyCap = 131072;
        public const int TriSlots = PolyCap * 2;
        public const int HashSize = 65536;
        public const int RootLeafCap = EdgeCount * EdgeCap * 4;
        public const int ArcCap = 16;
        public const int FaceArcSlots = FaceCount * ArcCap;

        private const int W_Root = 8;
        private const int W_Arc = 8;
        private const int W_PatchVert = 16;
        private const int W_Poly = 24;

        private readonly ComputeShader sh;
        private readonly int kClearCounters, kClearFlags, kClearRoots, kClearHash, kClearPolys, kClearTri;
        private readonly int kRootDetect, kRootOrder;
        private readonly int kClearPatchData, kClearFaceArcs, kFaceArcs, kPatchBuild, kPatchQef;
        private readonly int kPolygons, kTriPolys, kValidateTri, kBuildHash, kTallyHash, kCheckHash, kCheckDup;
        private readonly int kScanInitTris, kScanInitVerts, kScanStep, kScanStepV, kFinalize, kDensitySample;

        private readonly ComputeBuffer Counters = new ComputeBuffer(128, 4);
        private readonly ComputeBuffer RegionFlags = new ComputeBuffer(1, 4);
        private readonly ComputeBuffer EdgeRoots = new ComputeBuffer(EdgeCount * EdgeCap, 32);
        private readonly ComputeBuffer EdgeRootCount = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer EdgeStatus = new ComputeBuffer(EdgeCount, 4);
        private readonly ComputeBuffer RootNormals = new ComputeBuffer(EdgeCount * EdgeCap, 16);
        private readonly ComputeBuffer FaceArcs = new ComputeBuffer(FaceArcSlots, W_Arc * 4);
        private readonly ComputeBuffer FaceArcCount = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer FaceArcStatus = new ComputeBuffer(FaceCount, 4);
        private readonly ComputeBuffer PatchVerts = new ComputeBuffer(VertSlots, W_PatchVert * 4);
        private readonly ComputeBuffer LeafPatchCount = new ComputeBuffer(LeafCount, 4);
        private readonly ComputeBuffer RootLeafPatch = new ComputeBuffer(RootLeafCap, 4);
        private readonly ComputeBuffer Polys = new ComputeBuffer(PolyCap, W_Poly * 4);
        private readonly ComputeBuffer PolyValid = new ComputeBuffer(PolyCap, 4);
        private readonly ComputeBuffer TriOut = new ComputeBuffer(TriSlots, 32);
        private readonly ComputeBuffer TriValid = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer MeshHash = new ComputeBuffer(HashSize, 16);
        private readonly ComputeBuffer ScanA = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanB = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanC = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer ScanD = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer AcceptedPos = new ComputeBuffer(VertSlots * 3, 4);
        private readonly ComputeBuffer AcceptedProv = new ComputeBuffer(VertSlots, 4);
        private readonly ComputeBuffer AcceptedIdx = new ComputeBuffer(TriSlots * 3, 4);
        private readonly ComputeBuffer AcceptedRoot = new ComputeBuffer(TriSlots, 4);
        private readonly ComputeBuffer AcceptedMeta = new ComputeBuffer(8, 4);
        private readonly ComputeBuffer DrawArgs = new ComputeBuffer(8, 4);
        private readonly ComputeBuffer DensityPoints = new ComputeBuffer(4096, 16);
        private readonly ComputeBuffer DensityValuesOut = new ComputeBuffer(4096, 16);
        private readonly ComputeBuffer DensityGradsOut = new ComputeBuffer(4096, 16);

        private readonly Dictionary<string, ComputeBuffer> buffers = new Dictionary<string, ComputeBuffer>();
        private readonly List<CadcStage16UnifiedBinding> bindings = new List<CadcStage16UnifiedBinding>();
        private readonly List<CadcStage16UnifiedPhase> phases = new List<CadcStage16UnifiedPhase>();
        private readonly List<CadcStage16UnifiedBufferInfo> bufferInfos = new List<CadcStage16UnifiedBufferInfo>();
        private readonly Dictionary<string, double> phaseMs = new Dictionary<string, double>();
        private readonly Dictionary<int, string> kernelNames = new Dictionary<int, string>();
        private int dispatchCount;
        private int maxUavBound;

        public CadcStage16UnifiedRunner()
        {
            sh = Resources.Load<ComputeShader>("CadcStage16UnifiedGpu");
            if (sh == null) throw new Exception("Missing Resources/CadcStage16UnifiedGpu.compute");
            kClearCounters = sh.FindKernel("S11_ClearCounters");
            kClearFlags = sh.FindKernel("S11_ClearFlags");
            kClearRoots = sh.FindKernel("S11_ClearRoots");
            kClearHash = sh.FindKernel("S11_ClearHash");
            kClearPolys = sh.FindKernel("S11_ClearPolys");
            kClearTri = sh.FindKernel("S11_ClearTri");
            kRootDetect = sh.FindKernel("S11_RootDetect");
            kRootOrder = sh.FindKernel("S11_RootOrder");
            kClearPatchData = sh.FindKernel("S15_ClearPatchData");
            kClearFaceArcs = sh.FindKernel("S15_ClearFaceArcs");
            kFaceArcs = sh.FindKernel("S15_FaceArcs");
            kPatchBuild = sh.FindKernel("S15_PatchBuild");
            kPatchQef = sh.FindKernel("S15_PatchQEF");
            kPolygons = sh.FindKernel("S15_Polygons");
            kTriPolys = sh.FindKernel("S15_TriangulatePolys");
            kValidateTri = sh.FindKernel("S15_ValidateTriangles");
            kBuildHash = sh.FindKernel("S15_BuildMeshHash");
            kTallyHash = sh.FindKernel("S15_TallyMeshHash");
            kCheckHash = sh.FindKernel("S15_CheckMeshHash");
            kCheckDup = sh.FindKernel("S15_CheckTriDuplicates");
            kScanInitTris = sh.FindKernel("S11_ScanInitTris");
            kScanInitVerts = sh.FindKernel("S15_ScanInitVerts");
            kScanStep = sh.FindKernel("S11_ScanStep");
            kScanStepV = sh.FindKernel("S11_ScanStepV");
            kFinalize = sh.FindKernel("S15_Finalize");
            kDensitySample = sh.FindKernel("S12_DensitySample");
            Map(kClearCounters, "S11_ClearCounters"); Map(kClearFlags, "S11_ClearFlags"); Map(kClearRoots, "S11_ClearRoots"); Map(kClearHash, "S11_ClearHash"); Map(kClearPolys, "S11_ClearPolys"); Map(kClearTri, "S11_ClearTri");
            Map(kRootDetect, "S11_RootDetect"); Map(kRootOrder, "S11_RootOrder");
            Map(kClearPatchData, "S15_ClearPatchData"); Map(kClearFaceArcs, "S15_ClearFaceArcs"); Map(kFaceArcs, "S15_FaceArcs");
            Map(kPatchBuild, "S15_PatchBuild"); Map(kPatchQef, "S15_PatchQEF"); Map(kPolygons, "S15_Polygons"); Map(kTriPolys, "S15_TriangulatePolys");
            Map(kValidateTri, "S15_ValidateTriangles"); Map(kBuildHash, "S15_BuildMeshHash"); Map(kTallyHash, "S15_TallyMeshHash");
            Map(kCheckHash, "S15_CheckMeshHash"); Map(kCheckDup, "S15_CheckTriDuplicates");
            Map(kScanInitTris, "S11_ScanInitTris"); Map(kScanInitVerts, "S15_ScanInitVerts");
            Map(kScanStep, "S11_ScanStep"); Map(kScanStepV, "S11_ScanStepV"); Map(kFinalize, "S15_Finalize");

            Register("Counters", Counters); Register("RegionFlags", RegionFlags);
            Register("EdgeRoots", EdgeRoots); Register("EdgeRootCount", EdgeRootCount); Register("EdgeStatus", EdgeStatus); Register("RootNormals", RootNormals);
            Register("FaceArcs", FaceArcs); Register("FaceArcCount", FaceArcCount); Register("FaceArcStatus", FaceArcStatus);
            Register("PatchVerts", PatchVerts); Register("LeafPatchCount", LeafPatchCount); Register("RootLeafPatch", RootLeafPatch);
            Register("Polys", Polys); Register("PolyValid", PolyValid);
            Register("TriOut", TriOut); Register("TriValid", TriValid); Register("MeshHash", MeshHash);
            Register("ScanA", ScanA); Register("ScanB", ScanB); Register("ScanC", ScanC); Register("ScanD", ScanD);
            Register("AcceptedPos", AcceptedPos); Register("AcceptedProv", AcceptedProv); Register("AcceptedIdx", AcceptedIdx);
            Register("AcceptedRoot", AcceptedRoot); Register("AcceptedMeta", AcceptedMeta); Register("DrawArgs", DrawArgs);
            Register("DensityPoints", DensityPoints); Register("DensityValuesOut", DensityValuesOut); Register("DensityGradsOut", DensityGradsOut);

            long totalBytes = 0;
            foreach (var kv in buffers)
            {
                var info = new CadcStage16UnifiedBufferInfo
                {
                    Name = kv.Key,
                    Count = kv.Value.count,
                    Stride = kv.Value.stride,
                    Bytes = (long)kv.Value.count * kv.Value.stride
                };
                bufferInfos.Add(info);
                totalBytes += info.Bytes;
            }
            bufferInfos.Add(new CadcStage16UnifiedBufferInfo { Name = "TOTAL_DECLARED", Count = buffers.Count, Stride = 0, Bytes = totalBytes });
        }

        private void Register(string n, ComputeBuffer b) { buffers[n] = b; }
        private void Map(int k, string n) { kernelNames[k] = n; }
        private ComputeBuffer B(string n) { return buffers[n]; }
        private static double CpuMs(Stopwatch sw) { return sw.Elapsed.TotalMilliseconds; }

        private void UploadDensity(CadcStage16UnifiedConfig c)
        {
            var pd = new float[32];
            for (int i = 0; i < 32; i++) pd[i] = (c.P != null && i < c.P.Length) ? c.P[i] : 0f;
            sh.SetInt("S12Family", c.Family);
            sh.SetInt("S12Seed", c.Seed);
            sh.SetFloats("S12Params", pd);
            sh.SetFloat("S12MaxFrequency", c.MaxFrequency);
            sh.SetFloat("S12MinThickness", c.MinThickness);
        }

        public CadcStage16DensitySampleResult SampleDensity(CadcStage16UnifiedConfig c, float[] xyz)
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
            var r = new CadcStage16DensitySampleResult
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
            r.Bindings.Add(new CadcStage16UnifiedBinding { Phase = "C1_DENSITY_ORACLE", Kernel = "S12_DensitySample", Groups = (n + 63) / 64, UavCount = 2, Uavs = "DensityValuesOut,DensityGradsOut", SrvCount = 1, Srvs = "R_DensityPoints", Audit = "OK" });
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
            bindings.Add(new CadcStage16UnifiedBinding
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

        public CadcStage16UnifiedResult Build(CadcStage16UnifiedConfig c)
        {
            bindings.Clear(); phases.Clear(); phaseMs.Clear(); dispatchCount = 0; maxUavBound = 0;
            int uavLimitGroupsTr = (TriSlots + 63) / 64;
            int uavLimitGroupsVert = (VertSlots + 63) / 64;
            int patchCap = (c.PatchCap > 0 && c.PatchCap <= PatchCapMax) ? c.PatchCap : PatchCapMax;

            int fieldKind = c.FieldKind != 0 ? c.FieldKind : (c.ChannelCount > 0 ? 2 : 0);
            sh.SetInt("S11FieldKind", fieldKind);
            UploadDensity(c);
            sh.SetInt("S11ChannelCount", c.ChannelCount);
            sh.SetInt("S11ReverseTraversal", c.ReverseTraversal);
            sh.SetInt("S11RequireMesh", c.RequireMesh);
            if (c.Family >= 100)
            {
                float pr = (c.P != null && c.P.Length > 3) ? c.P[3] : 0f;
                if (!(pr > 0f) || pr > 500.0f + 1e-3f) throw new ArgumentException("Stage16 planet radius must be > 0 and <= 500 metres (max diameter 1000 m)");
            }
            int leafMode = (c.LeafMode >= 0 && c.LeafMode <= 2) ? c.LeafMode : 0;
            sh.SetInt("S15LeafMode", leafMode);
            sh.SetInt("S15PatchCap", patchCap);
            sh.SetInt("S15VertScanFinalD", 1);
            int triScanIters = 0; for (int off = 1; off < TriSlots; off <<= 1) triScanIters++;
            sh.SetInt("S15TriScanFinalA", ((triScanIters & 1) == 0) ? 1 : 0);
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

            Timed("CLEAR", kClearCounters, 1, U("Counters"), U());
            Timed("CLEAR", kClearFlags, 1, U("RegionFlags"), U());
            Timed("CLEAR", kClearRoots, (EdgeCount + 63) / 64, U("EdgeRoots", "EdgeRootCount", "EdgeStatus", "RootNormals"), U());
            Timed("CLEAR", kClearHash, (HashSize + 63) / 64, U("MeshHash"), U());
            Timed("CLEAR", kClearPolys, (PolyCap + 63) / 64, U("Polys", "PolyValid"), U());
            Timed("CLEAR", kClearTri, (TriSlots + 63) / 64, U("TriOut", "TriValid"), U());
            Timed("CLEAR", kClearPatchData, (RootLeafCap + 63) / 64, U("PatchVerts", "LeafPatchCount", "RootLeafPatch"), U());
            Timed("CLEAR", kClearFaceArcs, (FaceArcSlots + 63) / 64, U("FaceArcs", "FaceArcCount", "FaceArcStatus"), U());

            Timed("ROOT_EXTRACT", kRootDetect, (EdgeCount + 63) / 64,
                U("Counters", "RegionFlags", "EdgeRoots", "EdgeRootCount", "EdgeStatus", "RootNormals"), U());
            Timed("ROOT_SORT", kRootOrder, (EdgeCount + 63) / 64,
                U("EdgeRoots", "EdgeStatus", "RootNormals"), U("EdgeRootCount"));

            Timed("PHASE_C_FACE_ARCS", kFaceArcs, FaceCount,
                U("Counters", "RegionFlags", "FaceArcs", "FaceArcCount", "FaceArcStatus"),
                U("EdgeRoots", "EdgeRootCount", "RootNormals"));

            Timed("PHASE_A_PATCH_BUILD", kPatchBuild, CellCount,
                U("Counters", "RegionFlags", "PatchVerts", "LeafPatchCount", "RootLeafPatch"),
                U("EdgeRoots", "EdgeRootCount", "FaceArcs", "FaceArcCount"));
            Timed("PHASE_B_PATCH_QEF", kPatchQef, VertSlots,
                U("Counters", "RegionFlags", "PatchVerts"),
                U("LeafPatchCount", "RootLeafPatch", "EdgeRoots", "EdgeRootCount", "RootNormals"));

            Timed("PHASE_D_POLYGONS", kPolygons, (EdgeCount + 63) / 64,
                U("Counters", "RegionFlags", "Polys", "PolyValid"),
                U("EdgeRoots", "EdgeRootCount", "RootNormals", "RootLeafPatch", "LeafPatchCount", "PatchVerts"));
            Timed("PHASE_D_TRIANGULATE", kTriPolys, (PolyCap + 63) / 64,
                U("Counters", "RegionFlags", "TriOut", "TriValid"),
                U("Polys", "PolyValid"));

            Timed("MESH_VALIDATE", kValidateTri, uavLimitGroupsTr,
                U("Counters", "RegionFlags"),
                U("TriOut", "TriValid", "PatchVerts"));

            Timed("SCAN_TRI", kScanInitTris, uavLimitGroupsTr, U("ScanA"), U("TriValid"));
            ComputeBuffer srcT = ScanA, dstT = ScanB;
            for (int off = 1; off < TriSlots; off <<= 1)
            {
                sh.SetInt("S11ScanOffset", off); sh.SetInt("S11ScanCount", TriSlots);
                Timed("SCAN_TRI", kScanStep, uavLimitGroupsTr, U("ScanB"), U("ScanA"), srcT, dstT);
                var tmp = srcT; srcT = dstT; dstT = tmp;
            }

            Timed("MESH_VALIDATE", kBuildHash, uavLimitGroupsTr,
                U("Counters", "RegionFlags", "MeshHash"),
                U("TriOut", "TriValid"));
            Timed("MESH_VALIDATE", kTallyHash, uavLimitGroupsTr,
                U("Counters", "RegionFlags", "MeshHash"),
                U("TriOut", "TriValid"));
            Timed("MESH_VALIDATE", kCheckHash, (HashSize + 63) / 64,
                U("Counters", "RegionFlags", "MeshHash"),
                U("PatchVerts"));
            Timed("MESH_VALIDATE", kCheckDup, 1,
                U("Counters", "RegionFlags"),
                U("TriOut", "TriValid"));

            Timed("SCAN_VERT", kScanInitVerts, uavLimitGroupsVert, U("ScanC"), U("PatchVerts"));
            ComputeBuffer srcV = ScanC, dstV = ScanD;
            for (int off = 1; off < VertSlots; off <<= 1)
            {
                sh.SetInt("S11ScanOffset", off); sh.SetInt("S11ScanCount", VertSlots);
                Timed("SCAN_VERT", kScanStepV, uavLimitGroupsVert, U("ScanD"), U("ScanC"), srcV, dstV);
                var tmp = srcV; srcV = dstV; dstV = tmp;
            }

            Timed("FINALIZE", kFinalize, 1,
                U("Counters", "RegionFlags", "AcceptedPos", "AcceptedProv", "AcceptedIdx", "AcceptedRoot", "AcceptedMeta", "DrawArgs"),
                U("RegionFlags", "ScanA", "ScanB", "ScanC", "ScanD", "TriOut", "TriValid", "PatchVerts"));

            // Readback.
            var r = new CadcStage16UnifiedResult
            {
                Name = c.Name, Expected = c.Expected, ChannelCount = c.ChannelCount,
                PlaneD = (float[])c.PlaneD.Clone(),
                ReverseTraversal = c.ReverseTraversal, RequireMesh = c.RequireMesh, PatchCap = patchCap, LeafMode = leafMode,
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
            var usedRootSlots = new List<int>();
            for (int e = 0; e < EdgeCount; e++)
            {
                int n = (int)erc[e];
                for (int k = 0; k < n && k < EdgeCap; k++)
                {
                    int b = (e * EdgeCap + k) * W_Root;
                    int nb = (e * EdgeCap + k) * 4;
                    int slot = e * EdgeCap + k;
                    usedRootSlots.Add(slot);
                    r.Roots.Add(new CadcStage16UnifiedRoot
                    {
                        Slot = slot,
                        EdgeKey = rootWords[b], Ordinal = rootWords[b + 1], Sheet = rootWords[b + 2], Flags = rootWords[b + 3],
                        T = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 4]), 0),
                        Px = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 5]), 0),
                        Py = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 6]), 0),
                        Pz = BitConverter.ToSingle(BitConverter.GetBytes(rootWords[b + 7]), 0),
                        Nx = normWords[nb + 0], Ny = normWords[nb + 1], Nz = normWords[nb + 2], GradLen = normWords[nb + 3]
                    });
                }
            }

            var rlp = new uint[RootLeafCap]; RootLeafPatch.GetData(rlp);
            for (int i = 0; i < usedRootSlots.Count; i++)
            {
                int slot = usedRootSlots[i];
                var e = new CadcStage16RootPatchEntry { Slot = slot };
                uint rk = 0;
                for (int ri = 0; ri < r.Roots.Count; ri++) if (r.Roots[ri].Slot == slot) { rk = (r.Roots[ri].EdgeKey << 3) | (r.Roots[ri].Ordinal & 7u); break; }
                e.RootKey = rk;
                for (int q = 0; q < 4; q++) e.Rings[q] = rlp[slot * 4 + q];
                r.RootPatchEntries.Add(e);
            }

            var fcc = new uint[FaceCount]; FaceArcCount.GetData(fcc);
            var fas = new uint[FaceCount]; FaceArcStatus.GetData(fas);
            r.FaceStatusAll.AddRange(fas);
            var aWords = new uint[FaceArcSlots * W_Arc]; FaceArcs.GetData(aWords);
            for (int f = 0; f < FaceCount; f++)
            {
                int n = (int)fcc[f];
                for (int k = 0; k < n && k < ArcCap; k++)
                {
                    int b = (f * ArcCap + k) * W_Arc;
                    r.FaceArcs.Add(new CadcStage16FaceArc
                    {
                        FaceIndex = f, Slot = f * ArcCap + k, FaceStatus = fas[f],
                        FaceKey = aWords[b], Sheet = aWords[b + 1], RootA = aWords[b + 2], RootB = aWords[b + 3],
                        HashLo = aWords[b + 4], HashHi = aWords[b + 5], Flags = aWords[b + 6]
                    });
                }
            }

            var pvWords = new uint[VertSlots * W_PatchVert]; PatchVerts.GetData(pvWords);
            for (int v = 0; v < VertSlots; v++)
            {
                int b = v * W_PatchVert;
                uint st = pvWords[b + 3];
                if (st == 0xFFFFFFFFu) continue;
                r.PatchVerts.Add(new CadcStage16PatchVert
                {
                    Slot = v, PatchOrdinal = (int)(v % PatchCapMax),
                    CellKey = pvWords[b], Sheet = pvWords[b + 1], Component = pvWords[b + 2], Status = st,
                    X = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 4]), 0),
                    Y = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 5]), 0),
                    Z = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 6]), 0),
                    Residual = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 7]), 0),
                    MinEig = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 8]), 0),
                    MaxEig = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 9]), 0),
                    GeomErr = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 10]), 0),
                    RMax = BitConverter.ToSingle(BitConverter.GetBytes(pvWords[b + 11]), 0),
                    RootCount = pvWords[b + 12], ContourCount = pvWords[b + 13], Level = pvWords[b + 14]
                });
            }

            var pv = new uint[PolyCap]; PolyValid.GetData(pv);
            var pWords = new uint[PolyCap * W_Poly]; Polys.GetData(pWords);
            for (int s = 0; s < PolyCap; s++)
            {
                if (pv[s] == 0u) continue;
                int b = s * W_Poly;
                var po = new CadcStage16UnifiedPoly
                {
                    Key = pWords[b], Sheet = pWords[b + 1], Component = pWords[b + 2], Level = pWords[b + 3],
                    Count = pWords[b + 4], SourceEdge = pWords[b + 5], Oriented = pWords[b + 6], HashHi = pWords[b + 7]
                };
                for (int k = 0; k < 4; k++) po.V.Add((int)pWords[b + 8 + k]);
                for (int k = 0; k < 12; k++) po.P.Add(BitConverter.ToSingle(BitConverter.GetBytes(pWords[b + 12 + k]), 0));
                r.Polys.Add(po);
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
                r.Phases.Add(new CadcStage16UnifiedPhase { Phase = kv.Key, CpuWallMs = kv.Value });
            r.GeometryHash = ComputeGeometryHash(r);
            r.RawTopologyHash = ComputeRawTopologyHash(r);
            return r;
        }

        public static string ComputeGeometryHash(CadcStage16UnifiedResult r)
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

        public static string ComputeRawTopologyHash(CadcStage16UnifiedResult r)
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
            foreach (var rr in r.Roots)
            {
                mix((ulong)rr.EdgeKey); mix(rr.Ordinal); mix(rr.Sheet);
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(rr.Px), 0));
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(rr.Py), 0));
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(rr.Pz), 0));
            }
            foreach (var a in r.FaceArcs) { mix(a.FaceKey); mix(a.Sheet); mix(a.RootA); mix(a.RootB); }
            foreach (var e in r.RootPatchEntries) { mix(e.RootKey); for (int q = 0; q < 4; q++) mix(e.Rings[q]); }
            foreach (var p in r.PatchVerts)
            {
                mix(p.Component); mix(p.Status); mix(p.Sheet); mix(p.RootCount);
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(p.X), 0));
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(p.Y), 0));
                mix(BitConverter.ToUInt32(BitConverter.GetBytes(p.Z), 0));
            }
            foreach (var po in r.Polys) { mix(po.Key); mix(po.Sheet); mix(po.Component); mix(po.Count); foreach (int v in po.V) mix((ulong)(uint)v); }
            return h.ToString("x16");
        }

        public void Dispose()
        {
            foreach (var kv in buffers) kv.Value.Release();
        }
    }
}
