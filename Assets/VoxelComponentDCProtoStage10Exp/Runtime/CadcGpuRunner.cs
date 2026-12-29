using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Globalization;
using UnityEngine;

namespace VoxelComponentDCProtoStage10Exp
{
    public sealed class CadcWaveSummary
    {
        public int Wave;
        public int CellCount;
        public uint EdgeTotal, EdgeTwo, EdgeAnyRoot, EdgeSimple, EdgeCap, EdgeTangent, EdgeNode, EdgeUndet;
        public uint FaceSaddle, FacePattern, SheetGradient, SheetCap, SheetSplit, Interior;
        public uint QefRes, QefIll, QefEnv, CrossLod, TriTotal, CellsRoot, BoundarySkip, PolyFail, P8Fail, OrientFail, Degen, NonFinite;
        public int RefinedCells, MixedGrid;
        public uint TopoRefine;
        public uint CanonChecked, CanonFail, CanonRootedFaces, CanonArcs, CanonFallbackOk, CanonFallbackFail, Dbg54, Dbg55, Dbg56, Dbg57;
        public uint WindingConflicts, NonManifoldEdges, EdgeOwnershipErrors, MixedRefine;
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
        public uint[] AcceptedRootKeys;   // canonical root key per accepted triangle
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
        public uint[] FinalCounters = new uint[128];
        public uint CanonEdgeRoots, CanonRootedFaces, CanonArcs, CanonFaceUnsupported, CanonFaceAmbiguous, CanonChecked, CanonFail, CanonFallbackOk, CanonFallbackFail;
        public uint DrawArgsIndexCount, DrawArgsInstanceCount;
        public long BufferMemoryBytes, PeakMemoryBytes;
        public int RejectedCells;
        public uint GpuWindingConflicts, GpuNonManifoldEdges, GpuEdgeOwnershipErrors, GpuWindingChecked, GpuWindingBoundaryEdges;
        public uint TotalMixedRefineRequests;
        public float FieldProbeA, FieldProbeB;
    }

    public sealed class CadcGpuRunner : IDisposable
    {
        private const int MAXC = CadcTestConfigs.MaxCells;
        private const int K = CadcTestConfigs.KSheetCap;
        private const int MAX_FINE = 262144; // Stage2 experimental 64^3 owner lattice for level 6
        private const int ACCEPT_MAXV = CadcTestConfigs.AcceptMaxV;
        private const int ACCEPT_MAXT = CadcTestConfigs.AcceptMaxT;
        private const int MAX_WAVES = 12;
        private const int CMAXD = 65;
        private const int CNODES = 65 * 65 * 65;
        private const int CSLOTS = 3 * CNODES;

        private readonly ComputeShader shader;
        private readonly int kClearScalar, kDebugUniforms, kClearCounters, kP0InitA, kP0InitB, kP0Sample, kP0Bounds, kP0BoundsLocal, kP1Edges, kP2Faces, kP3Sheets, kP4Qef, kP5Match, kP6Poly, kP6Adaptive, kP7Split, kP7Copy, kP8Val, kP9Compact, kC0FineField, kC1CanonEdges, kC2CanonFaces, kC3FaceOwn, kC4CanonVal, kP2AdaptiveFaces, kC5PreResolve, kS5DrawArgs, kS5FieldProbe, kS5WindingValidate;
        private readonly int kS52ClearCandHead, kS52BuildCand, kS52CheckCand, kS52ClearAccHead, kS52ResetWinding, kS52BuildAcc, kS52CheckAcc, kS52ClearKeyMap, kS52FillKeyMap;

