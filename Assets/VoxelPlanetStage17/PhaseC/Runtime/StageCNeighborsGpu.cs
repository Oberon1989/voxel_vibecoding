using System;
using System.Runtime.InteropServices;
using UnityEngine;
using VoxelPlanetStage17.PhaseB;

namespace VoxelPlanetStage17.PhaseC
{
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    public struct StageCContact
    {
        public uint First,Second,FixedAxes,OwnerIndex;
        public CanonicalKey Feature,Owner;
    }

    // GPU produces a deterministic list of unordered leaf contacts. Owner is the
    // smallest leaf containing the complete contact extent.
    public sealed class StageCNeighborsGpu : IDisposable
    {
        readonly StageCHierarchyGpu tree;
        readonly ComputeShader shader;
        readonly ComputeBuffer counts,offsets,groups,pairs,state;
        readonly int capacity,pairCapacity,groupCount;
        readonly int reset,count,scanBlocks,scanGroups,reserve,emit;
        readonly int clearBalance,markBalance,propagateBalance;
        public StageCNeighborsGpu(ComputeShader source,StageCHierarchyGpu hierarchy,int maxPairs)
        {
            if(source==null || hierarchy==null || maxPairs<1)throw new ArgumentException("Invalid neighbor resources");
            shader=source; tree=hierarchy; capacity=tree.Capacity; pairCapacity=maxPairs; groupCount=(capacity+255)/256;
            reset=shader.FindKernel("ResetNeighbors"); count=shader.FindKernel("CountNeighbors");
            scanBlocks=shader.FindKernel("ScanBlocks"); scanGroups=shader.FindKernel("ScanGroups");
            reserve=shader.FindKernel("ReservePairs"); emit=shader.FindKernel("EmitNeighbors");
            clearBalance=shader.FindKernel("ClearBalance"); markBalance=shader.FindKernel("MarkBalance");
            propagateBalance=shader.FindKernel("PropagateBalance");
            counts=new ComputeBuffer(capacity,4); offsets=new ComputeBuffer(capacity,4);
            groups=new ComputeBuffer(groupCount,4); pairs=new ComputeBuffer(maxPairs,80); state=new ComputeBuffer(4,4);
        }
        void Bind(int k,params object[] items)
        { for(int i=0;i<items.Length;i+=2)shader.SetBuffer(k,(string)items[i],(ComputeBuffer)items[i+1]); }
        public void Build(bool reverse=false)
        {
            shader.SetInt("_Capacity",capacity); shader.SetInt("_GroupCount",groupCount);
            shader.SetInt("_PairCapacity",pairCapacity); shader.SetInt("_Reverse",reverse?1:0);
            Bind(reset,"_TreeState",tree.State,"_NeighborState",state);
            Bind(count,"_NodesRead",tree.Nodes,"_TreeState",tree.State,"_Counts",counts,"_NeighborState",state);
            Bind(scanBlocks,"_Counts",counts,"_Offsets",offsets,"_Groups",groups);
            Bind(scanGroups,"_Groups",groups,"_NeighborState",state);
            Bind(reserve,"_NeighborState",state);
            Bind(emit,"_NodesRead",tree.Nodes,"_TreeState",tree.State,"_Offsets",offsets,"_Groups",groups,
                "_Pairs",pairs,"_NeighborState",state);
            shader.Dispatch(reset,1,1,1); shader.Dispatch(count,groupCount,1,1);
            shader.Dispatch(scanBlocks,groupCount,1,1); shader.Dispatch(scanGroups,1,1,1);
            shader.Dispatch(reserve,1,1,1); shader.Dispatch(emit,groupCount,1,1);
        }
        public uint[] ReadState() { var s=new uint[4]; state.GetData(s); return s; }
        void MarkViolations(bool reverse)
        {
            shader.SetInt("_Capacity",capacity); shader.SetInt("_Reverse",reverse?1:0);
            Bind(reset,"_TreeState",tree.State,"_NeighborState",state);
            Bind(clearBalance,"_BalanceMarks",tree.Marks,"_TreeState",tree.State);
            Bind(markBalance,"_NodesRead",tree.Nodes,"_TreeState",tree.State,
                "_NeighborState",state,"_BalanceMarks",tree.Marks);
            Bind(propagateBalance,"_NeighborState",state,"_WritableTreeState",tree.State);
            shader.Dispatch(reset,1,1,1); shader.Dispatch(clearBalance,groupCount,1,1);
            shader.Dispatch(markBalance,groupCount,1,1); shader.Dispatch(propagateBalance,1,1,1);
        }
        // A newly introduced violation can only propagate to a strictly coarser
        // level. Eight rounds cover the eight level gaps, followed by a GPU check.
        public void Balance(bool reverse=false)
        {
            tree.StartBalance();
            for(int round=0;round<8;round++) {
                MarkViolations(reverse); tree.ApplyBalanceMarks(round,reverse,false);
            }
            MarkViolations(reverse); tree.ApplyBalanceMarks(0,reverse,true);
        }
        public StageCContact[] ReadContacts()
        {
            var s=ReadState();
            if(s[1]!=0 || s[0]>(uint)pairCapacity)throw new InvalidOperationException("GPU neighbor output rejected");
            var result=new StageCContact[(int)s[0]];
            if(result.Length>0)pairs.GetData(result,0,0,result.Length);
            return result;
        }
        public void Dispose() { counts.Dispose(); offsets.Dispose(); groups.Dispose(); pairs.Dispose(); state.Dispose(); }
    }
}
