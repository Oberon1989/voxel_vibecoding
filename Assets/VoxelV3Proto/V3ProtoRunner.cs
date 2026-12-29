#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace VoxelV3Proto
{
    // Isolated GPU prototype case description. Config is test input only.
    public sealed class V3ProtoCase
    {
        public string Label = "";
        public uint[] Config = new uint[64];
        public int FieldMode;
        public Vector4 P0;
        public Vector4 P1;
    }

    public sealed class V3ProtoReport
    {
        public string Label;
        public uint[] Counters;
        public uint[] Hashes;
        public double TotalMs;
        public double[] PassMs;
        public string[] PassNames;
        public uint[] TriList;
        public int TriCount;
        public int Components;
        public int Euler;
        public bool Deterministic;
        public string DeterminismDetail = "";
        public int RefinePasses;
        public int RefineMinLevel = -1;
        public int RefineMaxLevel = -1;
        public string RefineDetail = "";

        public uint C(int i) { return Counters != null && i < Counters.Length ? Counters[i] : 0u; }

        public string ToLog()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[V3Proto] === {Label} ===");
            sb.AppendLine($"[V3Proto] cells={C(0)} oneCells={C(1)} faces={C(2)} crossEdges={C(3)} crossings={C(4)} " +
                          $"k2={C(5)} k4={C(6)} k6={C(7)} k8={C(8)}");
            sb.AppendLine($"[V3Proto] faceUnsup={C(9)} faceUncert={C(10)} faceLoops={C(11)} " +
                          $"compVerts={C(12)} arcVerts={C(13)} polys={C(14)} tris={C(15)}");
            sb.AppendLine($"[V3Proto] ring3={C(16)} ring4={C(17)} badRing={C(18)} cyc2={C(19)} cyc3p={C(20)} badDegree={C(21)}");
            sb.AppendLine($"[V3Proto] boundaryEdges={C(22)} nonManifoldEdges={C(23)} sameDirEdges={C(24)} meshEdges={C(25)}");
            sb.AppendLine($"[V3Proto] dupPolys={C(26)} dupTris={C(27)} repeatPolyVerts={C(28)} invalidIdx={C(29)} invalidRefs={C(30)}");
            sb.AppendLine($"[V3Proto] degenTris={C(31)} foldedPolys={C(32)} coincidentArcs={C(33)} overflow={C(34)} missing={C(35)}");
            sb.AppendLine($"[V3Proto] linkCyclesOld={C(37)} linkTris={C(38)} halfEdges={C(39)} distinctVerts={C(40)} " +
                          $"linkBadNext={C(41)} arcBadEndpoint={C(42)} linkBadDegree={C(46)} linkDisconnected={C(47)} rejected={C(48)} boundGap={C(49)}");
            sb.AppendLine($"[V3Proto] hashes={Hashes[0]:X8},{Hashes[1]:X8},{Hashes[2]:X8},{Hashes[3]:X8},{Hashes[4]:X8} " +
                          $"deterministic={Deterministic} {DeterminismDetail}");
            double cnt = Math.Max(1u, C(40));
            double maxD = C(50) / 4096.0;
            double meanD = C(51) / 1024.0 / cnt;
            double rmsD = Math.Sqrt(C(52) / 256.0 / cnt);
            sb.AppendLine($"[V3Proto] geom maxDist={maxD:F4} rmsDist={rmsD:F4} meanDist={meanD:F4} degenArea={C(53) / 1e6:F6} tinyTris={C(54)} selfIntersect={C(55)} normalOut={C(56)} normalIn={C(57)} certReq={C(58)} certUnres={C(59)} certHeur={C(60)}");
            double rawMaxD = C(61) / 4096.0;
            double rawMeanD = C(62) / 1024.0 / cnt;
            double rawRmsD = Math.Sqrt(C(63) / 256.0 / cnt);
            double qefCnt = Math.Max(1u, C(69));
            double qefMean = C(67) / 1024.0 / qefCnt;
            double qefRms = Math.Sqrt(C(68) / 1048576.0 / qefCnt);
            double minArea = C(64) == 0xFFFFFFFFu ? 0.0 : C(64) / 1e6;
            sb.AppendLine($"[V3Proto] geom2 rawMaxDist={rawMaxD:F4} rawRmsDist={rawRmsD:F4} rawMeanDist={rawMeanD:F4} minTriArea={minArea:F8} maxEdge={C(65) / 1024.0:F4} qefResMax={C(66) / 1024.0:F6} qefResMean={qefMean:F6} qefResRms={qefRms:F6} qefComp={C(69)} qefRankDef={C(70)} qefIllCond={C(71)} qefBadNormal={C(72)} qefClamped={C(73)} qefFallback={C(74)} normInvalid={C(75)} qefProj={C(76)} qefProjFail={C(77)} arcProj={C(78)} arcProjFail={C(79)} qefCentroid={C(88)}");
            double triCnt = Math.Max(1u, C(83));
            double triMaxD = C(80) / 4096.0;
            double triMeanD = C(81) / 1024.0 / triCnt;
            double triRmsD = Math.Sqrt(C(82) / 256.0 / triCnt);
            double rawTriCnt = Math.Max(1u, C(87));
            double rawTriMaxD = C(84) / 4096.0;
            double rawTriMeanD = C(85) / 1024.0 / rawTriCnt;
            double rawTriRmsD = Math.Sqrt(C(86) / 256.0 / rawTriCnt);
            sb.AppendLine($"[V3Proto] geom3 triMaxDist={triMaxD:F4} triRmsDist={triRmsD:F4} triMeanDist={triMeanD:F4} rawTriMaxDist={rawTriMaxD:F4} rawTriRmsDist={rawTriRmsD:F4} rawTriMeanDist={rawTriMeanD:F4} triSamples={C(83)}");
            if (RefinePasses > 0)
                sb.AppendLine($"[V3Proto] refine passes={RefinePasses} minLevel={RefineMinLevel} maxLevel={RefineMaxLevel} {RefineDetail}");
            sb.AppendLine($"[V3Proto] euler={Euler} components={Components} totalMs={TotalMs:F2}");
            if (PassNames != null)
            {
                var sb2 = new StringBuilder("[V3Proto] passMs:");
                for (int i = 0; i < PassNames.Length; i++)
                    sb2.Append($" {PassNames[i]}={PassMs[i]:F3}");
                sb.AppendLine(sb2.ToString());
            }
            return sb.ToString();
        }
    }

    public sealed class V3ProtoSession : IDisposable
    {
        public const string ShaderPath = "Assets/VoxelV3Proto/Shaders/V3Proto.compute";

        const int MaxC = 512;
        const int Nec = 2160;
        const int SFaces = 262144;
        const int VtxCap = 1064960;
        const int HeCap = 38448;
        const int CompactHalfCap = 40000;
        const int CompactTriCap = 20000;

        readonly ComputeShader _shader;
        readonly Dictionary<string, ComputeBuffer> _buffers = new Dictionary<string, ComputeBuffer>();
        readonly uint[] _one = new uint[1];
        readonly uint[] _counterRead = new uint[128];
        readonly uint[] _hashRead = new uint[8];
        readonly uint[] _triRead = new uint[CompactTriCap * 4];

        static readonly Dictionary<string, string[]> KernelBuffers = new Dictionary<string, string[]>
        {
            { "CSResetA", new[] { "V3Counters", "V3Hashes", "V3FaceStatus", "V3Geom" } },
            { "CSResetB", new[] { "V3CellEdges", "V3CellFaces", "V3CellComp", "V3PolyLen", "V3TriCnt", "V3Cert" } },
            { "CSCertify", new[] { "V3CellsRead", "V3Signs", "V3Counters", "V3Cert" } },
            { "CSResetC", new[] { "V3HalfValid", "V3Visited", "V3Next", "V3Used" } },
            { "CSBuildCells", new[] { "V3Cfg", "V3Cells", "V3Counters" } },
            { "CSBuildSigns", new[] { "V3Signs" } },
            { "CSBuildEdges", new[] { "V3CellsRead", "V3Signs", "V3Edge", "V3Counters" } },
            { "CSBuildCellLists", new[] { "V3EdgeRead", "V3CellsRead", "V3CellEdges", "V3CellFaces", "V3Counters" } },
            { "CSBuildFaces", new[] { "V3EdgeRead", "V3CellsRead", "V3Signs", "V3FaceStatus", "V3FaceCross", "V3FaceArc", "V3Counters" } },
            { "CSBuildAdjacency", new[] { "V3EdgeRead", "V3CellsRead", "V3CellEdges", "V3CellFaces", "V3FaceStatus", "V3FaceCross", "V3FaceArc", "V3CrossK", "V3Adj", "V3Counters" } },
            { "CSBuildCycles", new[] { "V3CellsRead", "V3Cyc", "V3Rank", "V3CrossK", "V3Adj", "V3CellComp", "V3CellEdges", "V3Counters" } },
            { "CSCrossGeom", new[] { "V3EdgeRead", "V3CrossP", "V3CrossN", "V3Counters" } },
            { "CSBuildCompVerts", new[] { "V3EdgeRead", "V3CellsRead", "V3Verts", "V3CellComp", "V3CellEdges", "V3CrossP", "V3CrossN", "V3Qef", "V3Counters" } },
            { "CSBuildArcVerts", new[] { "V3EdgeRead", "V3CellsRead", "V3Verts", "V3CellEdges", "V3CellComp", "V3FaceStatus", "V3FaceArc", "V3FaceCross", "V3Counters" } },
            { "CSBuildPolyRing", new[] { "V3EdgeRead", "V3CellsRead", "V3CellEdges", "V3CellComp", "V3PolyVerts", "V3PolyFaces", "V3PolyLen", "V3Counters" } },
            { "CSBuildPolyArc", new[] { "V3PolyVerts", "V3PolyFaces", "V3PolyLen", "V3FaceStatus", "V3FaceCross", "V3FaceArc", "V3Counters" } },
            { "CSBuildPolyTris", new[] { "V3PolyVerts", "V3PolyLen", "V3Verts", "V3Tris", "V3TriCnt", "V3Counters" } },
            { "CSHashA", new[] { "V3EdgeRead", "V3Cells", "V3FaceStatus", "V3FaceCross", "V3FaceArc", "V3Hashes" } },
            { "CSHashB", new[] { "V3CellComp", "V3FaceStatus", "V3Verts", "V3PolyVerts", "V3PolyLen", "V3Tris", "V3TriCnt", "V3Hashes" } },
            { "CSValPolys", new[] { "V3PolyVerts", "V3PolyLen", "V3Verts", "V3Tris", "V3TriCnt", "V3FaceStatus", "V3CellComp", "V3Counters" } },
            { "CSValFaces", new[] { "V3FaceStatus", "V3FaceArc", "V3FaceCross", "V3CellEdges", "V3CellComp", "V3Counters" } },
            { "CSValHalfEdges", new[] { "V3Tris", "V3TriCnt", "V3HalfU", "V3HalfV", "V3HalfValid", "V3HalfList", "V3Counters", "V3Used" } },
            { "CSValClassifyEdges", new[] { "V3HalfList", "V3Counters" } },
            { "CSValTriList", new[] { "V3Tris", "V3TriCnt", "V3TriList", "V3Counters", "V3Used" } },
            { "CSValDupTris", new[] { "V3TriList", "V3Counters" } },
            { "CSValLinkNext", new[] { "V3TriList", "V3Next", "V3Counters" } },
            { "CSValLinkCycles", new[] { "V3Next", "V3Counters" } },
            { "CSValLinkDegree", new[] { "V3TriList", "V3Counters" } },
            { "CSValLinkWalk", new[] { "V3TriList", "V3Counters" } },
            { "CSValUsedCount", new[] { "V3Used", "V3Verts", "V3Counters" } },
        };

        public V3ProtoSession()
        {
            _shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            if (_shader == null) throw new InvalidOperationException("V3 prototype shader not found: " + ShaderPath);

            Add("V3Cfg", new ComputeBuffer(64, 4));
            Add("V3Cells", new ComputeBuffer(MaxC * 4, 4));
            Add("V3Signs", new ComputeBuffer(729, 4));
            Add("V3Edge", new ComputeBuffer(Nec * 12, 4));
            Add("V3FaceStatus", new ComputeBuffer(SFaces, 4));
            Add("V3FaceCross", new ComputeBuffer(SFaces * 8, 4));
            Add("V3FaceArc", new ComputeBuffer(SFaces * 8, 4));
            Add("V3CellEdges", new ComputeBuffer(MaxC * 49, 4));
            Add("V3CellFaces", new ComputeBuffer(MaxC * 25, 4));
            Add("V3CellComp", new ComputeBuffer(MaxC * 81, 4));
            Add("V3Verts", new ComputeBuffer(VtxCap, 16));
            Add("V3PolyVerts", new ComputeBuffer(Nec * 8, 4));
            Add("V3PolyLen", new ComputeBuffer(Nec, 4));
            Add("V3PolyFaces", new ComputeBuffer(Nec * 4, 4));
            Add("V3Tris", new ComputeBuffer(Nec * 18, 4));
            Add("V3TriCnt", new ComputeBuffer(Nec, 4));
            Add("V3Counters", new ComputeBuffer(128, 4));
            Add("V3CrossP", new ComputeBuffer(Nec, 16));
            Add("V3CrossN", new ComputeBuffer(Nec, 16));
            Add("V3Qef", new ComputeBuffer(MaxC * 32 * 32, 4));
            Add("V3Hashes", new ComputeBuffer(8, 4));
            Add("V3Geom", new ComputeBuffer(8, 4));
            Add("V3Cert", new ComputeBuffer(MaxC * 4, 4));
            Add("V3HalfU", new ComputeBuffer(HeCap, 4));
            Add("V3HalfV", new ComputeBuffer(HeCap, 4));
            Add("V3HalfValid", new ComputeBuffer(HeCap, 4));
            Add("V3HalfList", new ComputeBuffer(CompactHalfCap * 4, 4));
            Add("V3TriList", new ComputeBuffer(CompactTriCap * 4, 4));
            Add("V3Next", new ComputeBuffer(HeCap, 4));
            Add("V3Visited", new ComputeBuffer(HeCap, 4));
            Add("V3Used", new ComputeBuffer(VtxCap, 4));
            Add("V3Adj", new ComputeBuffer(MaxC * 48 * 4, 4));
            Add("V3CrossK", new ComputeBuffer(MaxC * 48, 4));
            Add("V3Rank", new ComputeBuffer(MaxC * 48, 4));
            Add("V3Cyc", new ComputeBuffer(MaxC * 48, 4));
        }

        void Add(string name, ComputeBuffer b)
        {
            _buffers[name] = b;
        }

        void Bind(string kernelName, int k)
        {
            if (!KernelBuffers.TryGetValue(kernelName, out var names))
                throw new InvalidOperationException("No binding list for kernel " + kernelName);
            foreach (var n in names)
            {
                string key = n == "V3CellsRead" ? "V3Cells" : (n == "V3EdgeRead" ? "V3Edge" : n);
                if (!_buffers.TryGetValue(key, out var b))
                    throw new InvalidOperationException("Missing buffer " + n);
                _shader.SetBuffer(k, n, b);
            }
        }

        void Dispatch(string kernelName, int groups, double[] ms, string[] names, int idx)
        {
            int k = _shader.FindKernel(kernelName);
            Bind(kernelName, k);
            var sw = Stopwatch.StartNew();
            _shader.Dispatch(k, groups, 1, 1);
            _buffers["V3Counters"].GetData(_one, 0, 0, 1); // force completion (test mode)
            sw.Stop();
            if (ms != null) { ms[idx] = sw.Elapsed.TotalMilliseconds; names[idx] = kernelName; }
        }

        public V3ProtoReport Run(V3ProtoCase c, bool timing)
        {
            _buffers["V3Cfg"].SetData(c.Config);
            _shader.SetInt("V3FieldMode", c.FieldMode);
            _shader.SetVector("V3P0", c.P0);
            _shader.SetVector("V3P1", c.P1);

            var names = new[] { "resetA", "resetB", "resetC", "cells", "signs", "edges", "cellLists", "faces",
                                "adjacency", "cycles", "compVerts", "arcVerts", "polyRing", "polyArc", "polyTris",
                                "hashA", "hashB", "valPolys", "valFaces", "valHalf", "valClassify", "valTriList",
                                "valDupTris", "valLinkNext", "valLinkCycles", "valUsed", "valLinkDegree", "valLinkWalk", "certify", "crossGeom" };
            var ms = new double[names.Length];
            var swAll = Stopwatch.StartNew();

            Dispatch("CSResetA", 1, ms, names, 0);
            Dispatch("CSResetB", 1, ms, names, 1);
            Dispatch("CSResetC", 1, ms, names, 2);
            Dispatch("CSBuildCells", 1, ms, names, 3);
            Dispatch("CSBuildSigns", 12, ms, names, 4);
            Dispatch("CSBuildEdges", 34, ms, names, 5);
            Dispatch("CSBuildCellLists", 8, ms, names, 6);
            Dispatch("CSBuildFaces", 4096, ms, names, 7);
            Dispatch("CSCertify", 8, ms, names, 28);
            Dispatch("CSCrossGeom", 34, ms, names, 29);
            Dispatch("CSBuildAdjacency", 8, ms, names, 8);
            Dispatch("CSBuildCycles", 8, ms, names, 9);
            Dispatch("CSBuildCompVerts", 8, ms, names, 10);
            Dispatch("CSBuildArcVerts", 4096, ms, names, 11);
            Dispatch("CSBuildPolyRing", 34, ms, names, 12);
            Dispatch("CSBuildPolyArc", 34, ms, names, 13);
            Dispatch("CSBuildPolyTris", 34, ms, names, 14);
            Dispatch("CSHashA", 1, ms, names, 15);
            Dispatch("CSHashB", 1, ms, names, 16);
            Dispatch("CSValPolys", 34, ms, names, 17);
            Dispatch("CSValFaces", 4096, ms, names, 18);
            Dispatch("CSValHalfEdges", 34, ms, names, 19);
            Dispatch("CSValClassifyEdges", 1250, ms, names, 20);
            Dispatch("CSValTriList", 34, ms, names, 21);
            Dispatch("CSValDupTris", 625, ms, names, 22);
            Dispatch("CSValLinkNext", 1202, ms, names, 23);
            Dispatch("CSValLinkCycles", 1202, ms, names, 24);
            Dispatch("CSValUsedCount", 256, ms, names, 25);
            Dispatch("CSValLinkDegree", 1875, ms, names, 26);
            Dispatch("CSValLinkWalk", 1875, ms, names, 27);

            swAll.Stop();

            _buffers["V3Counters"].GetData(_counterRead);
            _buffers["V3Hashes"].GetData(_hashRead);
            _buffers["V3TriList"].GetData(_triRead);

            var report = new V3ProtoReport
            {
                Label = c.Label,
                Counters = (uint[])_counterRead.Clone(),
                Hashes = (uint[])_hashRead.Clone(),
                TotalMs = swAll.Elapsed.TotalMilliseconds,
                PassMs = ms,
                PassNames = names,
                TriList = (uint[])_triRead.Clone(),
                TriCount = (int)_counterRead[38],
            };
            ComputeCpuDiagnostics(report);
            return report;
        }

        // Automatic refinement loop. Consumes canonical refinement requests emitted by
        // CSCertify, splits each requested canonical cell into 8 children by increasing
        // the root block split depth, rebuilds all topology on the GPU with the same Feff,
        // and repeats until certification accepts or a level/pass limit is reached.
        // Supports levels L=2 (size 4), L=1 (size 2), and L=0 (size 1).
        public V3ProtoReport RunAdaptive(V3ProtoCase seed, int maxPasses, bool timing,
            out int passes, out int minLevel, out int maxLevel, out int maxRequests, out bool limitHit)
        {
            if ((seed.Config[0] & 0x80000000u) == 0u)
                throw new InvalidOperationException("RunAdaptive requires multilevel config marker");
            var cfg = (uint[])seed.Config.Clone();
            var cur = new V3ProtoCase { Label = seed.Label, Config = cfg, FieldMode = seed.FieldMode, P0 = seed.P0, P1 = seed.P1 };
            var certBuf = new uint[MaxC * 4];
            var cellBuf = new uint[MaxC * 4];
            V3ProtoReport last = null;
            passes = 0; minLevel = 99; maxLevel = -1; maxRequests = 0; limitHit = false;
            for (int pass = 0; pass < maxPasses; pass++)
            {
                cur.Config = cfg;
                last = Run(cur, timing);
                passes++;
                _buffers["V3Cert"].GetData(certBuf);
                _buffers["V3Cells"].GetData(cellBuf);
                for (int ci = 0; ci < MaxC; ci++)
                {
                    if (cellBuf[ci * 4 + 3] == 0xFFFFFFFFu) continue;
                    int lev = (int)cellBuf[ci * 4 + 3];
                    if (lev < minLevel) minLevel = lev;
                    if (lev > maxLevel) maxLevel = lev;
                }
                int req = 0;
                int[] need = new int[8];
                for (int ci = 0; ci < MaxC; ci++)
                {
                    if (certBuf[ci * 4 + 0] == 0u) continue;
                    req++;
                    uint key = certBuf[ci * 4 + 1];
                    int cx = (int)(key & 0xFFu);
                    int cy = (int)((key >> 8) & 0xFFu);
                    int cz = (int)((key >> 16) & 0xFFu);
                    int lev = (int)certBuf[ci * 4 + 2];
                    int reqLev = (int)certBuf[ci * 4 + 3];
                    if (lev < minLevel) minLevel = lev;
                    if (lev > maxLevel) maxLevel = lev;
                    if (lev > 0)
                    {
                        int root = (cx / 4) * 4 + (cy / 4) * 2 + (cz / 4);
                        int needed = 2 - reqLev;
                        if (needed > 2) needed = 2;
                        if (needed < 1) needed = 1;
                        if (needed > need[root]) need[root] = needed;
                    }
                }
                if (req > maxRequests) maxRequests = req;
                // Validation gate is re-evaluated on the GPU output of every pass.
                float hMax = 1f;
                if (maxLevel >= 0) hMax = 1f;
                // Find the largest cell size present in this pass.
                int passMaxL = -1;
                for (int ci = 0; ci < MaxC; ci++)
                {
                    if (cellBuf[ci * 4 + 3] == 0xFFFFFFFFu) continue;
                    int lev = (int)cellBuf[ci * 4 + 3];
                    if (lev > passMaxL) passMaxL = lev;
                }
                if (passMaxL >= 0) hMax = (float)(1 << passMaxL);
                double minArea = last.C(64) == 0xFFFFFFFFu ? 0.0 : last.C(64) / 1e6;
                double vertD = last.C(50) / 4096.0;
                double triD = last.C(80) / 4096.0;
                bool geomBad = last.C(31) != 0u || last.C(32) != 0u || last.C(55) != 0u
                    || last.C(57) != 0u || last.C(75) != 0u
                    || minArea <= 1e-8 * hMax * hMax
                    || vertD > 0.01 * hMax || triD > 0.25 * hMax;
                if (req == 0 && !geomBad) break;
                bool changed = false;
                for (int r = 0; r < 8; r++)
                {
                    int curDepth = (int)(cfg[r] & 3u);
                    int target = Math.Min(2, need[r]);
                    if (req == 0 && geomBad && curDepth < 2) target = curDepth + 1;
                    if (target > curDepth)
                    {
                        cfg[r] = (cfg[r] & 0x80000000u) | (uint)target;
                        changed = true;
                    }
                }
                if (!changed)
                {
                    // Requests/geometric defects remain at the finest level (L=0).
                    limitHit = true;
                    break;
                }
            }
            last.RefinePasses = passes;
            last.RefineMinLevel = minLevel;
            last.RefineMaxLevel = maxLevel;
            last.RefineDetail = $"maxRequests={maxRequests} limitHit={limitHit}";
            return last;
        }

        void ComputeCpuDiagnostics(V3ProtoReport r)
        {
            int n = Math.Min(r.TriCount, CompactTriCap);
            var parent = new Dictionary<int, int>();
            int Find(int x)
            {
                if (!parent.TryGetValue(x, out int p)) { parent[x] = x; return x; }
                if (p == x) return x;
                int root = Find(p);
                parent[x] = root;
                return root;
            }
            for (int t = 0; t < n; t++)
            {
                int a = (int)r.TriList[t * 4 + 0];
                int b = (int)r.TriList[t * 4 + 1];
                int c = (int)r.TriList[t * 4 + 2];
                int ra = Find(a), rb = Find(b), rc = Find(c);
                if (rb != ra) parent[rb] = ra;
                if (rc != ra) parent[rc] = ra;
            }
            var roots = new HashSet<int>();
            var keys = new List<int>(parent.Keys);
            foreach (var key in keys) roots.Add(Find(key));
            r.Components = roots.Count;
            r.Euler = (int)r.Counters[40] - (int)r.Counters[25] + n;
        }

        // Test-mode diagnostic readback of GPU records. No topology is generated on CPU.
        public int[] CellLevelCounts()
        {
            var cells = new uint[MaxC * 4];
            _buffers["V3Cells"].GetData(cells);
            var counts = new int[3];
            for (int ci = 0; ci < MaxC; ci++)
            {
                if (cells[ci * 4 + 3] == 0xFFFFFFFFu) continue;
                int lev = (int)cells[ci * 4 + 3];
                if (lev >= 0 && lev < 3) counts[lev]++;
            }
            return counts;
        }

        public string Diagnostics(V3ProtoCase c, int maxPolyDump, int maxIssueDump)
        {
            var r = Run(c, false);
            var sb = new StringBuilder();
            sb.Append(r.ToLog());

            var cells = new uint[MaxC * 4];
            var edge = new uint[Nec * 12];
            var cellEdges = new uint[MaxC * 49];
            var cellComp = new uint[MaxC * 81];
            var faceSt = new uint[SFaces];
            var faceCr = new uint[SFaces * 8];
            var faceAr = new uint[SFaces * 8];
            var polyVerts = new uint[Nec * 8];
            var polyLen = new uint[Nec];
            var polyFaces = new uint[Nec * 4];
            var tris = new uint[Nec * 18];
            var triCnt = new uint[Nec];
            _buffers["V3Cells"].GetData(cells);
            _buffers["V3Edge"].GetData(edge);
            _buffers["V3CellEdges"].GetData(cellEdges);
            _buffers["V3CellComp"].GetData(cellComp);
            _buffers["V3FaceStatus"].GetData(faceSt);
            _buffers["V3FaceCross"].GetData(faceCr);
            _buffers["V3FaceArc"].GetData(faceAr);
            _buffers["V3PolyVerts"].GetData(polyVerts);
            _buffers["V3PolyLen"].GetData(polyLen);
            _buffers["V3PolyFaces"].GetData(polyFaces);
            _buffers["V3Tris"].GetData(tris);
            _buffers["V3TriCnt"].GetData(triCnt);

            sb.AppendLine("[V3Diag] CELLS:");
            for (int ci = 0; ci < MaxC; ci++)
            {
                if (cells[ci * 4 + 3] == 0xFFFFFFFFu) continue;
                uint ec = cellEdges[ci * 49 + 48];
                uint cc = cellComp[ci * 81 + 80];
                sb.Append($"  cell {ci}: xyz=({cells[ci*4]},{cells[ci*4+1]},{cells[ci*4+2]}) L={cells[ci*4+3]} comps={cc} edges=");
                for (uint e = 0; e < ec; e++) sb.Append($"{cellEdges[ci*49+e]}:r{cellComp[ci*81+e]} ");
                sb.AppendLine();
            }
            sb.AppendLine("[V3Diag] ACTIVE EDGES (is1):");
            for (int e = 0; e < Nec; e++)
            {
                if (edge[e * 12 + 0] != 1u) continue;
                sb.AppendLine($"  E{e}: axis={edge[e*12+2]} s=({edge[e*12+3]},{edge[e*12+4]},{edge[e*12+5]}) len={edge[e*12+6]} cnt={edge[e*12+7]} cells=({edge[e*12+8]},{edge[e*12+9]},{edge[e*12+10]},{edge[e*12+11]}) flags=0x{edge[e*12+1]:X} crossing={(edge[e*12+1]&2)!=0} startPlus={(edge[e*12+1]&4)!=0}");
            }
            sb.AppendLine("[V3Diag] NONZERO FACES:");
            for (int f = 0; f < SFaces; f++)
            {
                uint st = faceSt[f] & 0xFu;
                if (st == 0u) continue;
                int i = f / 512, j = f % 512;
                uint k = (faceSt[f] >> 8) & 0xFFu;
                sb.Append($"  F{f} cells=({i},{j}) st={st} k={k} cross=");
                for (uint t = 0; t < k; t++) sb.Append($"{faceCr[f*8+t]} ");
                sb.Append(" arcs=");
                for (uint t = 0; t < k / 2; t++) sb.Append($"({faceAr[f*8+t*2]},{faceAr[f*8+t*2+1]}) ");
                sb.AppendLine();
            }
            sb.AppendLine("[V3Diag] POLYGONS:");
            int shown = 0;
            for (int e = 0; e < Nec; e++)
            {
                uint vn = polyLen[e];
                if (vn == 0u) continue;
                if (shown < maxPolyDump)
                {
                    sb.Append($"  P{e}: len={vn} faces=");
                    for (uint fi = 0; fi < polyLen[e] / 2; fi++) sb.Append($"{polyFaces[e*4+fi]} ");
                    sb.Append(" verts=");
                    for (uint vi = 0; vi < vn; vi++)
                    {
                        uint vid = polyVerts[e * 8 + vi];
                        if (vid < 16384u) sb.Append($"C{vid/32}:{vid%32} ");
                        else { uint t = vid - 16384u; sb.Append($"A{t/4}:{t%4} (F{t/4}) "); }
                    }
                    sb.Append($"triN={triCnt[e]} tris=");
                    for (uint ti = 0; ti < triCnt[e]; ti++)
                    {
                        sb.Append($"[");
                        for (uint q = 0; q < 3; q++) sb.Append($"{polyVertsId(tris[e*18+ti*3+q])} ");
                        sb.Append("] ");
                    }
                    sb.AppendLine();
                }
                shown++;
            }
            sb.AppendLine($"[V3Diag] polygon count shown={shown}");

            // Flatten triangle list with polygon id.
            var triPoly = new System.Collections.Generic.List<int>();
            var triV = new System.Collections.Generic.List<uint[]>();
            for (int e = 0; e < Nec; e++)
            {
                for (uint ti = 0; ti < triCnt[e]; ti++)
                {
                    triPoly.Add(e);
                    triV.Add(new uint[] { tris[e*18+ti*3+0], tris[e*18+ti*3+1], tris[e*18+ti*3+2] });
                }
            }
            // Duplicate triangles (unordered vertices).
            sb.AppendLine("[V3Diag] DUPLICATE TRIANGLES:");
            int dupShown = 0, dupTotal = 0;
            for (int a = 0; a < triV.Count; a++)
            {
                for (int b = a + 1; b < triV.Count; b++)
                {
                    if (SameTri(triV[a], triV[b]))
                    {
                        dupTotal++;
                        if (dupShown < maxIssueDump)
                        {
                            sb.AppendLine($"  dup P{triPoly[a]} vs P{triPoly[b]}: " + TriStr(triV[a]) + " / " + TriStr(triV[b]));
                            dupShown++;
                        }
                    }
                }
            }
            sb.AppendLine($"  dupTotal={dupTotal}");
            var posBuf = new Vector4[VtxCap];
            _buffers["V3Verts"].GetData(posBuf);
            sb.AppendLine("[V3Diag] DEGENERATE TRIANGLES:");
            int degShown = 0, degTotal = 0;
            for (int a = 0; a < triV.Count; a++)
            {
                Vector3 p0 = posBuf[triV[a][0]];
                Vector3 p1 = posBuf[triV[a][1]];
                Vector3 p2 = posBuf[triV[a][2]];
                float area2 = Vector3.Cross(p1 - p0, p2 - p0).magnitude;
                if (area2 < 1e-9f)
                {
                    degTotal++;
                    if (degShown < maxIssueDump)
                    {
                        sb.AppendLine($"  degen P{triPoly[a]} tri{a} " + TriStr(triV[a]) + $" area2={area2:E3} p0=({p0.x:F4},{p0.y:F4},{p0.z:F4}) p1=({p1.x:F4},{p1.y:F4},{p1.z:F4}) p2=({p2.x:F4},{p2.y:F4},{p2.z:F4})");
                        degShown++;
                    }
                }
            }
            sb.AppendLine($"  degenTotal={degTotal}");
            var usedBuf = new uint[VtxCap];
            _buffers["V3Used"].GetData(usedBuf);
            sb.AppendLine("[V3Diag] FAR VERTICES (GPU Feff residual > 1e-4):");
            int farShown = 0, farTotal = 0;
            for (int vi = 0; vi < VtxCap; vi++)
            {
                if (usedBuf[vi] == 0u) continue;
                float res = posBuf[vi].w;
                if (res <= 1e-4f) continue;
                farTotal++;
                if (farShown < maxIssueDump)
                {
                    Vector3 p = posBuf[vi];
                    sb.AppendLine($"  far {polyVertsId((uint)vi)} pos=({p.x:F4},{p.y:F4},{p.z:F4}) res={res:G4}");
                    farShown++;
                }
            }
            sb.AppendLine($"  farTotal={farTotal}");
            sb.AppendLine("[V3Diag] FOLDED POLYGONS (CPU readback view of GPU records):");
            int foldShown = 0, foldTotal = 0;
            for (int e = 0; e < Nec; e++)
            {
                uint vn = polyLen[e];
                if (vn < 6u || vn > 8u) continue;
                Vector3 nl = Vector3.zero;
                for (int i = 0; i < (int)vn; i++)
                {
                    Vector3 a = posBuf[polyVerts[e * 8 + i]];
                    Vector3 b = posBuf[polyVerts[e * 8 + (i + 1) % (int)vn]];
                    nl.x += (a.y - b.y) * (a.z + b.z);
                    nl.y += (a.z - b.z) * (a.x + b.x);
                    nl.z += (a.x - b.x) * (a.y + b.y);
                }
                bool folded = false;
                var foldTris = new StringBuilder();
                int tc = (int)triCnt[e];
                for (int ti = 0; ti < tc; ti++)
                {
                    Vector3 a = posBuf[tris[e * 18 + ti * 3 + 0]];
                    Vector3 b = posBuf[tris[e * 18 + ti * 3 + 1]];
                    Vector3 vc = posBuf[tris[e * 18 + ti * 3 + 2]];
                    Vector3 nr = Vector3.Cross(b - a, vc - a);
                    float area2 = nr.magnitude;
                    if (nl.magnitude > 1e-9f && area2 > 1e-9f && Vector3.Dot(nl.normalized, nr / area2) < -0.05f)
                    {
                        folded = true;
                        foldTris.Append($" t{ti}dot={Vector3.Dot(nl.normalized, nr / area2):F3} area2={area2:E3}");
                    }
                }
                if (!folded) continue;
                foldTotal++;
                if (foldShown < maxIssueDump)
                {
                    sb.Append($"  fold P{e} len={vn} verts=");
                    for (int i = 0; i < (int)vn; i++)
                    {
                        uint vid = polyVerts[e * 8 + i];
                        Vector3 p = posBuf[vid];
                        sb.Append(polyVertsId(vid) + $"({p.x:F4},{p.y:F4},{p.z:F4}) ");
                    }
                    sb.AppendLine($"newell=({nl.x:F3},{nl.y:F3},{nl.z:F3}) fold:[{foldTris}]");
                    foldShown++;
                }
            }
            sb.AppendLine($"  foldTotal={foldTotal}");
            // Test-only diagnostic: locate triangles whose samples are farthest from Feff=0.
            sb.AppendLine("[V3Diag] WORST TRIANGLE SAMPLES (CPU diagnostic distance):");
            var sampleIssues = new List<(float d, int poly, int tri, string kind, Vector3 p, uint a, uint b, uint c)>();
            for (int e = 0; e < Nec; e++)
            {
                int tc = (int)triCnt[e];
                for (int ti = 0; ti < tc; ti++)
                {
                    uint a = tris[e * 18 + ti * 3 + 0];
                    uint b = tris[e * 18 + ti * 3 + 1];
                    uint cc = tris[e * 18 + ti * 3 + 2];
                    Vector3 pa = posBuf[a], pb = posBuf[b], pc = posBuf[cc];
                    Vector3[] sp = { (pa + pb + pc) / 3f, 0.5f * (pa + pb), 0.5f * (pb + pc), 0.5f * (pc + pa) };
                    string[] sn = { "cen", "ab", "bc", "ca" };
                    for (int k = 0; k < 4; k++)
                    {
                        float d = CpuEffDistance(c, sp[k]);
                        sampleIssues.Add((d, e, ti, sn[k], sp[k], a, b, cc));
                    }
                }
            }
            sampleIssues.Sort((x, y) => y.d.CompareTo(x.d));
            for (int i = 0; i < Math.Min(24, sampleIssues.Count); i++)
            {
                var w = sampleIssues[i];
                UnityEngine.Debug.Log($"[V3DiagWorst] mode={c.FieldMode} P{w.poly} tri{w.tri} {w.kind} d={w.d:F4} at=({w.p.x:F4},{w.p.y:F4},{w.p.z:F4}) verts={VertStr(w.a)},{VertStr(w.b)},{VertStr(w.c)}");
                sb.AppendLine($"  worst P{w.poly} tri{w.tri} {w.kind} d={w.d:F4} at=({w.p.x:F4},{w.p.y:F4},{w.p.z:F4}) verts={VertStr(w.a)},{VertStr(w.b)},{VertStr(w.c)}");
            }
            // Test-only diagnostic: lattice-aligned zero faces (Feff exactly zero at all corners).
            sb.AppendLine("[V3Diag] EXACT-ZERO PLATEAU FACES:");
            int plateauFaces = 0;
            for (int f = 0; f < SFaces; f++)
            {
                uint fst = faceSt[f] & 0xFu;
                if (fst == 0u) continue;
                int i = f / 512, j = f % 512;
                if (cells[i * 4 + 3] == 0xFFFFFFFFu || cells[j * 4 + 3] == 0xFFFFFFFFu) continue;
                int asz = 1 << (int)cells[i * 4 + 3], bsz = 1 << (int)cells[j * 4 + 3];
                int[] lo = {
                    Math.Max((int)cells[i * 4], (int)cells[j * 4]),
                    Math.Max((int)cells[i * 4 + 1], (int)cells[j * 4 + 1]),
                    Math.Max((int)cells[i * 4 + 2], (int)cells[j * 4 + 2]) };
                int[] hi = {
                    Math.Min((int)cells[i * 4] + asz, (int)cells[j * 4] + bsz),
                    Math.Min((int)cells[i * 4 + 1] + asz, (int)cells[j * 4 + 1] + bsz),
                    Math.Min((int)cells[i * 4 + 2] + asz, (int)cells[j * 4 + 2] + bsz) };
                int n = -1, nz = 0;
                for (int k = 0; k < 3; k++) { if (hi[k] == lo[k]) n = k; else if (hi[k] > lo[k]) nz++; }
                if (n < 0 || nz != 2) continue;
                int u = (n + 1) % 3, v = (n + 2) % 3;
                bool allZero = true;
                for (int su = 0; su <= 1; su++)
                for (int sv = 0; sv <= 1; sv++)
                {
                    Vector3 p = Vector3.zero;
                    p[n] = lo[n]; p[u] = lo[u] + su * (hi[u] - lo[u]); p[v] = lo[v] + sv * (hi[v] - lo[v]);
                    if (CpuEff(c, p) != 0f) allZero = false;
                }
                if (!allZero) continue;
                plateauFaces++;
                if (plateauFaces <= 64)
                {
                    sb.AppendLine($"  PF F{f} cells=({i},{j}) n={n} lo=({lo[0]},{lo[1]},{lo[2]}) hi=({hi[0]},{hi[1]},{hi[2]}) st={fst} k={(faceSt[f] >> 8) & 0xFFu}");
                }
            }
            sb.AppendLine($"  plateauFaceTotal={plateauFaces}");
            sb.AppendLine("[V3Diag] USED VERTICES ON z=4 (within 1e-4):");
            var z4 = new Dictionary<long, List<uint>>();
            int z4total = 0;
            for (int vi = 0; vi < VtxCap; vi++)
            {
                if (usedBuf[vi] == 0u) continue;
                Vector3 p = posBuf[vi];
                if (Math.Abs(p.z - 4f) > 1e-4f) continue;
                z4total++;
                long key = ((long)Math.Round(p.x * 1000f) << 40) ^ ((long)Math.Round(p.y * 1000f) << 16) ^ (long)Math.Round(p.z * 1000f);
                if (!z4.TryGetValue(key, out var ids)) { ids = new List<uint>(); z4[key] = ids; }
                ids.Add((uint)vi);
            }
            int z4unique = 0, z4dup = 0;
            var z4lines = new List<string>();
            foreach (var kv in z4)
            {
                z4unique++;
                if (kv.Value.Count > 1) z4dup++;
                long kx = (kv.Key >> 40) & 0xFFFFF;
                long ky = (kv.Key >> 16) & 0xFFFFFF;
                long kz = kv.Key & 0xFFFF;
                string idstr = kv.Value.Count > 1 ? "[ids=" + string.Join(",", kv.Value.ConvertAll(x => VertStr(x))) + "]" : "";
                z4lines.Add($"({kx / 1000f:F3},{ky / 1000f:F3},{kz / 1000f:F3})x{kv.Value.Count}{idstr}");
            }
            z4lines.Sort(StringComparer.Ordinal);
            sb.AppendLine($"  z4Verts={z4total} unique={z4unique} duplicatedGroups={z4dup} coords={string.Join(" ", z4lines)}");
            var qefBuf = new float[MaxC * 32 * 32];
            var crossP = new Vector4[Nec];
            var crossN = new Vector4[Nec];
            _buffers["V3Qef"].GetData(qefBuf);
            _buffers["V3CrossP"].GetData(crossP);
            _buffers["V3CrossN"].GetData(crossN);
            sb.AppendLine("[V3Diag] QEF COMPONENTS (GPU constraint, matrix, eigen and solution records):");
            int qefCompShown = 0;
            for (int ci = 0; ci < MaxC; ci++)
            {
                if (cells[ci * 4 + 3] == 0xFFFFFFFFu) continue;
                uint cc = cellComp[ci * 81 + 80];
                for (uint rk = 0; rk < cc; rk++)
                {
                    int qb = (ci * 32 + (int)rk) * 32;
                    uint flags = (uint)qefBuf[qb + 2];
                    sb.AppendLine($"  QEF cell={ci} rank={rk} all={qefBuf[qb + 0]:F0} good={qefBuf[qb + 1]:F0} flags=0x{flags:X} rankA={qefBuf[qb + 3]:F0} eig=({qefBuf[qb + 4]:F4},{qefBuf[qb + 5]:F4},{qefBuf[qb + 6]:F4}) cond={qefBuf[qb + 7]:G4} cen=({qefBuf[qb + 8]:F4},{qefBuf[qb + 9]:F4},{qefBuf[qb + 10]:F4}) b=({qefBuf[qb + 11]:F4},{qefBuf[qb + 12]:F4},{qefBuf[qb + 13]:F4}) unconst=({qefBuf[qb + 14]:F4},{qefBuf[qb + 15]:F4},{qefBuf[qb + 16]:F4}) final=({qefBuf[qb + 17]:F4},{qefBuf[qb + 18]:F4},{qefBuf[qb + 19]:F4}) resMax={qefBuf[qb + 20]:F6} resRms={qefBuf[qb + 21]:F6} minNLen={qefBuf[qb + 22]:G4} projSteps={qefBuf[qb + 23]:F0} projDisp={qefBuf[qb + 30]:F4} projStatus={qefBuf[qb + 31]:F0} A=[{qefBuf[qb + 24]:F5},{qefBuf[qb + 25]:F5},{qefBuf[qb + 26]:F5},{qefBuf[qb + 27]:F5},{qefBuf[qb + 28]:F5},{qefBuf[qb + 29]:F5}]");
                    uint ec = cellEdges[ci * 49 + 48];
                    for (uint k = 0; k < ec; k++)
                    {
                        if (cellComp[ci * 81 + k] != rk) continue;
                        uint eid = cellEdges[ci * 49 + k];
                        sb.AppendLine($"    cons E{eid} axis={edge[eid * 12 + 2]} s=({edge[eid * 12 + 3]},{edge[eid * 12 + 4]},{edge[eid * 12 + 5]}) len={edge[eid * 12 + 6]} p=({crossP[eid].x:F4},{crossP[eid].y:F4},{crossP[eid].z:F4}) n=({crossN[eid].x:F4},{crossN[eid].y:F4},{crossN[eid].z:F4}) nlen={crossP[eid].w:G4}");
                    }
                    qefCompShown++;
                }
            }
            sb.AppendLine($"  qefCompTotal={qefCompShown}");
            var certBuf = new uint[MaxC * 4];
            _buffers["V3Cert"].GetData(certBuf);
            sb.AppendLine("[V3Diag] CERT REQUESTS:");
            int certShown = 0, certTotal = 0;
            for (int ci = 0; ci < MaxC; ci++)
            {
                if (certBuf[ci * 4 + 0] == 0u) continue;
                certTotal++;
                if (certShown < maxIssueDump)
                {
                    uint key = certBuf[ci * 4 + 1];
                    int kx = (int)(key & 0xFFu), ky = (int)((key >> 8) & 0xFFu), kz = (int)((key >> 16) & 0xFFu);
                    sb.AppendLine($"  cert cell={ci} reason={certBuf[ci * 4]} key=({kx},{ky},{kz}) level={certBuf[ci * 4 + 2]} requested={certBuf[ci * 4 + 3]}");
                    certShown++;
                }
            }
            sb.AppendLine($"  certTotal={certTotal}");

            // Edge incidence with halfedges.
            var edgeMap = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<string>>();
            for (int a = 0; a < triV.Count; a++)
            {
                for (int q = 0; q < 3; q++)
                {
                    uint u = triV[a][q], v = triV[a][(q + 1) % 3];
                    long key = ((long)Math.Min(u, v) << 32) | Math.Max(u, v);
                    if (!edgeMap.TryGetValue(key, out var lst)) { lst = new System.Collections.Generic.List<string>(); edgeMap[key] = lst; }
                    lst.Add($"P{triPoly[a]} {VertStr(u)}->{VertStr(v)}");
                }
            }
            sb.AppendLine("[V3Diag] NONMANIFOLD/SAMEDIR EDGES:");
            int issueShown = 0, nmCount = 0, sdCount = 0, bdCount = 0;
            foreach (var kv in edgeMap)
            {
                var lst = kv.Value;
                if (lst.Count == 1) { bdCount++; continue; }
                if (lst.Count > 2)
                {
                    nmCount++;
                    if (issueShown < maxIssueDump)
                    {
                        sb.AppendLine($"  NM x{lst.Count} edge " + VertStr((uint)(kv.Key >> 32)) + "-" + VertStr((uint)(kv.Key & 0xFFFFFFFF)) + ": " + string.Join("; ", lst));
                        issueShown++;
                    }
                }
                else if (lst.Count == 2)
                {
                    bool sameDir = false;
                    // parse: compare order by looking up vertex strings is awkward; use HalfList-like rebuild below.
                    sameDir = false;
                }
            }
            // Same-direction check separately.
            var dirMap = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<string>>();
            for (int a = 0; a < triV.Count; a++)
            {
                for (int q = 0; q < 3; q++)
                {
                    uint u = triV[a][q], v = triV[a][(q + 1) % 3];
                    long key = ((long)u << 32) | v;
                    if (!dirMap.TryGetValue(key, out var lst)) { lst = new System.Collections.Generic.List<string>(); dirMap[key] = lst; }
                    lst.Add($"P{triPoly[a]} tri{a}");
                }
            }
            int sdShown = 0;
            foreach (var kv in dirMap)
            {
                if (kv.Value.Count > 1)
                {
                    sdCount += kv.Value.Count - 1;
                    if (sdShown < maxIssueDump)
                    {
                        sb.AppendLine($"  SAME-DIR " + VertStr((uint)(kv.Key >> 32)) + "->" + VertStr((uint)(kv.Key & 0xFFFFFFFF)) + ": " + string.Join("; ", kv.Value));
                        sdShown++;
                    }
                }
            }
            sb.AppendLine($"  boundaryEdges={bdCount} nonManifoldEdges={nmCount} sameDirHalfExtra={sdCount}");
            uint heN = r.C(39);
            if (heN > 0u && heN <= CompactHalfCap)
            {
                var hl = new uint[CompactHalfCap * 4];
                _buffers["V3HalfList"].GetData(hl);
                int pairDir = 0, pairRev = 0, pairSame = 0;
                var hd = new System.Collections.Generic.Dictionary<long, int>();
                for (uint q = 0; q < heN; q++)
                {
                    uint a = hl[q * 4 + 0], b = hl[q * 4 + 1];
                    long k = ((long)Math.Min(a, b) << 32) | Math.Max(a, b);
                    int dir = a < b ? 1 : 2;
                    if (hd.TryGetValue(k, out int prev)) { if (prev == dir) pairSame++; else pairDir++; }
                    else hd[k] = dir;
                }
                sb.Append($"[V3Diag] HALFLIST n={heN} first:");
                for (uint q = 0; q < Math.Min(heN, 8u); q++)
                    sb.Append($" {VertStr(hl[q*4])}->{VertStr(hl[q*4+1])}");
                sb.AppendLine($" pairSame={pairSame} pairOpp={pairDir}");
            }

            // Vertex link connectivity from actual triangle connectivity.
            sb.AppendLine("[V3Diag] VERTEX LINK CHECK:");
            var vertTris = new System.Collections.Generic.Dictionary<uint, System.Collections.Generic.List<int>>();
            for (int t = 0; t < triV.Count; t++)
                for (int q = 0; q < 3; q++)
                {
                    uint v = triV[t][q];
                    if (!vertTris.TryGetValue(v, out var lst)) { lst = new System.Collections.Generic.List<int>(); vertTris[v] = lst; }
                    if (!lst.Contains(t)) lst.Add(t);
                }
            int linkBad = 0, linkBadShown = 0;
            // For each vertex, build link graph: each incident triangle adds edge (prev,next) around vertex in triangle orientation.
            foreach (var kv in vertTris)
            {
                uint v = kv.Key;
                var linkAdj = new System.Collections.Generic.Dictionary<uint, System.Collections.Generic.List<uint>>();
                foreach (int t in kv.Value)
                {
                    uint[] tv = triV[t];
                    int pos = tv[0] == v ? 0 : (tv[1] == v ? 1 : 2);
                    uint a = tv[(pos + 1) % 3];
                    uint b = tv[(pos + 2) % 3];
                    if (!linkAdj.TryGetValue(a, out var la)) { la = new System.Collections.Generic.List<uint>(); linkAdj[a] = la; }
                    la.Add(b);
                }
                // Check link is a set of cycles with degree 2 (each vertex appears once in/out per triangle).
                bool ok = true;
                int comps = 0;
                var seen = new System.Collections.Generic.HashSet<uint>();
                foreach (var start in linkAdj.Keys)
                {
                    if (seen.Contains(start)) continue;
                    comps++;
                    // walk cycle
                    uint cur = start;
                    int guard = 0;
                    while (guard <= kv.Value.Count + 2)
                    {
                        guard++;
                        if (!linkAdj.TryGetValue(cur, out var outs) || outs.Count != 1) { ok = false; break; }
                        cur = outs[0];
                        if (cur == start) break;
                    }
                    if (guard > kv.Value.Count + 2) ok = false;
                    // mark component via undirected flood
                    var stack = new System.Collections.Generic.Stack<uint>();
                    stack.Push(start);
                    seen.Add(start);
                    while (stack.Count > 0)
                    {
                        uint x = stack.Pop();
                        if (linkAdj.TryGetValue(x, out var o2))
                            foreach (var y in o2) if (seen.Add(y)) stack.Push(y);
                        foreach (var p in linkAdj) if (p.Value.Contains(x) && seen.Add(p.Key)) stack.Push(p.Key);
                    }
                }
                if (!ok || comps != 1)
                {
                    linkBad++;
                    if (linkBadShown < maxIssueDump)
                    {
                        sb.AppendLine($"  LINK-BAD {VertStr(v)} tris={kv.Value.Count} linkComps={comps} ok={ok} linkEdges={LinkStr(linkAdj)}");
                        linkBadShown++;
                    }
                }
            }
            sb.AppendLine($"  linkBadVerts={linkBad} distinctVerts={vertTris.Count}");
            return sb.ToString();
        }

        static float CpuRaw(Vector3 p, int mode, Vector4 P0, Vector4 P1)
        {
            if (mode == 0) return (p.x - P0.x) * P1.x + (p.y - P0.y) * P1.y + (p.z - P0.z) * P1.z;
            if (mode == 1) { float dx = p.x - P0.x, dy = p.y - P0.y, dz = p.z - P0.z; return dx * dx + dy * dy + dz * dz - P0.w * P0.w; }
            if (mode == 2) { float dx = p.x - P0.x, dy = p.y - P0.y, dz = p.z - P0.z; float r = Mathf.Sqrt(dx * dx + dy * dy) - P0.w; return r * r + dz * dz - P1.x * P1.x; }
            if (mode == 3) { float ax = p.x - P0.x, ay = p.y - P0.y, az = p.z - P0.z; float bx = p.x - P1.x, by = p.y - P1.y, bz = p.z - P1.z; return Mathf.Min(ax * ax + ay * ay + az * az - P0.w * P0.w, bx * bx + by * by + bz * bz - P1.w * P1.w); }
            if (mode == 4) return Mathf.Cos(3.14159265f * P1.x * (p.x - P0.x)) * Mathf.Cos(3.14159265f * P1.x * (p.y - P0.y)) + P0.w;
            if (mode == 5) return Mathf.Sin(P0.x * p.x + P0.y) + Mathf.Sin(P0.z * p.y + P0.w) + Mathf.Sin(P1.x * p.z + P1.y) + P1.z;
            if (mode == 6) { float dx = p.x - P0.x, dy = p.y - P0.y, dz = p.z - P0.z; return dx * dx + dy * dy - dz * dz - P0.w; }
            if (mode == 7) { float dx = p.x - P0.x, dy = p.y - P0.y; return dx * dx + dy * dy - P0.w * P0.w; }
            if (mode == 8) { float ax = p.x - P0.x, ay = p.y - P0.y, az = p.z - P0.z; float bx = p.x - P1.x, by = p.y - P1.y, bz = p.z - P1.z; float fa = ax * ax + ay * ay + az * az - P0.w * P0.w; float fb = bx * bx + by * by + bz * bz - P1.w * P1.w; return Mathf.Max(fa, -fb); }
            if (mode == 9) { float dx = p.x - P0.x, dy = p.y - P0.y, dz = p.z - P0.z; float pl = dx * P1.x + dy * P1.y + dz * P1.z; return Mathf.Max(pl, dx * dx + dy * dy + dz * dz - P0.w * P0.w); }
            if (mode == 10) return P0.w - Mathf.Abs(p.z - P0.z);
            if (mode == 11) return Mathf.Cos(3.14159265f * p.x) * Mathf.Cos(3.14159265f * p.y) * Mathf.Cos(3.14159265f * p.z) + P0.x;
            if (mode == 12) { float u = p.y - 3f, v = p.z - 3f; float q = P0.x * u * u + P0.y * v * v + P0.z * u * v + P1.x * u + P1.y * v + P1.z; return Mathf.Cos(3.14159265f * p.x) * q; }
            return 1f;
        }
        static float CpuEff(V3ProtoCase c, Vector3 p)
        {
            float raw = CpuRaw(p, c.FieldMode, c.P0, c.P1);
            float dx = Mathf.Min(p.x, 8f - p.x), dy = Mathf.Min(p.y, 8f - p.y), dz = Mathf.Min(p.z, 8f - p.z);
            return Mathf.Max(raw, 0.25f - Mathf.Min(dx, Mathf.Min(dy, dz)));
        }
        static float CpuEffDistance(V3ProtoCase c, Vector3 p)
        {
            Vector3 q = p;
            for (int it = 0; it < 8; it++)
            {
                float fv = CpuEff(c, q);
                const float h = 1e-3f;
                Vector3 g = new Vector3(CpuEff(c, q + new Vector3(h, 0, 0)) - CpuEff(c, q - new Vector3(h, 0, 0)),
                                        CpuEff(c, q + new Vector3(0, h, 0)) - CpuEff(c, q - new Vector3(0, h, 0)),
                                        CpuEff(c, q + new Vector3(0, 0, h)) - CpuEff(c, q - new Vector3(0, 0, h))) / (2f * h);
                float g2 = g.sqrMagnitude;
                if (g2 < 1e-12f) break;
                Vector3 nq = q - (fv / g2) * g;
                q = new Vector3(Mathf.Clamp(nq.x, 0f, 8f), Mathf.Clamp(nq.y, 0f, 8f), Mathf.Clamp(nq.z, 0f, 8f));
            }
            return (q - p).magnitude;
        }

        static string VertStr(uint v)
        {
            if (v < 16384u) return $"C{v/32}:{v%32}({v})";
            uint t = v - 16384u;
            return $"A{t/4}:{t%4}(F{t/4})";
        }
        static string polyVertsId(uint v) { return VertStr(v); }
        static string TriStr(uint[] t) { return $"{VertStr(t[0])},{VertStr(t[1])},{VertStr(t[2])}"; }
        static bool SameTri(uint[] a, uint[] b)
        {
            uint ax = Math.Min(a[0], Math.Min(a[1], a[2]));
            uint az = Math.Max(a[0], Math.Max(a[1], a[2]));
            uint ay = a[0] + a[1] + a[2] - ax - az;
            uint bx = Math.Min(b[0], Math.Min(b[1], b[2]));
            uint bz = Math.Max(b[0], Math.Max(b[1], b[2]));
            uint by = b[0] + b[1] + b[2] - bx - bz;
            return ax == bx && ay == by && az == bz;
        }
        static string LinkStr(System.Collections.Generic.Dictionary<uint, System.Collections.Generic.List<uint>> adj)
        {
            var sb = new StringBuilder();
            foreach (var kv in adj) sb.Append($"{VertStr(kv.Key)}->[" + string.Join(",", kv.Value.ConvertAll(x => VertStr(x))) + "] ");
            return sb.ToString();
        }

        public void Dispose()
        {
            foreach (var b in _buffers.Values) b.Dispose();
            _buffers.Clear();
        }
    }

    public static class V3ProtoCases
    {
        public static uint[] UniformCoarse()
        {
            return new uint[64];
        }

        public static uint[] UniformFine()
        {
            var cfg = new uint[64];
            for (int i = 0; i < 64; i++) cfg[i] = 1u;
            return cfg;
        }

        public static uint[] AdaptiveCenter()
        {
            var cfg = new uint[64];
            for (int bz = 0; bz < 4; bz++)
            for (int by = 0; by < 4; by++)
            for (int bx = 0; bx < 4; bx++)
            {
                if (bx >= 1 && bx <= 2 && by >= 1 && by <= 2 && bz >= 1 && bz <= 2)
                    cfg[bx + by * 4 + bz * 16] = 1u;
            }
            return cfg;
        }

        // All blocks fine except two adjacent coarse blocks (1,1,1) and (2,1,1).
        // Their shared len-2 face has all four boundary sides split into active unit
        // edges, which allows k=6 and k=8 faces.
        public static uint[] TwoCoarseAdjacent()
        {
            var cfg = new uint[64];
            for (int i = 0; i < 64; i++) cfg[i] = 1u;
            cfg[1 + 1 * 4 + 1 * 16] = 0u;
            cfg[2 + 1 * 4 + 1 * 16] = 0u;
            return cfg;
        }

        public static uint[] MultiLevelAll(int depth)
        {
            var cfg = new uint[64];
            cfg[0] = 0x80000000u | (uint)(depth & 3);
            for (int i = 1; i < 8; i++) cfg[i] = (uint)(depth & 3);
            return cfg;
        }

        // Root grid is 2x2x2 blocks of size 4. Root 0 is L=2, root 7 is L=0, and
        // the six other roots are L=1. Every face neighbor differs by at most one
        // level (2:1 balanced). All three levels meet at the central corner (4,4,4).
        public static uint[] MultiLevelMixed()
        {
            var cfg = new uint[64];
            cfg[0] = 0x80000000u; // depth 0 -> L=2
            for (int bi = 1; bi < 7; bi++) cfg[bi] = 1u; // depth 1 -> L=1
            cfg[7] = 2u; // depth 2 -> L=0
            return cfg;
        }

        public static uint[] AdaptiveShell()
        {
            var cfg = new uint[64];
            for (int bz = 0; bz < 4; bz++)
            for (int by = 0; by < 4; by++)
            for (int bx = 0; bx < 4; bx++)
            {
                float cx = bx * 2 + 1, cy = by * 2 + 1, cz = bz * 2 + 1;
                float dx = cx - 4, dy = cy - 4, dz = cz - 4;
                if (dx * dx + dy * dy + dz * dz < 9.0f)
                    cfg[bx + by * 4 + bz * 16] = 1u;
            }
            return cfg;
        }
    }
}
#endif