        private readonly ComputeBuffer Scalar = new ComputeBuffer(32, 4);
        private readonly ComputeBuffer Counters = new ComputeBuffer(128, 4);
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
        private readonly ComputeBuffer AcceptedRoot = new ComputeBuffer(ACCEPT_MAXT, 4);
        private readonly ComputeBuffer FineField = new ComputeBuffer(CNODES, 4);
        private readonly ComputeBuffer CEdgeStatus = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CEdgeRootCount = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CEdgeRootT = new ComputeBuffer(CSLOTS * 2, 4);
        private readonly ComputeBuffer CFaceKey = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceStatus = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceRootCount = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceRoots = new ComputeBuffer(CSLOTS * 4, 4);
        private readonly ComputeBuffer CFaceArcCount = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceArcRoots = new ComputeBuffer(CSLOTS * 4, 4);
        private readonly ComputeBuffer CFaceSideAKey = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceSideBKey = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer CFaceOwnerKey = new ComputeBuffer(CSLOTS, 4);
        private readonly ComputeBuffer PreCoarseSheet = new ComputeBuffer(MAXC * 24 * 4, 4);
        private readonly ComputeBuffer DrawArgs = new ComputeBuffer(5, 4);
        private readonly ComputeBuffer EdgeHead = new ComputeBuffer(MAXC * K, 4);
        private readonly ComputeBuffer EdgeNext = new ComputeBuffer(MAXC * 48 * 3, 4);
        private readonly ComputeBuffer KeyMap = new ComputeBuffer(1 << 21, 4);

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
            kP0BoundsLocal = shader.FindKernel("P0_BoundsLocal");
            kP1Edges = shader.FindKernel("P1_Edges");
            kP2Faces = shader.FindKernel("P2_Faces");
            kP3Sheets = shader.FindKernel("P3_Sheets");
            kP4Qef = shader.FindKernel("P4_QEF");
            kP5Match = shader.FindKernel("P5_Match");
            kP6Poly = shader.FindKernel("P6_Polygons");
            kP6Adaptive = shader.FindKernel("P6_AdaptivePolygons");
            kP7Split = shader.FindKernel("P7_SplitCompact");
            kP7Copy = shader.FindKernel("P7_CopyKeys");
            kP8Val = shader.FindKernel("P8_Validate");
            kP9Compact = shader.FindKernel("P9_Compact");
            kC0FineField = shader.FindKernel("C0_FineField");
            kC1CanonEdges = shader.FindKernel("C1_CanonicalEdges");
            kC2CanonFaces = shader.FindKernel("C2_CanonicalFaces");
            kC3FaceOwn = shader.FindKernel("C3_FaceOwnership");
            kC4CanonVal = shader.FindKernel("C4_CanonicalValidate");
            kP2AdaptiveFaces = shader.FindKernel("P2_AdaptiveFaces");
            kC5PreResolve = shader.FindKernel("C5_PreResolve");
            kS5DrawArgs = shader.FindKernel("S5_DrawArgs");
            kS5FieldProbe = shader.FindKernel("S5_FieldProbe");
            kS5WindingValidate = shader.FindKernel("S5_WindingValidate");
            kS52ClearCandHead = shader.FindKernel("S52_ClearCandHead");
            kS52BuildCand = shader.FindKernel("S52_BuildCandEdges");
            kS52CheckCand = shader.FindKernel("S52_CheckCandEdges");
            kS52ClearAccHead = shader.FindKernel("S52_ClearAccHead");
            kS52ResetWinding = shader.FindKernel("S52_ResetWindingCounters");
            kS52BuildAcc = shader.FindKernel("S52_BuildAccEdges");
            kS52CheckAcc = shader.FindKernel("S52_CheckAccEdges");
            kS52ClearKeyMap = shader.FindKernel("S52_ClearKeyMap");
            kS52FillKeyMap = shader.FindKernel("S52_FillKeyMap");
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
                case "AcceptedRoot": return AcceptedRoot;
                case "FineField": return FineField;
                case "CEdgeStatus": return CEdgeStatus;
                case "CEdgeRootCount": return CEdgeRootCount;
                case "CEdgeRootT": return CEdgeRootT;
                case "CFaceKey": return CFaceKey;
                case "CFaceStatus": return CFaceStatus;
                case "CFaceRootCount": return CFaceRootCount;
                case "CFaceRoots": return CFaceRoots;
                case "CFaceArcCount": return CFaceArcCount;
                case "CFaceArcRoots": return CFaceArcRoots;
                case "CFaceSideAKey": return CFaceSideAKey;
                case "CFaceSideBKey": return CFaceSideBKey;
                case "CFaceOwnerKey": return CFaceOwnerKey;
                case "PreCoarseSheet": return PreCoarseSheet;
                case "DrawArgs": return DrawArgs;
                case "EdgeHead": return EdgeHead;
                case "EdgeNext": return EdgeNext;
                case "KeyMap": return KeyMap;
            }
            return null;
        }

        private static readonly string[] B_ClearScalar = { "Scalar" };
        private static readonly string[] B_ClearCounters = { "Counters" };
        private static readonly string[] B_P0InitA = { "R_Scalar", "R_Keys", "CellStatus", "RefineReq", "CellBlocked", "CellSheets", "RootSheet", "SheetStatus" };
        private static readonly string[] B_P0InitB = { "R_Scalar", "R_Keys", "RootCount", "EdgeStatus", "FaceStatus", "FaceArcA", "FaceArcB" };
        private static readonly string[] B_P0Sample = { "R_Scalar", "R_Keys", "CellStatus", "RefineReq", "CellBlocked", "CornerF", "FineOwner", "Counters" };
        private static readonly string[] B_P0Bounds = { "R_Scalar", "R_Keys", "R_FineOwner", "CellStatus", "RefineReq", "CellBlocked", "Counters" };
        private static readonly string[] B_P1 = { "R_Scalar", "R_Keys", "R_CornerF", "RootT", "RootCount", "EdgeStatus", "CellStatus", "RefineReq", "CellBlocked", "Counters" };
        private static readonly string[] B_P2 = { "R_Scalar", "R_Keys", "R_CornerF", "R_RootCount", "R_EdgeStatus", "FaceStatus", "FaceArcA", "FaceArcB", "CellStatus", "RefineReq", "CellBlocked", "Counters" };
        private static readonly string[] B_P3 = { "R_Scalar", "R_Keys", "R_CellBlocked", "CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_FaceStatus", "R_FaceArcA", "R_FaceArcB", "CellStatus", "RefineReq", "CellSheets", "RootSheet", "SheetStatus", "VertexNormal", "Counters" };
        private static readonly string[] B_P4 = { "R_Scalar", "R_Keys", "R_CellBlocked", "CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "CellStatus", "RefineReq", "SheetStatus", "VertexPos", "VertexRes", "VertexNormal", "Counters" };
        private static readonly string[] B_P5 = { "R_Scalar", "R_Keys", "R_CellBlocked", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "CellStatus", "RefineReq", "Counters" };
        private static readonly string[] B_P6 = { "R_Scalar", "R_Keys", "R_CellStatus", "R_CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "R_VertexPos", "TriCount", "TriVerts", "TriRootKey", "Counters" };
        private static readonly string[] B_P7Split = { "R_Keys", "R_RefineReq", "Scalar", "KeysB" };
        private static readonly string[] B_P7Copy = { "R_KeysB", "Scalar", "Keys" };
        private static readonly string[] B_P8 = { "R_Scalar", "R_Keys", "R_CellSheets", "R_RootT", "R_RootCount", "R_TriCount", "R_TriVerts", "R_VertexPos", "Counters" };
        private static readonly string[] B_P6Adaptive = { "R_Scalar", "R_Keys", "R_FineOwner", "CellStatus", "RefineReq", "R_CellBlocked", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "R_VertexPos", "TriCount", "TriVerts", "TriRootKey", "Counters", "R_PreCoarseSheet" };
        private static readonly string[] B_S5DrawArgs = { "Scalar", "DrawArgs" };
        private static readonly string[] B_S5FieldProbe = { "DrawArgs" };
        private static readonly string[] B_Winding = { "R_Scalar", "Counters", "R_AcceptedIdx" };
        private static readonly string[] B_S52ClearCandHead = { "EdgeHead" };
        private static readonly string[] B_S52BuildCand = { "R_Scalar", "R_TriCount", "R_TriVerts", "EdgeHead", "EdgeNext", "Counters" };
        private static readonly string[] B_S52CheckCand = { "R_Scalar", "R_Keys", "R_TriCount", "R_TriVerts", "RefineReq", "CellStatus", "Counters", "EdgeHead", "EdgeNext" };
        private static readonly string[] B_S52ClearAccHead = { "EdgeHead" };
        private static readonly string[] B_S52ResetWinding = { "Counters" };
        private static readonly string[] B_S52BuildAcc = { "R_Scalar", "R_AcceptedIdx", "EdgeHead", "EdgeNext", "Counters" };
        private static readonly string[] B_S52CheckAcc = { "R_Scalar", "R_AcceptedIdx", "EdgeHead", "EdgeNext", "Counters" };
        private static readonly string[] B_S52ClearKeyMap = { "KeyMap" };
        private static readonly string[] B_S52FillKeyMap = { "R_Scalar", "R_Keys", "KeyMap" };
        private static readonly string[] B_P9 = { "R_Keys", "R_CellStatus", "R_CellBlocked", "R_TriCount", "R_TriVerts", "R_VertexPos", "R_TriRootKey", "Scalar", "Counters", "SlotMap", "AcceptedPos", "AcceptedIdx", "AcceptedProv", "AcceptedRoot", "R_KeyMap" };
        private static readonly string[] B_C0 = { "FineField" };
        private static readonly string[] B_C1 = { "R_FineField", "CEdgeStatus", "CEdgeRootCount", "CEdgeRootT", "Counters" };
        private static readonly string[] B_C2 = { "R_FineField", "R_CEdgeStatus", "R_CEdgeRootCount", "CFaceKey", "CFaceStatus", "CFaceRootCount", "CFaceRoots", "CFaceArcCount", "CFaceArcRoots", "Counters" };
        private static readonly string[] B_C3 = { "R_Scalar", "R_Keys", "R_FineOwner", "CFaceSideAKey", "CFaceSideBKey", "CFaceOwnerKey" };
        private static readonly string[] B_C4 = { "R_CFaceStatus", "R_CFaceRootCount", "R_CFaceRoots", "R_CFaceArcCount", "R_CFaceArcRoots", "R_CFaceOwnerKey", "R_CFaceSideAKey", "R_CFaceSideBKey", "Counters" };
        private static readonly string[] B_C5 = { "R_Scalar", "R_Keys", "R_FineOwner", "R_RootT", "R_RootCount", "R_EdgeStatus", "R_CellSheets", "R_RootSheet", "R_SheetStatus", "R_CellBlocked", "PreCoarseSheet", "R_CFaceStatus", "R_CFaceArcCount", "R_CFaceArcRoots" };
        private static readonly string[] B_P2Adaptive = { "R_Scalar", "R_Keys", "R_RootT", "R_RootCount", "R_EdgeStatus", "FaceStatus", "FaceArcA", "FaceArcB", "CellStatus", "RefineReq", "Counters", "R_CFaceStatus", "R_CFaceArcCount", "R_CFaceArcRoots" };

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
            shader.SetInt("LocalAdaptive", c.LocalAdaptive ? 1 : 0);
            shader.SetInt("LatticeLevel", c.LocalAdaptive ? c.LatticeLevel : 5);
            shader.SetInt("MaxExpLevel", c.LocalAdaptive ? c.MaxExpLevel : c.MaxLevel);
            shader.SetInt("ReverseTraversal", c.ReverseTraversal ? 1 : 0);
            shader.SetInt("S5Preset", c.S5Preset);
            shader.SetInt("RefineMixedRootFaces", c.RefineMixedRootFaces ? 1 : 0);
            shader.SetInt("InjectWindingConflict", c.InjectWindingConflict ? 1 : 0);
            shader.SetInt("TrueMixedLod", c.TrueMixedLod ? 1 : 0);
            shader.SetInt("RandomTraversal", c.RandomTraversal ? 1 : 0);
            shader.SetInt("TraversalSeed", c.TraversalSeed);
        }

        private static uint PackKey(int lvl, int ix, int iy, int iz)
        {
            return (uint)(lvl & 7) | ((uint)(ix & 63) << 3) | ((uint)(iy & 63) << 9) | ((uint)(iz & 63) << 15);
        }

        private static uint[] BuildInitialKeys(CadcTestConfig c)
        {
            if (c.Region3x3)
            {
                // 3x3 neighboring columns over a 48^3 fine lattice. Levels 3/4/5
                // differ by at most one across every shared region boundary.
                int[] lvls = { 3, 4, 3, 4, 5, 4, 3, 4, 5 };
                int regW = c.FineDim / 3;
                var list = new List<uint>();
                for (int ry = 0; ry < 3; ry++)
                for (int rx = 0; rx < 3; rx++)
                {
                    int lvl = lvls[ry * 3 + rx];
                    int span = 1 << (c.LatticeLevel - lvl);
                    int nx = regW / span;
                    int x0 = rx * regW / span;
                    int y0 = ry * regW / span;
                    int nz = c.FineDim / span;
                    for (int iz = 0; iz < nz; iz++)
                    for (int iy = 0; iy < nx; iy++)
                    for (int ix = 0; ix < nx; ix++)
                        list.Add(PackKey(lvl, x0 + ix, y0 + iy, iz));
                }
                return list.ToArray();
            }
            if (c.InitialSplitGrid)
            {
                int baseLvl = c.LatticeLevel - 1;
                int n = c.FineDim / 2;
                var list = new List<uint>();
                for (int iz = 0; iz < n; iz++)
                {
                    for (int iy = 0; iy < n; iy++)
                    {
                        for (int ix = 0; ix < n; ix++)
                        {
                            bool isSplit = (ix == c.SplitAX && iy == c.SplitAY && iz == c.SplitAZ) ||
                                (c.SplitCount >= 2 && ix == c.SplitBX && iy == c.SplitBY && iz == c.SplitBZ);
                            if (isSplit)
                            {
                                for (int dz = 0; dz < 2; dz++)
                                    for (int dy = 0; dy < 2; dy++)
                                        for (int dx = 0; dx < 2; dx++)
                                            list.Add(PackKey(baseLvl + 1, ix * 2 + dx, iy * 2 + dy, iz * 2 + dz));
                            }
                            else
                            {
                                list.Add(PackKey(baseLvl, ix, iy, iz));
                            }
                        }
                    }
                }
                return list.ToArray();
            }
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
                int span = 1 << ((c.LocalAdaptive ? c.LatticeLevel : c.MaxLevel) - lvl);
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
            scalar[17] = c.LocalAdaptive ? 1u : 0u;
            scalar[19] = 0u;
            scalar[20] = 0u;
            Scalar.SetData(scalar);

            var result = new CadcRunResult { Name = c.Name };
            if (c.LocalAdaptive)
            {
                Bind(kC0FineField, B_C0); TimedDispatch("C0_FineField", kC0FineField, (CNODES + 63) / 64);
                Bind(kC1CanonEdges, B_C1); TimedDispatch("C1_CanonicalEdges", kC1CanonEdges, (CSLOTS + 63) / 64);
                Bind(kC2CanonFaces, B_C2); TimedDispatch("C2_CanonicalFaces", kC2CanonFaces, (CSLOTS + 63) / 64);
            }
            int cellCount = keys0.Length;
            bool finalExported = false;
            bool budgetRejected = false;
            int wave = 0;

            for (wave = 0; wave < MAX_WAVES; wave++)
            {
                scalar[0] = (uint)cellCount;
                scalar[16] = (c.InitialMixedT7 && wave == 0) ? 1u : 0u;
                scalar[17] = c.LocalAdaptive ? 1u : 0u;
                Scalar.SetData(scalar);
                Bind(kClearCounters, B_ClearCounters);
                TimedDispatch("ClearCounters", kClearCounters, 1);

                int groups = (cellCount + 63) / 64;
                Bind(kP0InitA, B_P0InitA); TimedDispatch("P0_InitA", kP0InitA, groups);
                Bind(kP0InitB, B_P0InitB); TimedDispatch("P0_InitB", kP0InitB, groups);
                Bind(kP0Sample, B_P0Sample); TimedDispatch("P0_Sample", kP0Sample, groups);
                if (c.LocalAdaptive) { Bind(kP0BoundsLocal, B_P0Bounds); TimedDispatch("P0_BoundsLocal", kP0BoundsLocal, groups); }
                else { Bind(kP0Bounds, B_P0Bounds); TimedDispatch("P0_Bounds", kP0Bounds, groups); }
                if (c.LocalAdaptive)
                {
                    Bind(kC3FaceOwn, B_C3); TimedDispatch("C3_FaceOwnership", kC3FaceOwn, (CSLOTS + 63) / 64);
                }
                Bind(kP1Edges, B_P1); TimedDispatch("P1_Edges", kP1Edges, groups);
                if (c.LocalAdaptive)
                {
                    Bind(kP2AdaptiveFaces, B_P2Adaptive); TimedDispatch("P2_AdaptiveFaces", kP2AdaptiveFaces, groups);
                }
                else
                {
                    Bind(kP2Faces, B_P2); TimedDispatch("P2_Faces", kP2Faces, groups);
                }
                Bind(kP3Sheets, B_P3); TimedDispatch("P3_Sheets", kP3Sheets, groups);
                Bind(kP4Qef, B_P4); TimedDispatch("P4_QEF", kP4Qef, groups);
                Bind(kP5Match, B_P5); TimedDispatch("P5_Match", kP5Match, groups);
                if (c.LocalAdaptive)
                {
                    Bind(kC5PreResolve, B_C5); TimedDispatch("C5_PreResolve", kC5PreResolve, groups);
                    Bind(kC4CanonVal, B_C4); TimedDispatch("C4_CanonicalValidate", kC4CanonVal, (CSLOTS + 63) / 64);
                    Bind(kP6Adaptive, B_P6Adaptive); TimedDispatch("P6_AdaptivePolygons", kP6Adaptive, groups);
                }
                else
                {
                    Bind(kP6Poly, B_P6); TimedDispatch("P6_Polygons", kP6Poly, groups);
                }
                Bind(kP8Val, B_P8); TimedDispatch("P8_Validate", kP8Val, groups);
                if (c.TrueMixedLod)
                {
                    // Stage 5.2 mixed-LOD topology gate: detect shared-edge winding
                    // folds and non-manifold incidences, then request targeted
                    // refinement of only the coarse cells in conflicting polygons.
                    Bind(kS52ClearCandHead, B_S52ClearCandHead); TimedDispatch("S52_ClearCandHead", kS52ClearCandHead, (MAXC * K + 63) / 64);
                    Bind(kS52BuildCand, B_S52BuildCand); TimedDispatch("S52_BuildCandEdges", kS52BuildCand, (cellCount * 48 + 63) / 64);
                    Bind(kS52CheckCand, B_S52CheckCand); TimedDispatch("S52_CheckCandEdges", kS52CheckCand, (cellCount * 48 * 3 + 63) / 64);
                }

                var counters = new uint[128];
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
                    Degen = counters[21], NonFinite = counters[22], TopoRefine = counters[41],
                    CanonChecked = counters[47], CanonFail = counters[48], CanonRootedFaces = counters[43], CanonArcs = counters[44],
                    CanonFallbackOk = counters[49], CanonFallbackFail = counters[50],
                    Dbg54 = counters[54], Dbg55 = counters[55], Dbg56 = counters[56], Dbg57 = counters[57],
                    WindingConflicts = counters[58], NonManifoldEdges = counters[59],
                    EdgeOwnershipErrors = counters[60], MixedRefine = counters[63]
                };
                result.WaveTrace.Add(ws);
                result.TotalMixedRefineRequests += counters[63];

                Bind(kP7Split, B_P7Split); TimedDispatch("P7_SplitCompact", kP7Split, 1);
                Scalar.GetData(scalar);
                ws.RefinedCells = (int)scalar[20];
                ws.MixedGrid = (int)scalar[19];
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
                if (c.TrueMixedLod)
                {
                    Bind(kS52ClearKeyMap, B_S52ClearKeyMap); TimedDispatch("S52_ClearKeyMap", kS52ClearKeyMap, ((1 << 21) + 63) / 64);
                    Bind(kS52FillKeyMap, B_S52FillKeyMap); TimedDispatch("S52_FillKeyMap", kS52FillKeyMap, (cellCount + 63) / 64);
                }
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

            if (c.EnableWindingValidation && result.AcceptedTriangleCount > 0)
            {
                if (c.TrueMixedLod)
                {
                    Bind(kS52ResetWinding, B_S52ResetWinding); TimedDispatch("S52_ResetWindingCounters", kS52ResetWinding, 1);
                    Bind(kS52ClearAccHead, B_S52ClearAccHead); TimedDispatch("S52_ClearAccHead", kS52ClearAccHead, (ACCEPT_MAXV + 63) / 64);
                    Bind(kS52BuildAcc, B_S52BuildAcc); TimedDispatch("S52_BuildAccEdges", kS52BuildAcc, (result.AcceptedTriangleCount + 63) / 64);
                    Bind(kS52CheckAcc, B_S52CheckAcc); TimedDispatch("S52_CheckAccEdges", kS52CheckAcc, (result.AcceptedTriangleCount * 3 + 63) / 64);
                }
                else
                {
                    Bind(kS5WindingValidate, B_Winding);
                    TimedDispatch("S5_WindingValidate", kS5WindingValidate, (result.AcceptedTriangleCount + 63) / 64);
                }
                var wc = new uint[128];
                Counters.GetData(wc);
                result.GpuWindingConflicts = wc[58];
                result.GpuNonManifoldEdges = wc[59];
                result.GpuEdgeOwnershipErrors = wc[60];
                result.GpuWindingChecked = wc[61];
                result.GpuWindingBoundaryEdges = wc[62];
                if (!c.InjectWindingConflict && (result.GpuWindingConflicts > 0u || result.GpuNonManifoldEdges > 0u || result.GpuEdgeOwnershipErrors > 0u))
                {
                    scalar[3] = 0u; scalar[4] = 0u; scalar[5] = 0u; scalar[6] = 20u;
                    result.RegionValid = false;
                    result.RejectCode = 20u;
                    result.AcceptedVertexCount = 0;
                    result.AcceptedTriangleCount = 0;
                    result.AcceptedPositions = new float[0];
                    result.AcceptedProv = new uint[0];
                    result.AcceptedIndices = new int[0];
                    result.AcceptedRootKeys = new uint[0];
                }
            }
            Scalar.SetData(scalar);
            Bind(kS5DrawArgs, B_S5DrawArgs);
            TimedDispatch("S5_DrawArgs", kS5DrawArgs, 1);
            var drawArgs = new uint[5];
            DrawArgs.GetData(drawArgs);
            if (c.ProbeField)
            {
                Bind(kS5FieldProbe, B_S5FieldProbe);
                TimedDispatch("S5_FieldProbe", kS5FieldProbe, 1);
                DrawArgs.GetData(drawArgs);
                result.FieldProbeA = BitConverter.Int32BitsToSingle((int)drawArgs[2]);
                result.FieldProbeB = BitConverter.Int32BitsToSingle((int)drawArgs[3]);
            }
            result.DrawArgsIndexCount = drawArgs[0];
            result.DrawArgsInstanceCount = drawArgs[1];

            var finalCounters = new uint[128];
            Counters.GetData(finalCounters);
            result.FinalCounters = finalCounters;
            result.GpuWindingConflicts = finalCounters[58];
            result.GpuNonManifoldEdges = finalCounters[59];
            result.GpuEdgeOwnershipErrors = finalCounters[60];
            result.GpuWindingChecked = finalCounters[61];
            result.GpuWindingBoundaryEdges = finalCounters[62];
            result.CanonRootedFaces = finalCounters[43];
            result.CanonArcs = finalCounters[44];
            result.CanonFaceUnsupported = finalCounters[45];
            result.CanonFaceAmbiguous = finalCounters[46];
            result.CanonChecked = finalCounters[47];
            result.CanonFail = finalCounters[48];
            result.CanonFallbackOk = finalCounters[49];
            result.CanonFallbackFail = finalCounters[50];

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
                result.AcceptedRootKeys = new uint[result.AcceptedTriangleCount];
                AcceptedRoot.GetData(result.AcceptedRootKeys, 0, 0, result.AcceptedTriangleCount);
            }
            else
            {
                result.AcceptedIndices = new int[0];
                result.AcceptedRootKeys = new uint[0];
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
            if (c.Name.StartsWith("T3") || c.Name.StartsWith("A_") || c.Name.StartsWith("B_") ||
                c.Name.StartsWith("C_") || c.Name.StartsWith("D_") || c.Name.StartsWith("E_") ||
                c.Name.StartsWith("F_") || c.Name.StartsWith("G_") || c.Name.StartsWith("H_") ||
                c.Name.StartsWith("SF") || c.Name.StartsWith("N") || c.Name.StartsWith("I") ||
                c.Name.StartsWith("M") || c.Name.StartsWith("S7"))
            {
                DumpStage2Diagnostics(c, result);
                if (c.LocalAdaptive) DumpCanonicalDiagnostics(c, result);
            }
            foreach (var kv in result.CellStatusHistogram) if (kv.Key != 0) result.RejectedCells += kv.Value;
            result.BufferMemoryBytes = BufferMemoryBytesTotal();
            long readbackBytes = (long)result.AcceptedPositions.Length * 4 + (long)result.AcceptedIndices.Length * 4
                + (long)result.AcceptedProv.Length * 4 + (long)result.AcceptedRootKeys.Length * 4;
            result.PeakMemoryBytes = result.BufferMemoryBytes + readbackBytes;
            totalSw.Stop();
            result.TotalTicksMs = totalSw.ElapsedMilliseconds;
            result.PassMs = new Dictionary<string, double>(passMs);
            return result;
        }





        private void DumpStage2Diagnostics(CadcTestConfig c, CadcRunResult result)
        {
            int n = Math.Min(result.CellCountFinal, MAXC);
            if (n <= 0) return;
            string diagDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage10", "diagnostics");
            Directory.CreateDirectory(diagDir);
            var inv = CultureInfo.InvariantCulture;
            using (var ww = new StreamWriter(Path.Combine(diagDir, c.Name + "_waves.csv"), false))
            {
                ww.WriteLine("wave,cells,refinedCells,mixedGrid,qefRes,qefEnv,qefIll,sheetSplit,sheetCap,crossLod,triTotal,p8Fail,polyFail,topoRefine,canonChecked,canonFail,canonRootedFaces,canonArcs,fallbackOk,fallbackFail,dbg54,dbg55,dbg56,dbg57");
                foreach (var w in result.WaveTrace)
                {
                    ww.WriteLine(string.Format(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19},{20},{21},{22},{23}",
                        w.Wave, w.CellCount, w.RefinedCells, w.MixedGrid, w.QefRes, w.QefEnv, w.QefIll, w.SheetSplit, w.SheetCap, w.CrossLod, w.TriTotal, w.P8Fail, w.PolyFail, w.TopoRefine,
                        w.CanonChecked, w.CanonFail, w.CanonRootedFaces, w.CanonArcs,
                        w.CanonFallbackOk, w.CanonFallbackFail, w.Dbg54, w.Dbg55, w.Dbg56, w.Dbg57));
                }
            }
            var keysArr = new uint[n]; Keys.GetData(keysArr, 0, 0, n);
            var status = new uint[n]; CellStatus.GetData(status, 0, 0, n);
            var blocked = new uint[n]; CellBlocked.GetData(blocked, 0, 0, n);
            var sheets = new uint[n]; CellSheets.GetData(sheets, 0, 0, n);
            var ssArr = new uint[n * K]; SheetStatus.GetData(ssArr, 0, 0, n * K);
            var vpArr = new float[n * K * 3]; VertexPos.GetData(vpArr, 0, 0, n * K * 3);
            var vrArr = new float[n * K]; VertexRes.GetData(vrArr, 0, 0, n * K);
            double em = (double)c.EMax;
            // Raw per-triangle dump for independent Stage 3 provenance/topology analysis.
            var triCntD = new uint[n * 24];
            TriCount.GetData(triCntD, 0, 0, n * 24);
            var triVertD = new int[n * 48 * 3];
            TriVerts.GetData(triVertD, 0, 0, n * 48 * 3);
            var triRootD = new uint[n * 48];
            TriRootKey.GetData(triRootD, 0, 0, n * 48);
            var rootTD = new float[n * 24];
            RootT.GetData(rootTD, 0, 0, n * 24);
            using (var tw = new StreamWriter(Path.Combine(diagDir, c.Name + "_tris.csv"), false))
            {
                tw.WriteLine("cell,lvl,ix,iy,iz,rootSlot,e,ord,rootT,rootKey,tri,slot0,slot1,slot2,x0,y0,z0,x1,y1,z1,x2,y2,z2");
                for (int i = 0; i < n; i++)
                {
                    uint ky = keysArr[i];
                    int lv = (int)(ky & 7u);
                    int kx = (int)((ky >> 3) & 63u), kyy = (int)((ky >> 9) & 63u), kz = (int)((ky >> 15) & 63u);
                    for (int rs = 0; rs < 24; rs++)
                    {
                        int nt = (int)triCntD[i * 24 + rs];
                        for (int t = 0; t < nt; t++)
                        {
                            int tb = (i * 48 + rs * 2 + t) * 3;
                            int s0 = triVertD[tb], s1 = triVertD[tb + 1], s2 = triVertD[tb + 2];
                            double x0 = vpArr[s0 * 3], y0 = vpArr[s0 * 3 + 1], z0 = vpArr[s0 * 3 + 2];
                            double x1 = vpArr[s1 * 3], y1 = vpArr[s1 * 3 + 1], z1 = vpArr[s1 * 3 + 2];
                            double x2 = vpArr[s2 * 3], y2 = vpArr[s2 * 3 + 1], z2 = vpArr[s2 * 3 + 2];
                            tw.WriteLine(string.Format(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8:R},{9},{10},{11},{12},{13},{14:R},{15:R},{16:R},{17:R},{18:R},{19:R},{20:R},{21:R},{22:R}",
                                i, lv, kx, kyy, kz, rs, rs / 2, rs & 1, rootTD[i * 24 + rs], triRootD[i * 48 + rs * 2 + t], t,
                                s0, s1, s2, x0, y0, z0, x1, y1, z1, x2, y2, z2));
                        }
                    }
                }
            }
            using (var cw = new StreamWriter(Path.Combine(diagDir, c.Name + "_cells.csv"), false))
            {
                cw.WriteLine("cell,lvl,ix,iy,iz,cellStatus,blocked,sheetCount,sheet,sheetStatus,x,y,z,rrms,geoDist,envOutside,envExcess,validQef");
                for (int i = 0; i < n; i++)
                {
                    if (sheets[i] == 0) continue;
                    uint key = keysArr[i];
                    int lvl = (int)(key & 7u);
                    int ix = (int)((key >> 3) & 63u), iy = (int)((key >> 9) & 63u), iz = (int)((key >> 15) & 63u);
                    double h = 0.03125 * Math.Pow(2.0, 5 - lvl);
                    double ox = c.DomainMinX + h * ix, oy = c.DomainMinY + h * iy, oz = c.DomainMinZ + h * iz;
                    int sc = Math.Min((int)sheets[i], K);
                    for (int sIdx = 0; sIdx < sc; sIdx++)
                    {
                        int b = i * K + sIdx;
                        double x = vpArr[b * 3], y = vpArr[b * 3 + 1], z = vpArr[b * 3 + 2];
                        double gx, gy, gz;
                        double f = T3Field(x, y, z, out gx, out gy, out gz);
                        double gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                        double geo = Math.Abs(f) / Math.Max(gl, 1e-30);
                        double envOut = Math.Max(Math.Max(ox - x, x - (ox + h)), Math.Max(Math.Max(oy - y, y - (oy + h)), Math.Max(oz - z, z - (oz + h))));
                        double envEx = Math.Max(0.0, envOut - em);
                        int valid = (ssArr[b] == 0u && geo <= em && envEx <= 0.0) ? 1 : 0;
                        cw.WriteLine(string.Format(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10:R},{11:R},{12:R},{13:R},{14:R},{15:R},{16:R},{17}",
                            i, lvl, ix, iy, iz, status[i], blocked[i], sc, sIdx, ssArr[b], x, y, z, vrArr[b], geo, envOut, envEx, valid));
                    }
                }
            }
        }

        private static double T3Field(double x, double y, double z, out double gx, out double gy, out double gz)
        {
            double ax = x - 0.2, ay = y - 0.2, az = z - 0.2;
            double bx = x - 0.8, by = y - 0.8, bz = z - 0.8;
            double la = Math.Sqrt(ax * ax + ay * ay + az * az);
            double lb = Math.Sqrt(bx * bx + by * by + bz * bz);
            double da = la - 0.38, db = lb - 0.38;
            if (da <= db) { gx = ax / la; gy = ay / la; gz = az / la; return da; }
            gx = bx / lb; gy = by / lb; gz = bz / lb; return db;
        }

        private void DumpCanonicalDiagnostics(CadcTestConfig c, CadcRunResult result)
        {
            string diagDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage10", "diagnostics");
            Directory.CreateDirectory(diagDir);
            var inv = CultureInfo.InvariantCulture;
            int D = c.FineDim;
            var eStatus = new uint[CSLOTS]; CEdgeStatus.GetData(eStatus);
            var eCount = new uint[CSLOTS]; CEdgeRootCount.GetData(eCount);
            var eT = new float[CSLOTS * 2]; CEdgeRootT.GetData(eT);
            int edgeRoots = 0;
            var sb = new StringBuilder();
            sb.Append("axis,sx,sy,sz,status,rootCount,t0,t1,rootKey0,rootKey1\n");
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sz = 0; sz <= D; sz++)
                for (int sy = 0; sy <= D; sy++)
                for (int sx = 0; sx <= D; sx++)
                {
                    int coordAlong = axis == 0 ? sx : (axis == 1 ? sy : sz);
                    if (coordAlong >= D) continue;
                    int slot = axis * CNODES + sx + sy * 65 + sz * 65 * 65;
                    uint st = eStatus[slot];
                    uint rc = eCount[slot];
                    if (rc == 0u && st == 0u) continue;
                    if (rc > 0u) edgeRoots += (int)rc;
                    uint rk0 = 0u, rk1 = 0u;
                    if (rc > 0u)
                    {
                        rk0 = (uint)(axis & 3) | (0u << 2) | ((uint)(c.LatticeLevel & 7) << 3)
                            | ((uint)(sx & 127) << 6) | ((uint)(sy & 127) << 13) | ((uint)(sz & 127) << 20);
                    }
                    if (rc > 1u)
                    {
                        rk1 = (uint)(axis & 3) | (1u << 2) | ((uint)(c.LatticeLevel & 7) << 3)
                            | ((uint)(sx & 127) << 6) | ((uint)(sy & 127) << 13) | ((uint)(sz & 127) << 20);
                    }
                    sb.AppendFormat(inv, "{0},{1},{2},{3},{4},{5},{6:R},{7:R},{8},{9}\n",
                        axis, sx, sy, sz, st, rc, eT[slot * 2], eT[slot * 2 + 1], rk0, rk1);
                }
            }
            File.WriteAllText(Path.Combine(diagDir, c.Name + "_canon_edges.csv"), sb.ToString(), new UTF8Encoding(false));
            result.CanonEdgeRoots = (uint)edgeRoots;

            var fKey = new uint[CSLOTS]; CFaceKey.GetData(fKey);
            var fStatus = new uint[CSLOTS]; CFaceStatus.GetData(fStatus);
            var fRC = new uint[CSLOTS]; CFaceRootCount.GetData(fRC);
            var fRoots = new uint[CSLOTS * 4]; CFaceRoots.GetData(fRoots);
            var fAC = new uint[CSLOTS]; CFaceArcCount.GetData(fAC);
            var fArcs = new uint[CSLOTS * 4]; CFaceArcRoots.GetData(fArcs);
            var fA = new uint[CSLOTS]; CFaceSideAKey.GetData(fA);
            var fB = new uint[CSLOTS]; CFaceSideBKey.GetData(fB);
            var fOwn = new uint[CSLOTS]; CFaceOwnerKey.GetData(fOwn);
            var fsb = new StringBuilder();
            fsb.Append("faceKey,axis,w,u,v,status,rootCount,r0,r1,r2,r3,arcCount,a0,b0,a1,b1,sideAKey,sideBKey,ownerKey,ownerLvl,coarseLvl,coarseW,coarseU,coarseV\n");
            for (int axis = 0; axis < 3; axis++)
            {
                int uAx = (axis + 1) % 3;
                int vAx = (axis + 2) % 3;
                for (int v = 0; v < D; v++)
                for (int u = 0; u < D; u++)
                for (int w = 0; w <= D; w++)
                {
                    int slot = axis * CNODES + w + u * 65 + v * 65 * 65;
                    uint st = fStatus[slot];
                    uint rc = fRC[slot];
                    uint ac = fAC[slot];
                    if (rc == 0u && ac == 0u && st == 0u) continue;
                    uint ka = fA[slot], kb = fB[slot], ko = fOwn[slot];
                    int ownerLvl = ko == 0xFFFFFFFFu ? -1 : (int)(ko & 7u);
                    int coarseLvl = -1, cw = -1, cu = -1, cv = -1;
                    uint ck = 0xFFFFFFFFu;
                    if (ka != 0xFFFFFFFFu && kb != 0xFFFFFFFFu)
                    {
                        int la = (int)(ka & 7u), lb = (int)(kb & 7u);
                        ck = (la < lb) ? ka : ((lb < la) ? kb : 0xFFFFFFFFu);
                    }
                    else if (ka != 0xFFFFFFFFu) ck = ka;
                    else if (kb != 0xFFFFFFFFu) ck = kb;
                    if (ck != 0xFFFFFFFFu)
                    {
                        int lvl = (int)(ck & 7u);
                        if (lvl < c.LatticeLevel)
                        {
                            // Which side was coarse? Use its face side to pick plane side.
                            int side = (ck == ka) ? 0 : 1;
                            int cx = (int)((ck >> 3) & 63u), cy = (int)((ck >> 9) & 63u), cz = (int)((ck >> 15) & 63u);
                            int wc = (axis == 0 ? cx : (axis == 1 ? cy : cz)) + side;
                            int ucu = (uAx == 0 ? cx : (uAx == 1 ? cy : cz));
                            int vcu = (vAx == 0 ? cx : (vAx == 1 ? cy : cz));
                            coarseLvl = lvl; cw = wc; cu = ucu; cv = vcu;
                        }
                    }
                    fsb.AppendFormat(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19},{20},{21},{22},{23}\n",
                        fKey[slot], axis, w, u, v, st, rc,
                        fRoots[slot * 4], fRoots[slot * 4 + 1], fRoots[slot * 4 + 2], fRoots[slot * 4 + 3],
                        ac, fArcs[slot * 4], fArcs[slot * 4 + 1], fArcs[slot * 4 + 2], fArcs[slot * 4 + 3],
                        ka, kb, ko, ownerLvl, coarseLvl, cw, cu, cv);
                }
            }
            File.WriteAllText(Path.Combine(diagDir, c.Name + "_canon_faces.csv"), fsb.ToString(), new UTF8Encoding(false));

            // Sheet-to-arc incidence evidence: match canonical arc root keys to accepted root polygons.
            var rootToProv = new Dictionary<uint, List<uint>>();
            if (result.AcceptedRootKeys != null && result.AcceptedIndices != null && result.AcceptedProv != null)
            {
                for (int t = 0; t < result.AcceptedTriangleCount; t++)
                {
                    uint rk = result.AcceptedRootKeys[t];
                    if (!rootToProv.TryGetValue(rk, out var lst)) { lst = new List<uint>(); rootToProv[rk] = lst; }
                    for (int j = 0; j < 3; j++)
                    {
                        int vi = result.AcceptedIndices[t * 3 + j];
                        uint pv = result.AcceptedProv[vi];
                        uint cell = pv & 0x00FFFFFFu;
                        uint sh = (pv >> 24) & 3u;
                        uint packed = cell | ((sh & 3u) << 24);
                        if (!lst.Contains(packed)) lst.Add(packed);
                    }
                }
            }
            var asb = new StringBuilder();
            asb.Append("faceKey,faceAxis,w,u,v,arcIndex,endpointIndex,rootKey,incidentCount,incidents\n");
            for (int axis = 0; axis < 3; axis++)
            for (int v = 0; v < D; v++)
            for (int u = 0; u < D; u++)
            for (int w = 0; w <= D; w++)
            {
                int slot = axis * CNODES + w + u * 65 + v * 65 * 65;
                uint ac = fAC[slot];
                if (ac == 0u) continue;
                for (int a = 0; a < (int)ac && a < 2; a++)
                {
                    for (int e = 0; e < 2; e++)
                    {
                        uint rk = fArcs[slot * 4 + a * 2 + e];
                        rootToProv.TryGetValue(rk, out var lst);
                        int cnt = lst == null ? 0 : lst.Count;
                        asb.AppendFormat(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},",
                            fKey[slot], axis, w, u, v, a, e, rk, cnt);
                        if (lst != null)
                        {
                            for (int k = 0; k < lst.Count; k++)
                            {
                                if (k > 0) asb.Append('|');
                                asb.AppendFormat(inv, "{0}", lst[k]);
                            }
                        }
                        asb.Append('\n');
                    }
                }
            }
            File.WriteAllText(Path.Combine(diagDir, c.Name + "_canon_arc_sheets.csv"), asb.ToString(), new UTF8Encoding(false));
        }

        private void DumpT3Diagnostics(CadcTestConfig c, CadcRunResult result)
        {
            int n = Math.Min(result.CellCountFinal, MAXC);
            if (n <= 0) return;
            string diagDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "TerrainDelivery", "MultiRegion", "ComponentDCProtoNext", "Stage1", "diagnostics");
            Directory.CreateDirectory(diagDir);
            var keysArr = new uint[n]; Keys.GetData(keysArr, 0, 0, n);
            var sheets = new uint[n]; CellSheets.GetData(sheets, 0, 0, n);
            var status = new uint[n]; CellStatus.GetData(status, 0, 0, n);
            var rootCount = new uint[n * 12]; RootCount.GetData(rootCount, 0, 0, n * 12);
            var edgeStatus = new uint[n * 12]; EdgeStatus.GetData(edgeStatus, 0, 0, n * 12);
            var rtArr = new float[n * 24]; RootT.GetData(rtArr, 0, 0, n * 24);
            var rsArr = new int[n * 24]; RootSheet.GetData(rsArr, 0, 0, n * 12 * 2);
            var ssArr = new uint[n * K]; SheetStatus.GetData(ssArr, 0, 0, n * K);
            var vpArr = new float[n * K * 3]; VertexPos.GetData(vpArr, 0, 0, n * K * 3);
            var vrArr = new float[n * K]; VertexRes.GetData(vrArr, 0, 0, n * K);
            var vnArr = new float[n * K * 3]; VertexNormal.GetData(vnArr, 0, 0, n * K * 3);
            var inv = CultureInfo.InvariantCulture;
            int[] eAx = {0,0,0,0,1,1,1,1,2,2,2,2};
            int[] eBx = {0,0,0,0,0,1,0,1,0,1,0,1};
            int[] eBy = {0,1,0,1,0,0,0,0,0,0,1,1};
            int[] eBz = {0,0,1,1,0,0,1,1,0,0,0,0};
            var rootRows = new List<string>();
            using (var cw = new StreamWriter(Path.Combine(diagDir, "T3_cells.csv"), false))
            {
                cw.WriteLine("cell,lvl,ix,iy,iz,cellStatus,sheetCount,sheet,sheetStatus,x,y,z,rrms,raxx,geoDist,ox,oy,oz,h");
                for (int i = 0; i < n; i++)
                {
                    if (sheets[i] == 0) continue;
                    uint key = keysArr[i];
                    int lvl = (int)(key & 7u);
                    int ix = (int)((key >> 3) & 63u), iy = (int)((key >> 9) & 63u), iz = (int)((key >> 15) & 63u);
                    double h = 0.03125 * (1 << (5 - lvl));
                    double ox = c.DomainMinX + h * ix, oy = c.DomainMinY + h * iy, oz = c.DomainMinZ + h * iz;
                    int sc = Math.Min((int)sheets[i], K);
                    double maxAbsDot = 0.0;
                    for (int sIdx = 0; sIdx < sc; sIdx++)
                    {
                        int b = i * K + sIdx;
                        double x = vpArr[b * 3], y = vpArr[b * 3 + 1], z = vpArr[b * 3 + 2];
                        double gx, gy, gz;
                        double f = T3Field(x, y, z, out gx, out gy, out gz);
                        double gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                        double geo = Math.Abs(f) / Math.Max(gl, 1e-12);
                        for (int e = 0; e < 12; e++)
                        {
                            if (edgeStatus[i * 12 + e] != 1u) continue;
                            int rc = (int)rootCount[i * 12 + e];
                            for (int o = 0; o < rc && o < 2; o++)
                            {
                                if (rsArr[i * 24 + e * 2 + o] != sIdx) continue;
                                double t = rtArr[i * 24 + e * 2 + o];
                                double hh = h;
                                double px = ox + (eBx[e] != 0 ? hh : 0.0), py = oy + (eBy[e] != 0 ? hh : 0.0), pz = oz + (eBz[e] != 0 ? hh : 0.0);
                                if (eAx[e] == 0) px += t * hh; else if (eAx[e] == 1) py += t * hh; else pz += t * hh;
                                double rgx, rgy, rgz;
                                T3Field(px, py, pz, out rgx, out rgy, out rgz);
                                double rgl = Math.Sqrt(rgx * rgx + rgy * rgy + rgz * rgz);
                                if (rgl > 1e-12)
                                {
                                    double d = Math.Abs((rgx * (x - px) + rgy * (y - py) + rgz * (z - pz)) / rgl);
                                    if (d > maxAbsDot) maxAbsDot = d;
                                }
                            }
                        }
                        cw.WriteLine(string.Format(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9:R},{10:R},{11:R},{12:R},{13:R},{14:R},{15:R},{16:R},{17:R},{18:R}",
                            i, lvl, ix, iy, iz, status[i], sc, sIdx, ssArr[b], x, y, z, vrArr[b], maxAbsDot, geo, ox, oy, oz, h));
                    }
                    if (status[i] != 0u)
                    {
                        for (int e = 0; e < 12; e++)
                        {
                            if (edgeStatus[i * 12 + e] != 1u) continue;
                            int rc = (int)rootCount[i * 12 + e];
                            for (int o = 0; o < rc && o < 2; o++)
                            {
                                double t = rtArr[i * 24 + e * 2 + o];
                                double h2 = 0.03125 * (1 << (5 - ((int)(keysArr[i] & 7u))));
                                double ox2 = c.DomainMinX + h2 * ((int)((keysArr[i] >> 3) & 63u));
                                double oy2 = c.DomainMinY + h2 * ((int)((keysArr[i] >> 9) & 63u));
                                double oz2 = c.DomainMinZ + h2 * ((int)((keysArr[i] >> 15) & 63u));
                                double px = ox2 + (eBx[e] != 0 ? h2 : 0.0), py = oy2 + (eBy[e] != 0 ? h2 : 0.0), pz = oz2 + (eBz[e] != 0 ? h2 : 0.0);
                                if (eAx[e] == 0) px += t * h2; else if (eAx[e] == 1) py += t * h2; else pz += t * h2;
                                double gx, gy, gz;
                                double f = T3Field(px, py, pz, out gx, out gy, out gz);
                                rootRows.Add(string.Format(inv, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9:R},{10:R},{11:R},{12:R},{13:R},{14:R},{15:R},{16:R}",
                                    i, (int)(keysArr[i] & 7u), (int)((keysArr[i] >> 3) & 63u), (int)((keysArr[i] >> 9) & 63u), (int)((keysArr[i] >> 15) & 63u),
                                    status[i], rsArr[i * 24 + e * 2 + o], e, o, t, px, py, pz, gx, gy, gz, f));
                            }
                        }
                    }
                }
            }
            File.WriteAllLines(Path.Combine(diagDir, "T3_roots.csv"),
                new[] { "cell,lvl,ix,iy,iz,cellStatus,rootSheet,e,ord,t,px,py,pz,gx,gy,gz,f" }.Concat(rootRows));
        }

        private static long BufferMemoryBytesTotal()
        {
            // GPU buffer allocation estimate in bytes (all runner ComputeBuffers).
            long n = 0;
            n += 32 + 128 + 5 * MAXC + MAXC * 8 + MAXC * 24 + MAXC * 12 + MAXC * 12 + MAXC * 6
               + 2 * MAXC * 12 + MAXC + MAXC * 24 + MAXC * 4 + 2 * MAXC * 4 * 3 + MAXC * 4 + MAX_FINE
               + MAXC * 24 + MAXC * 48 * 3 + MAXC * 48 + MAXC * 4 + ACCEPT_MAXV * 3 + ACCEPT_MAXT * 3
               + ACCEPT_MAXV + ACCEPT_MAXT + CNODES + 2 * CSLOTS + CSLOTS * 2 + 2 * CSLOTS + 2 * CSLOTS * 4
               + 2 * CSLOTS + 4 * CSLOTS + MAXC * 24 * 4 + 5
               + MAXC * K + MAXC * 48 * 3 + (1 << 21);
            return n * 4;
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
            SlotMap.Dispose(); AcceptedPos.Dispose(); AcceptedIdx.Dispose(); AcceptedProv.Dispose(); AcceptedRoot.Dispose();
            FineField.Dispose(); CEdgeStatus.Dispose(); CEdgeRootCount.Dispose(); CEdgeRootT.Dispose();
            CFaceKey.Dispose(); CFaceStatus.Dispose(); CFaceRootCount.Dispose(); CFaceRoots.Dispose();
            CFaceArcCount.Dispose(); CFaceArcRoots.Dispose(); CFaceSideAKey.Dispose(); CFaceSideBKey.Dispose(); CFaceOwnerKey.Dispose(); PreCoarseSheet.Dispose(); DrawArgs.Dispose();
            EdgeHead.Dispose(); EdgeNext.Dispose(); KeyMap.Dispose();
        }
    }
}
