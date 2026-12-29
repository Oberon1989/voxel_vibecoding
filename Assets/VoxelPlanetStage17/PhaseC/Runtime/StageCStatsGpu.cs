using System;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public sealed class StageCStatsGpu : IDisposable
    {
        readonly StageCHierarchyGpu tree;
        readonly ComputeShader shader;
        readonly ComputeBuffer stats;
        readonly int reset,current,previous,groups;
        public StageCStatsGpu(ComputeShader source,StageCHierarchyGpu tree)
        {
            shader=source??throw new ArgumentNullException(nameof(source));
            this.tree=tree??throw new ArgumentNullException(nameof(tree));
            reset=shader.FindKernel("ResetStats"); current=shader.FindKernel("CollectCurrent");
            previous=shader.FindKernel("CollectPrevious"); stats=new ComputeBuffer(16,4);
            groups=(tree.Capacity+255)/256;
        }
        void Bind(int k,params object[] p)
        { for(int i=0;i<p.Length;i+=2)shader.SetBuffer(k,(string)p[i],(ComputeBuffer)p[i+1]); }
        // Call before committing the new history. Counts describe logical tree changes.
        public void Measure()
        {
            shader.SetInt("_Capacity",tree.Capacity);
            Bind(reset,"_TreeState",tree.State,"_Stats",stats);
            Bind(current,"_TreeState",tree.State,"_NodesRead",tree.Nodes,"_PreviousNodes",tree.PreviousNodes,
                "_PreviousState",tree.PreviousState,"_Stats",stats);
            Bind(previous,"_TreeState",tree.State,"_NodesRead",tree.Nodes,"_PreviousNodes",tree.PreviousNodes,
                "_PreviousState",tree.PreviousState,"_Stats",stats);
            shader.Dispatch(reset,1,1,1);shader.Dispatch(current,groups,1,1);shader.Dispatch(previous,groups,1,1);
        }
        public uint[] Read() { var data=new uint[16];stats.GetData(data);return data; }
        public void Dispose() { stats.Dispose(); }
    }
}
