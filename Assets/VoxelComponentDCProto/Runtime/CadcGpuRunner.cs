using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace VoxelComponentDCProto
{
    public sealed class CadcWaveSummary
    {
        public int Wave;
        public int CellCount;
        public uint EdgeTotal, EdgeTwo, EdgeAnyRoot, EdgeSimple, EdgeCap, EdgeTangent, EdgeNode, EdgeUndet;
        public uint FaceSaddle, FacePattern, SheetGradient, SheetCap, SheetSplit, Interior;
        public uint QefRes, QefIll, QefEnv, CrossLod, TriTotal, CellsRoot, BoundarySkip, PolyFail, P8Fail, OrientFail, Degen, NonFinite;
    }

    public sealed class CadcRunResult
    {
        public string Name;
        public int CellCountFinal;
        public int WaveCount;
        public bool RegionValid;
        public bool BudgetRejected;
        public uint RejectCode;
        public int AcceptedVertexCount;
        public int AcceptedTriangleCount;
        public float[] AcceptedPositions; // xyz
        public int[] AcceptedIndices;     // triples
        public uint[] AcceptedProv;       // per vertex packed cell key + sheet ordinal<<24
        public Dictionary<uint, int> CellStatusHistogram = new Dictionary<uint, int>();
        public Dictionary<int, int> SheetCountHistogram = new Dictionary<int, int>();
        public Dictionary<uint, int> EdgeStatusHistogram = new Dictionary<uint, int>();
        public Dictionary<uint, int> FaceStatusHistogram = new Dictionary<uint, int>();
        public int MaxSheetsPerCell;
        public int EdgesWithTwoRoots;
        public int EdgesWithAnyRoot;
        public int CellsWithRoots;
        public int CellsBlocked;
        public long TotalTicksMs;
        public Dictionary<string, double> PassMs = new Dictionary<string, double>();
        public List<CadcWaveSummary> WaveTrace = new List<CadcWaveSummary>();
        public uint[] FinalCounters = new uint[64];
    }

    public sealed class CadcGpuRunner : IDisposable
    {
        private const int MAXC = CadcTestConfigs.MaxCells;
        private const int K = CadcTestConfigs.KSheetCap;
        private const int MAX_FINE = CadcTestConfigs.MaxFine;
        private const int ACCEPT_MAXV = CadcTestConfigs.AcceptMaxV;
        private const int ACCEPT_MAXT = CadcTestConfigs.AcceptMaxT;
        private const int MAX_WAVES = 12;

        private readonly ComputeShader shader;
        private readonly int kClearScalar, kDebugUniforms, kClearCounters, kP0InitA, kP0InitB, kP0Sample, kP0Bounds, kP1Edges, kP2Faces, kP3Sheets, kP4Qef, kP5Match, kP6Poly, kP7Split, kP7Copy, kP8Val, kP9Compact;

        private readonly ComputeBuffer Scalar = new ComputeBuffer(32, 4);
        private readonly ComputeBuffer Counters = new ComputeBuffer(64, 4);
        private readonly ComputeBuffer Keys = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer KeysB = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer CellStatus = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer RefineReq = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer CellBlocked = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer CornerF = new ComputeBuffer(MAXC * 8, 4);
        private readonly ComputeBuffer RootT = new ComputeBuffer(MAXC * 24, 4);
        private readonly ComputeBuffer RootCount = new ComputeBuffer(MAXC * 12, 4);
        private readonly ComputeBuffer EdgeStatus = new ComputeBuffer(MAXC * 12, 4);
        private readonly ComputeBuffer FaceStatus = new ComputeBuffer(MAXC * 6, 4);
        private readonly ComputeBuffer FaceArcA = new ComputeBuffer(MAXC * 12, 4);
        private readonly ComputeBuffer FaceArcB = new ComputeBuffer(MAXC * 12, 4);
        private readonly ComputeBuffer CellSheets = new ComputeBuffer(MAXC, 4);
        private readonly ComputeBuffer RootSheet = new ComputeBuffer(MAXC * 24, 4);
        private readonly ComputeBuffer SheetStatus = new ComputeBuffer(MAXC * K, 4);
        private readonly ComputeBuffer VertexPos = new ComputeBuffer(MAXC * K * 3, 4);
        private readonly ComputeBuffer VertexNormal = new ComputeBuffer(MAXC * K * 3, 4);
        private readonly ComputeBuffer VertexRes = new ComputeBuffer(MAXC * K, 4);
        private readonly ComputeBuffer FineOwner = new ComputeBuffer(MAX_FINE, 4);
        private readonly ComputeBuffer TriCount = new ComputeBuffer(MAXC * 24, 4);
        private readonly ComputeBuffer TriVerts = new ComputeBuffer(MAXC * 48 * 3, 4);
        private readonly ComputeBuffer TriRootKey = new ComputeBuffer(MAXC * 48, 4);
        private readonly ComputeBuffer SlotMap = new ComputeBuffer(MAXC * K, 4);
        private readonly ComputeBuffer AcceptedPos = new ComputeBuffer(ACCEPT_MAXV * 3, 4);
        private readonly ComputeBuffer AcceptedIdx = new ComputeBuffer(ACCEPT_MAXT * 3, 4);
        private readonly ComputeBuffer AcceptedProv = new ComputeBuffer(ACCEPT_MAXV, 4);

        private readonly Dictionary<string, double> passMs = new Dictionary<string, double>();
        private bool disposed;

        public CadcGpuRunner()
        {
            shader = CadcProtoRuntime.LoadShader();
            if (shader == null) throw new InvalidOperationException("CadcProto.compute not loaded");
            kClearScalar = shader.FindKernel("ClearScalar");
            kDebugUniforms = shader.FindKernel("DebugUniforms");
            kClearCounters = shader.FindKernel("ClearCounters");
            kP0InitA = shader.FindKernel("P0_InitA");
            kP0InitB = shader.FindKernel("P0_InitB");
            kP0Sample = shader.FindKernel("P0_Sample");
            kP0Bounds = shader.FindKernel("P0_Bounds");
            kP1Edges = shader.FindKernel("P1_Edges");
            kP2Faces = shader.FindKernel("P2_Faces");
            kP3Sheets = shader.FindKernel("P3_Sheets");
            kP4Qef = shader.FindKernel("P4_QEF");
            kP5Match = shader.FindKernel("P5_Match");
            kP6Poly = shader.FindKernel("P6_Polygons");
            kP7Split = shader.FindKernel("P7_SplitCompact");
            kP7Copy = shader.FindKernel("P7_CopyKeys");
            kP8Val = shader.FindKernel("P8_Validate");
            kP9Compact = shader.FindKernel("P9_Compact");
        }

        private void Bind(int kernel, string[] names)
        {
            var map = new Dictionary<string, ComputeBuffer>();
            // Built on demand below; explicit switch keeps binding minimal per kernel.
            foreach (var n in names)
            {
                ComputeBuffer b = GetBuffer(n);
                if (b != null) shader.SetBuffer(kernel, n, b);
            }
        }

        private ComputeBuffer GetBuffer(string n)
        {
            if (n.StartsWith("R_")) n = n.Substring(2);
            switch (n)
            {
                case "Scalar": return Scalar;
                case "Counters": return Counters;
                case "Keys": return Keys;
                case "KeysB": return KeysB;
                case "CellStatus": return CellStatus;
                case "RefineReq": return RefineReq;
                case "CellBlocked": return CellBlocked;
                case "CornerF": return CornerF;
                case "RootT": return RootT;
                case "RootCount": return RootCount;
                case "EdgeStatus": return EdgeStatus;
                case "FaceStatus": return FaceStatus;
                case "FaceArcA": return FaceArcA;
                case "FaceArcB": return FaceArcB;
                case "CellSheets": return CellSheets;
                case "RootSheet": return RootSheet;
                case "SheetStatus": return SheetStatus;
                case "VertexPos": return VertexPos;
                case "VertexNormal": return VertexNormal;
                case "VertexRes": return VertexRes;
                case "FineOwner": return FineOwner;
                case "TriCount": return TriCount;
                case "TriVerts": return TriVerts;
                case "TriRootKey": return TriRootKey;
                case "SlotMap": return SlotMap;
                case "AcceptedPos": return AcceptedPos;
                case "AcceptedIdx": return AcceptedIdx;
                case "AcceptedProv": return AcceptedProv;
            }
            return null;
        }

        private static readonly string[] B_ClearScalar = { "Scalar" };
        private static readonly string[] B_ClearCounters = { "Counters" };
        private static readonly string[] B_P0InitA = { "R_Scalar", "R_Keys", "CellStatus", "RefineReq", "CellBlocked", "CellSheets", "RootSheet", "SheetStatus" };
        private static readonly string[] B_P0InitB = { "R_Scalar", "R_Keys", "RootCount", "EdgeStatus", "FaceStatus", "FaceArcA", "FaceArcB" };
        private static readonly string[] B_P0Sample = { "R_Scalar", "R_Keys", "CellStatus", "RefineReq", "CornerF", "FineOwner", "Counters" };
        private static readonly string[] B_P0Bounds = { "R_Scalar", "R_Keys", "R_FineOwner", "CellStatus", "RefineReq", "CellBlocked", "Counters" };
        private static readonly string[] B_P1 = { "R_Scalar", "R_Keys", "R_CornerF", "RootT", "RootCount", "EdgeStatus", "CellStatus", "RefineReq", "Counters" };
        private static readonly string[] B_P2 = { "R_Scalar", "R_Keys", "R_CornerF", "R_RootCount", "R_EdgeStatus", "FaceStatus", "FaceArcA", "FaceArcB", "CellStatus", "RefineReq", "Counters" };
        private static readonly string[] B_P3 = { "R_Scalar", "R_Keys", "R_CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_FaceStatus", "R_FaceArcA", "R_FaceArcB", "CellStatus", "RefineReq", "CellSheets", "RootSheet", "SheetStatus", "VertexNormal", "Counters" };
        private static readonly string[] B_P4 = { "R_Scalar", "R_Keys", "R_CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "CellStatus", "RefineReq", "SheetStatus", "VertexPos", "VertexRes", "VertexNormal", "Counters" };
        private static readonly string[] B_P5 = { "R_Scalar", "R_Keys", "R_CellBlocked", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "CellStatus", "RefineReq", "Counters" };
        private static readonly string[] B_P6 = { "R_Scalar", "R_Keys", "R_CellStatus", "R_CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "R_VertexPos", "TriCount", "TriVerts", "TriRootKey", "Counters" };
        private static readonly string[] B_P7Split = { "R_Keys", "R_RefineReq", "Scalar", "KeysB" };
        private static readonly string[] B_P7Copy = { "R_KeysB", "Scalar", "Keys" };
        private static readonly string[] B_P8 = { "R_Scalar", "R_Keys", "R_CellSheets", "R_RootT", "R_RootCount", "R_TriCount", "R_TriVerts", "R_VertexPos", "Counters" };
        private static readonly string[] B_P9 = { "R_Keys", "R_CellStatus", "R_CellBlocked", "R_TriCount", "R_TriVerts", "R_VertexPos", "Scalar", "Counters", "SlotMap", "AcceptedPos", "AcceptedIdx", "AcceptedProv" };

        private void SetupUniforms(CadcTestConfig c)
        {
            shader.SetInt("FieldMode", c.FieldMode);
            shader.SetFloat("FieldParam", c.FieldParam);
            shader.SetFloat("DomainMinX", c.DomainMinX);
            shader.SetFloat("DomainMinY", c.DomainMinY);
            shader.SetFloat("DomainMinZ", c.DomainMinZ);
            shader.SetFloat("HMin", CadcTestConfigs.HMin);
            shader.SetInt("MaxLevel", c.MaxLevel);
            shader.SetInt("DepthCap", c.DepthCapLevel);
            shader.SetInt("FineDim", c.FineDim);
            shader.SetFloat("Lf", c.Lf);
            shader.SetFloat("EpsF", c.EpsF);
            shader.SetFloat("EpsG", c.EpsG);
            shader.SetFloat("EpsZero", c.EpsZero);
            shader.SetFloat("Gmin", c.Gmin);
            shader.SetFloat("GedgeMin", c.GedgeMin);
            shader.SetFloat("KappaMax", c.KappaMax);
            shader.SetFloat("ThetaChart", c.ThetaChart);
            shader.SetFloat("ThetaNum", c.ThetaNum);
            shader.SetFloat("EMax", c.EMax);
            shader.SetFloat("ErootWorld", c.ErootWorld);
            shader.SetFloat("SaddleMargin", c.SaddleMargin);
            shader.SetFloat("ThetaMinSin2", c.ThetaMinSin2);
            shader.SetInt("SheetCap", c.SheetCap);
        }

        private static uint PackKey(int lvl, int ix, int iy, int iz)
        {
            return (uint)(lvl & 7) | ((uint)(ix & 63) << 3) | ((uint)(iy & 63) << 9) | ((uint)(iz & 63) << 15);
        }

        private static uint[] BuildInitialKeys(CadcTestConfig c)
        {
            if (c.InitialMixedT7)
            {
                // fine x<0 at level2 (h=0.25), coarse x>=0 at level1 (h=0.5)
                var list = new List<uint>();
                int fineLvl = 2;
                int fineSpan = 1 << (c.MaxLevel - fineLvl);
                int nFine = c.FineDim / fineSpan; // 4 for side 1
                // fine x<0: ix in [0, nFine/2)
                for (int iz = 0; iz < nFine; iz++)
                    for (int iy = 0; iy < nFine; iy++)
                        for (int ix = 0; ix < nFine / 2; ix++)
                            list.Add(PackKey(fineLvl, ix, iy, iz));
                int coarseLvl = 1;
                int coarseSpan = 1 << (c.MaxLevel - coarseLvl);
                int nCoarse = c.FineDim / coarseSpan; // 2
                for (int iz = 0; iz < nCoarse; iz++)
                    for (int iy = 0; iy < nCoarse; iy++)
                        for (int ix = 1; ix < nCoarse; ix++)
                            list.Add(PackKey(coarseLvl, ix, iy, iz));
                return list.ToArray();
            }
            else
            {
                int lvl = c.InitLevel;
                int span = 1 << (c.MaxLevel - lvl);
                int n = c.FineDim / span;
                var arr = new uint[n * n * n];
                int p = 0;
                for (int iz = 0; iz < n; iz++)
                    for (int iy = 0; iy < n; iy++)
                        for (int ix = 0; ix < n; ix++)
                            arr[p++] = PackKey(lvl, ix, iy, iz);
                return arr;
            }
        }

        private void TimedDispatch(string name, int kernel, int groupsX)
        {
            var sw = Stopwatch.StartNew();
            shader.Dispatch(kernel, Math.Max(1, groupsX), 1, 1);
            sw.Stop();
            if (!passMs.ContainsKey(name)) passMs[name] = 0.0;
            passMs[name] += sw.Elapsed.TotalMilliseconds;
        }

        public CadcRunResult Build(CadcTestConfig c)
        {
            if (c.FineDim * c.FineDim * c.FineDim > MAX_FINE) throw new InvalidOperationException("FineDim exceeds MAX_FINE");
            var totalSw = Stopwatch.StartNew();
            passMs.Clear();
            SetupUniforms(c);

            uint[] keys0 = BuildInitialKeys(c);
            if (keys0.Length > MAXC) throw new InvalidOperationException("Initial keys exceed MAXC");
            Keys.SetData(keys0, 0, 0, keys0.Length);
            var scalar = new uint[32];
            scalar[0] = (uint)keys0.Length;
            Scalar.SetData(scalar);

            var result = new CadcRunResult { Name = c.Name };
            int cellCount = keys0.Length;
            bool finalExported = false;
            bool budgetRejected = false;
            int wave = 0;

            for (wave = 0; wave < MAX_WAVES; wave++)
            {
                scalar[0] = (uint)cellCount;
                scalar[16] = (c.InitialMixedT7 && wave == 0) ? 1u : 0u;
                Scalar.SetData(scalar);
                Bind(kClearCounters, B_ClearCounters);
                TimedDispatch("ClearCounters", kClearCounters, 1);

                int groups = (cellCount + 63) / 64;
                Bind(kP0InitA, B_P0InitA); TimedDispatch("P0_InitA", kP0InitA, groups);
                Bind(kP0InitB, B_P0InitB); TimedDispatch("P0_InitB", kP0InitB, groups);
                Bind(kP0Sample, B_P0Sample); TimedDispatch("P0_Sample", kP0Sample, groups);
                Bind(kP0Bounds, B_P0Bounds); TimedDispatch("P0_Bounds", kP0Bounds, groups);
                Bind(kP1Edges, B_P1); TimedDispatch("P1_Edges", kP1Edges, groups);
                Bind(kP2Faces, B_P2); TimedDispatch("P2_Faces", kP2Faces, groups);
                Bind(kP3Sheets, B_P3); TimedDispatch("P3_Sheets", kP3Sheets, groups);
                Bind(kP4Qef, B_P4); TimedDispatch("P4_QEF", kP4Qef, groups);
                Bind(kP5Match, B_P5); TimedDispatch("P5_Match", kP5Match, groups);
                Bind(kP6Poly, B_P6); TimedDispatch("P6_Polygons", kP6Poly, groups);
                Bind(kP8Val, B_P8); TimedDispatch("P8_Validate", kP8Val, groups);

                var counters = new uint[64];
                Counters.GetData(counters);
                var ws = new CadcWaveSummary
                {
                    Wave = wave,
                    CellCount = cellCount,
                    EdgeTotal = counters[0], EdgeTwo = counters[1], EdgeAnyRoot = counters[2], EdgeSimple = counters[3],
                    EdgeCap = counters[4], EdgeTangent = counters[5], EdgeNode = counters[6], EdgeUndet = counters[7],
                    FaceSaddle = counters[8], FacePattern = counters[9], SheetGradient = counters[10], SheetCap = counters[11],
                    SheetSplit = counters[12], Interior = counters[13], QefRes = counters[14], QefIll = counters[15],
                    QefEnv = counters[16], CrossLod = counters[17], TriTotal = counters[23], CellsRoot = counters[24],
                    BoundarySkip = counters[25], PolyFail = counters[26], P8Fail = counters[28], OrientFail = counters[20],
                    Degen = counters[21], NonFinite = counters[22]
                };
                result.WaveTrace.Add(ws);

                Bind(kP7Split, B_P7Split); TimedDispatch("P7_SplitCompact", kP7Split, 1);
                Scalar.GetData(scalar);
                if (scalar[2] != 0u)
                {
                    budgetRejected = true;
                    cellCount = (int)scalar[0];
                    break;
                }
                if (scalar[1] != 0u)
                {
                    int newCount = (int)scalar[7];
                    Bind(kP7Copy, B_P7Copy);
                    TimedDispatch("P7_CopyKeys", kP7Copy, (newCount + 63) / 64);
                    Scalar.GetData(scalar);
                    cellCount = (int)scalar[0];
                    continue;
                }
                // stable: run P9 compaction on the final evaluated leaves
                Bind(kP9Compact, B_P9); TimedDispatch("P9_Compact", kP9Compact, 1);
                Scalar.GetData(scalar);
                finalExported = true;
                break;
            }

            if (!finalExported && !budgetRejected)
            {
                budgetRejected = true; // wave budget exhausted
            }
            if (!finalExported)
            {
                scalar[3] = 0; scalar[4] = 0; scalar[5] = 0;
                if (scalar[6] == 0u) scalar[6] = 16u; // ST_BUDGET
            }
            Scalar.GetData(scalar);
            result.CellCountFinal = (int)scalar[0];
            result.WaveCount = wave + 1;
            result.RegionValid = scalar[5] != 0u && !budgetRejected;
            result.BudgetRejected = budgetRejected;
            result.RejectCode = scalar[6];
            result.AcceptedVertexCount = (int)scalar[3];
            result.AcceptedTriangleCount = (int)scalar[4];

            var finalCounters = new uint[64];
            Counters.GetData(finalCounters);
            result.FinalCounters = finalCounters;

            if (result.AcceptedVertexCount > 0)
            {
                result.AcceptedPositions = new float[result.AcceptedVertexCount * 3];
                AcceptedPos.GetData(result.AcceptedPositions, 0, 0, result.AcceptedVertexCount * 3);
                result.AcceptedProv = new uint[result.AcceptedVertexCount];
                AcceptedProv.GetData(result.AcceptedProv, 0, 0, result.AcceptedVertexCount);
            }
            else
            {
                result.AcceptedPositions = new float[0];
                result.AcceptedProv = new uint[0];
            }
            if (result.AcceptedTriangleCount > 0)
            {
                result.AcceptedIndices = new int[result.AcceptedTriangleCount * 3];
                AcceptedIdx.GetData(result.AcceptedIndices, 0, 0, result.AcceptedTriangleCount * 3);
            }
            else
            {
                result.AcceptedIndices = new int[0];
            }

            // diagnostics readback (test harness only)
            int n = Math.Min(result.CellCountFinal, MAXC);
            var status = new uint[Math.Max(1, n)];
            var sheets = new uint[Math.Max(1, n)];
            var blocked = new uint[Math.Max(1, n)];
            if (n > 0)
            {
                CellStatus.GetData(status, 0, 0, n);
                CellSheets.GetData(sheets, 0, 0, n);
                CellBlocked.GetData(blocked, 0, 0, n);
                var rootCount = new uint[n * 12];
                var edgeStatus = new uint[n * 12];
                RootCount.GetData(rootCount, 0, 0, n * 12);
                EdgeStatus.GetData(edgeStatus, 0, 0, n * 12);
                var faceStatus = new uint[n * 6];
                FaceStatus.GetData(faceStatus, 0, 0, n * 6);
                int edgesTwo = 0, edgesAny = 0, cellsRoot = 0;
                for (int i = 0; i < n; i++)
                {
                    uint st = status[i];
                    if (!result.CellStatusHistogram.ContainsKey(st)) result.CellStatusHistogram[st] = 0;
                    result.CellStatusHistogram[st]++;
                    if (blocked[i] != 0) result.CellsBlocked++;
                    int sc = (int)sheets[i];
                    if (!result.SheetCountHistogram.ContainsKey(sc)) result.SheetCountHistogram[sc] = 0;
                    result.SheetCountHistogram[sc]++;
                    if (sc > result.MaxSheetsPerCell) result.MaxSheetsPerCell = sc;
                    if (sc > 0) cellsRoot++;
                    for (int e = 0; e < 12; e++)
                    {
                        uint rc = rootCount[i * 12 + e];
                        if (rc == 2) edgesTwo++;
                        if (rc > 0) edgesAny++;
                        uint es = edgeStatus[i * 12 + e];
                        if (!result.EdgeStatusHistogram.ContainsKey(es)) result.EdgeStatusHistogram[es] = 0;
                        result.EdgeStatusHistogram[es]++;
                    }
                    for (int f = 0; f < 6; f++)
                    {
                        uint fs = faceStatus[i * 6 + f];
                        if (!result.FaceStatusHistogram.ContainsKey(fs)) result.FaceStatusHistogram[fs] = 0;
                        result.FaceStatusHistogram[fs]++;
                    }
                }
                result.EdgesWithTwoRoots = edgesTwo;
                result.EdgesWithAnyRoot = edgesAny;
                result.CellsWithRoots = cellsRoot;
            }
            totalSw.Stop();
            result.TotalTicksMs = totalSw.ElapsedMilliseconds;
            result.PassMs = new Dictionary<string, double>(passMs);
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Scalar.Dispose(); Counters.Dispose(); Keys.Dispose(); KeysB.Dispose();
            CellStatus.Dispose(); RefineReq.Dispose(); CellBlocked.Dispose(); CornerF.Dispose();
            RootT.Dispose(); RootCount.Dispose(); EdgeStatus.Dispose(); FaceStatus.Dispose();
            FaceArcA.Dispose(); FaceArcB.Dispose(); CellSheets.Dispose(); RootSheet.Dispose();
            SheetStatus.Dispose(); VertexPos.Dispose(); VertexNormal.Dispose(); VertexRes.Dispose();
            FineOwner.Dispose(); TriCount.Dispose(); TriVerts.Dispose(); TriRootKey.Dispose();
            SlotMap.Dispose(); AcceptedPos.Dispose(); AcceptedIdx.Dispose(); AcceptedProv.Dispose();
        }
    }
}
