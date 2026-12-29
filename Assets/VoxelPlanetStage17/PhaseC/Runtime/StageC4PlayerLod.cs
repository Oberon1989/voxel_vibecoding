using System;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    // GPU compaction in node-index order. No readback is needed to build or publish a frame.
    public sealed class StageC4PlayerLod : IDisposable
    {
        readonly StageCHierarchyGpu tree;
        readonly StageCNeighborsGpu neighbors;
        readonly StageCStatsGpu stats;
        readonly ComputeShader shader;
        readonly ComputeBuffer groups,state,leaves;
        readonly int count,scan,scatter,groupCount,leafCapacity;
        Vector3 lastPlayer;
        PlayerLodPolicy lastPolicy;
        bool submitted;
        public bool LastUpdateScheduled { get; private set; }
        public ComputeBuffer LeafIndices { get { return leaves; } }
        public ComputeBuffer LeafState { get { return state; } }
        public long AllocatedBytes { get { return 4L*leafCapacity+4L*groupCount+8; } }
        public StageC4PlayerLod(ComputeShader compact,StageCHierarchyGpu tree,
            StageCNeighborsGpu neighbors,StageCStatsGpu stats,int leafCapacity)
        {
            shader=compact??throw new ArgumentNullException(nameof(compact));
            this.tree=tree??throw new ArgumentNullException(nameof(tree));
            this.neighbors=neighbors??throw new ArgumentNullException(nameof(neighbors));
            this.stats=stats;
            if(leafCapacity<1 || leafCapacity>tree.Capacity)throw new ArgumentOutOfRangeException(nameof(leafCapacity));
            this.leafCapacity=leafCapacity;groupCount=(tree.Capacity+255)/256;
            count=shader.FindKernel("CountLeaves");scan=shader.FindKernel("ScanLeafGroups");scatter=shader.FindKernel("ScatterLeaves");
            groups=new ComputeBuffer(groupCount,4);state=new ComputeBuffer(2,4);leaves=new ComputeBuffer(leafCapacity,4);
        }
        void Bind(int kernel,params object[] items)
        { for(int i=0;i<items.Length;i+=2)shader.SetBuffer(kernel,(string)items[i],(ComputeBuffer)items[i+1]); }
        // The wrapper owns the mutable tree while in use. Invalidate after external tree changes.
        public void Invalidate() { submitted=false; }
        public void Update(Vector3 player,PlayerLodPolicy policy,bool reverse=false,bool forceRebuild=false)
        {
            if(policy==null)throw new ArgumentNullException(nameof(policy));
            bool same=submitted && player.x.Equals(lastPlayer.x) && player.y.Equals(lastPlayer.y) &&
                player.z.Equals(lastPlayer.z) && policy.SameSettings(lastPolicy);
            LastUpdateScheduled=forceRebuild || !same;
            if(!LastUpdateScheduled) {
                // Refresh change counters against the committed tree. A prior rejection stays rejected.
                if(stats!=null)stats.Measure();
                return;
            }
            submitted=false;
            tree.BuildPlayer(player,policy,reverse);
            neighbors.Balance(reverse);
            shader.SetInt("_Capacity",tree.Capacity);shader.SetInt("_GroupCount",groupCount);shader.SetInt("_LeafCapacity",leafCapacity);
            Bind(count,"_Nodes",tree.Nodes,"_TreeState",tree.State,"_LeafGroups",groups);
            Bind(scan,"_TreeState",tree.State,"_LeafGroups",groups,"_LeafState",state);
            Bind(scatter,"_Nodes",tree.Nodes,"_TreeState",tree.State,"_LeafGroups",groups,"_LeafState",state,"_Leaves",leaves);
            shader.Dispatch(count,groupCount,1,1);shader.Dispatch(scan,1,1,1);shader.Dispatch(scatter,groupCount,1,1);
            if(stats!=null)stats.Measure();
            tree.CommitPlayerState();
            lastPlayer=player;lastPolicy=policy;submitted=true;
        }
        public uint[] ReadLeafIndices()
        {
            var s=new uint[2];state.GetData(s);
            if(tree.ReadState()[1]!=0 || s[1]!=0 || s[0]>(uint)leafCapacity)throw new InvalidOperationException("GPU leaf list rejected");
            var result=new uint[s[0]];if(result.Length!=0)leaves.GetData(result,0,0,result.Length);return result;
        }
        public void Dispose() { groups.Dispose();state.Dispose();leaves.Dispose(); }
    }
}
