using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelComponentDCProtoStage15
{
    [Serializable]
    public sealed class CadcStage15NegativeGpuResult
    {
        public string Name;
        public string Mutation;
        public uint RegionFlags;
        public uint InvalidCount, DegenerateCount, DuplicateCount, BoundaryCount, UnexplainedBoundaryCount, WindingCount, NonManifoldCount;
        public uint TriHashOverflowCount, DupScanOverflowCount;
        public string KernelSequence;
        public bool Detected;
    }

    /// <summary>
    /// Exercises the production GPU validation kernels (S15_ValidateTriangles,
    /// S15_BuildMeshHash, S15_TallyMeshHash, S15_CheckMeshHash, S15_CheckTriDuplicates)
    /// against deliberately corrupted temporary buffers. Test-only harness; no production
    /// topology is produced here and the production pipeline never consumes its results.
    /// </summary>
    public sealed class CadcStage15GpuValidatorHarness
    {
        public const int TriSlots = 131072;
        public const int VertSlots = 18432;
        public const int HashSize = 65536;
        const uint RF_MESH_WINDING = 128u;
        const uint RF_MESH_NONMANIFOLD = 256u;
        const uint RF_MESH_BOUNDARY = 512u;
        const uint RF_MESH_DEGEN = 8388608u;
        const uint RF_MESH_DUP = 4194304u;
        const uint RF_MESH_INVALID = 16777216u;

        private readonly ComputeShader sh;
        private readonly int kValidate, kBuild, kTally, kCheck, kDup;

        public CadcStage15GpuValidatorHarness()
        {
            sh = Resources.Load<ComputeShader>("CadcStage15UnifiedGpu");
            if (sh == null) throw new Exception("Missing Resources/CadcStage15UnifiedGpu.compute");
            kValidate = sh.FindKernel("S15_ValidateTriangles");
            kBuild = sh.FindKernel("S15_BuildMeshHash");
            kTally = sh.FindKernel("S15_TallyMeshHash");
            kCheck = sh.FindKernel("S15_CheckMeshHash");
            kDup = sh.FindKernel("S15_CheckTriDuplicates");
        }

        public List<CadcStage15NegativeGpuResult> RunAll()
        {
            var results = new List<CadcStage15NegativeGpuResult>();
            var tCounters = new ComputeBuffer(128, 4);
            var tFlags = new ComputeBuffer(1, 4);
            var tTri = new ComputeBuffer(TriSlots, 32);
            var tTriValid = new ComputeBuffer(TriSlots, 4);
            var tPv = new ComputeBuffer(VertSlots, 64);
            var tHash = new ComputeBuffer(HashSize, 16);
            try
            {
                uint[] basePV = new uint[VertSlots * 16];
                for (int i = 0; i < VertSlots; i++) basePV[i * 16 + 3] = 0xFFFFFFFFu;
                uint[] clearHash = new uint[HashSize * 4];
                for (int i = 0; i < HashSize; i++) { clearHash[i * 4] = 0xFFFFFFFFu; }
                uint[] clearTri = new uint[TriSlots * 8];
                uint[] clearValid = new uint[TriSlots];

                Action<ComputeBuffer, ComputeBuffer> clearCF = delegate(ComputeBuffer cf, ComputeBuffer fl)
                {
                    cf.SetData(new uint[128]); fl.SetData(new uint[1]);
                };
                Action<uint[], int, int, int, int, float, float, float> setPV = delegate(uint[] pv, int idx, int status, int sheet, int level, float x, float y, float z)
                {
                    int o = idx * 16;
                    pv[o] = 0u; pv[o + 1] = (uint)sheet; pv[o + 2] = (uint)idx; pv[o + 3] = (uint)status;
                    pv[o + 4] = BitConverter.ToUInt32(BitConverter.GetBytes(x), 0);
                    pv[o + 5] = BitConverter.ToUInt32(BitConverter.GetBytes(y), 0);
                    pv[o + 6] = BitConverter.ToUInt32(BitConverter.GetBytes(z), 0);
                    pv[o + 7] = 0u; pv[o + 8] = 0u; pv[o + 9] = 0u; pv[o + 10] = 0u; pv[o + 11] = 0u;
                    pv[o + 12] = 1u; pv[o + 13] = 0u; pv[o + 14] = (uint)level; pv[o + 15] = 0u;
                };
                Action<uint[], int, int, int, int, int> setTri = delegate(uint[] w, int ti, int a, int b, int c, int rk)
                {
                    int o = ti * 8;
                    w[o] = (uint)a; w[o + 1] = (uint)b; w[o + 2] = (uint)c;
                    w[o + 3] = 0u; w[o + 4] = 0u; w[o + 5] = 6u; w[o + 6] = (uint)rk; w[o + 7] = 0u;
                };
                Action<string, string, string, Action, uint, int> finish = delegate(string nm, string mut, string kseq, Action run, uint expectFlag, int countIndex)
                {
                    run();
                    var fl = new uint[1]; tFlags.GetData(fl);
                    var cnt = new uint[128]; tCounters.GetData(cnt);
                    var rr = new CadcStage15NegativeGpuResult
                    {
                        Name = nm, Mutation = mut, KernelSequence = kseq, RegionFlags = fl[0],
                        InvalidCount = cnt[101], DegenerateCount = cnt[99], DuplicateCount = cnt[100],
                        BoundaryCount = cnt[95], UnexplainedBoundaryCount = cnt[96], WindingCount = cnt[97],
                        NonManifoldCount = cnt[98], TriHashOverflowCount = cnt[103], DupScanOverflowCount = cnt[112]
                    };
                    rr.Detected = ((fl[0] & expectFlag) != 0) && (cnt[countIndex] > 0);
                    results.Add(rr);
                };
                Action bindValidate = delegate
                {
                    sh.SetBuffer(kValidate, "Counters", tCounters); sh.SetBuffer(kValidate, "RegionFlags", tFlags);
                    sh.SetBuffer(kValidate, "R_TriOut", tTri); sh.SetBuffer(kValidate, "R_TriValid", tTriValid); sh.SetBuffer(kValidate, "R_PatchVerts", tPv);
                };
                Action bindHash = delegate
                {
                    sh.SetBuffer(kBuild, "Counters", tCounters); sh.SetBuffer(kBuild, "RegionFlags", tFlags); sh.SetBuffer(kBuild, "MeshHash", tHash);
                    sh.SetBuffer(kBuild, "R_TriOut", tTri); sh.SetBuffer(kBuild, "R_TriValid", tTriValid);
                    sh.SetBuffer(kTally, "Counters", tCounters); sh.SetBuffer(kTally, "RegionFlags", tFlags); sh.SetBuffer(kTally, "MeshHash", tHash);
                    sh.SetBuffer(kTally, "R_TriOut", tTri); sh.SetBuffer(kTally, "R_TriValid", tTriValid);
                    sh.SetBuffer(kCheck, "Counters", tCounters); sh.SetBuffer(kCheck, "RegionFlags", tFlags); sh.SetBuffer(kCheck, "MeshHash", tHash);
                    sh.SetBuffer(kCheck, "R_PatchVerts", tPv);
                };
                Action bindDup = delegate
                {
                    sh.SetBuffer(kDup, "Counters", tCounters); sh.SetBuffer(kDup, "RegionFlags", tFlags);
                    sh.SetBuffer(kDup, "R_TriOut", tTri); sh.SetBuffer(kDup, "R_TriValid", tTriValid);
                };
                Action runValidate = delegate { sh.Dispatch(kValidate, (TriSlots + 63) / 64, 1, 1); };
                Action runHash = delegate
                {
                    sh.Dispatch(kBuild, (TriSlots + 63) / 64, 1, 1);
                    sh.Dispatch(kTally, (TriSlots + 63) / 64, 1, 1);
                    sh.Dispatch(kCheck, (HashSize + 63) / 64, 1, 1);
                };

                // 1. Invalid triangle index.
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.5f, 0.4f, 0.4f); setPV(pv, 2, 0, 0, 6, 0.4f, 0.5f, 0.4f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, -1, 1, 2, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tTriValid.SetData(tv);
                    clearCF(tCounters, tFlags); bindValidate();
                    finish("GPU_InvalidIndex", "triangle vertex index -1", "S15_ValidateTriangles", runValidate, RF_MESH_INVALID, 101);
                }
                // 2. Degenerate triangle (coincident vertices).
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 2, 0, 0, 6, 0.5f, 0.5f, 0.5f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tTriValid.SetData(tv);
                    clearCF(tCounters, tFlags); bindValidate();
                    finish("GPU_DegenerateTriangle", "two vertices at identical position", "S15_ValidateTriangles", runValidate, RF_MESH_DEGEN, 99);
                }
                // 3. Invalid patch vertex status referenced by triangle.
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 3, 0, 6, 0.5f, 0.4f, 0.4f); setPV(pv, 2, 0, 0, 6, 0.4f, 0.5f, 0.4f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tTriValid.SetData(tv);
                    clearCF(tCounters, tFlags); bindValidate();
                    finish("GPU_InvalidPatchStatus", "triangle references rejected PatchVert status=3", "S15_ValidateTriangles", runValidate, RF_MESH_INVALID, 101);
                }
                // 4. Duplicate triangle.
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.5f, 0.4f, 0.4f); setPV(pv, 2, 0, 0, 6, 0.4f, 0.5f, 0.4f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); setTri(w, 1, 0, 1, 2, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tv[1] = 1u; tTriValid.SetData(tv);
                    clearCF(tCounters, tFlags); bindDup();
                    finish("GPU_DuplicateTriangle", "two identical triangles (0,1,2)", "S15_CheckTriDuplicates", delegate { sh.Dispatch(kDup, 1, 1, 1); }, RF_MESH_DUP, 100);
                }
                // 5. Interior boundary edge.
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.5f, 0.4f, 0.4f); setPV(pv, 2, 0, 0, 6, 0.4f, 0.5f, 0.4f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tTriValid.SetData(tv); tHash.SetData(clearHash);
                    clearCF(tCounters, tFlags); bindHash();
                    finish("GPU_BoundaryEdge", "single interior triangle leaves 3 unexplained boundary edges", "S15_BuildMeshHash,S15_TallyMeshHash,S15_CheckMeshHash", runHash, RF_MESH_BOUNDARY, 96);
                }
                // 6. Winding conflict on shared edge.
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.5f, 0.4f, 0.4f);
                    setPV(pv, 2, 0, 0, 6, 0.45f, 0.5f, 0.4f); setPV(pv, 3, 0, 0, 6, 0.45f, 0.3f, 0.4f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); setTri(w, 1, 0, 1, 3, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tv[1] = 1u; tTriValid.SetData(tv); tHash.SetData(clearHash);
                    clearCF(tCounters, tFlags); bindHash();
                    finish("GPU_WindingConflict", "adjacent triangles traverse shared edge 0->1 in same direction", "S15_BuildMeshHash,S15_TallyMeshHash,S15_CheckMeshHash", runHash, RF_MESH_WINDING, 97);
                }
                // 7. Non-manifold edge (three triangles sharing edge 0-1).
                {
                    var pv = (uint[])basePV.Clone();
                    setPV(pv, 0, 0, 0, 6, 0.4f, 0.4f, 0.4f); setPV(pv, 1, 0, 0, 6, 0.5f, 0.4f, 0.4f);
                    setPV(pv, 2, 0, 0, 6, 0.45f, 0.5f, 0.4f); setPV(pv, 3, 0, 0, 6, 0.45f, 0.3f, 0.4f); setPV(pv, 4, 0, 0, 6, 0.45f, 0.42f, 0.5f);
                    tPv.SetData(pv);
                    var w = (uint[])clearTri.Clone(); setTri(w, 0, 0, 1, 2, 1); setTri(w, 1, 1, 0, 3, 1); setTri(w, 2, 0, 1, 4, 1); tTri.SetData(w);
                    var tv = (uint[])clearValid.Clone(); tv[0] = 1u; tv[1] = 1u; tv[2] = 1u; tTriValid.SetData(tv); tHash.SetData(clearHash);
                    clearCF(tCounters, tFlags); bindHash();
                    finish("GPU_NonManifoldEdge", "three triangles share edge (0,1)", "S15_BuildMeshHash,S15_TallyMeshHash,S15_CheckMeshHash", runHash, RF_MESH_NONMANIFOLD, 98);
                }
            }
            finally
            {
                tCounters.Release(); tFlags.Release(); tTri.Release(); tTriValid.Release(); tPv.Release(); tHash.Release();
                tCounters.Dispose(); tFlags.Dispose(); tTri.Dispose(); tTriValid.Dispose(); tPv.Dispose(); tHash.Dispose();
            }
            return results;
        }
    }
}
