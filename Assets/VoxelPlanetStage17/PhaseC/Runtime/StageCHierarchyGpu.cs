using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    public struct StageCNode
    {
        public uint X,Y,Z,Level,Child,Parent,Flags,Reserved;
    }

    // Schedules GPU work. Readback methods are diagnostics and never construct the hierarchy.
    public sealed class StageCHierarchyGpu : IDisposable
    {
        public const uint None=uint.MaxValue;
        public readonly int Capacity;
        public readonly ComputeBuffer Nodes, State;
        readonly ComputeBuffer marks, offsets, groups, balanceStats, previousNodes, previousState, thresholds;
        internal ComputeBuffer Marks { get { return marks; } }
        internal ComputeBuffer PreviousNodes { get { return previousNodes; } }
        internal ComputeBuffer PreviousState { get { return previousState; } }
        public long AllocatedBytes { get { return 72L*Capacity+4L*groupCount+104; } }
        readonly ComputeShader shader;
        readonly int groupCount;
        readonly int reset,roots,begin,classify,scanBlocks,scanGroups,reserve,emit,recordBalance,checkBalance;
        readonly int startBalance,commitNodes,commitState;
        bool disposed;
        public StageCHierarchyGpu(ComputeShader source,int capacity)
        {
            if(source==null || !SystemInfo.supportsComputeShaders) throw new ArgumentException("Compute shader required");
            if(capacity<512 || capacity>65535*256) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity=capacity; groupCount=(capacity+255)/256;
            shader=source;
            reset=shader.FindKernel("Reset"); roots=shader.FindKernel("Roots"); begin=shader.FindKernel("Begin");
            classify=shader.FindKernel("Classify"); scanBlocks=shader.FindKernel("ScanBlocks");
            scanGroups=shader.FindKernel("ScanGroups"); reserve=shader.FindKernel("Reserve"); emit=shader.FindKernel("Emit");
            recordBalance=shader.FindKernel("RecordBalance"); checkBalance=shader.FindKernel("CheckBalance");
            startBalance=shader.FindKernel("StartBalance"); commitNodes=shader.FindKernel("CommitNodes");
            commitState=shader.FindKernel("CommitState");
            Nodes=new ComputeBuffer(capacity,32); State=new ComputeBuffer(8,4);
            marks=new ComputeBuffer(capacity,4); offsets=new ComputeBuffer(capacity,4); groups=new ComputeBuffer(groupCount,4);
            balanceStats=new ComputeBuffer(8,4);
            previousNodes=new ComputeBuffer(capacity,32); previousState=new ComputeBuffer(2,4);
            thresholds=new ComputeBuffer(8,4); previousState.SetData(new uint[2]);
            BindBuffers();
        }
        void BindBuffers()
        {
            shader.SetInt("_Capacity",Capacity); shader.SetInt("_GroupCount",groupCount);
            Bind(reset,"_State",State);
            Bind(roots,"_State",State,"_Nodes",Nodes);
            Bind(begin,"_State",State);
            Bind(classify,"_State",State,"_Nodes",Nodes,"_Marks",marks,"_PreviousNodes",previousNodes,
                "_PreviousState",previousState,"_Thresholds",thresholds);
            Bind(scanBlocks,"_Marks",marks,"_Offsets",offsets,"_Groups",groups,"_State",State);
            Bind(scanGroups,"_Groups",groups,"_State",State);
            Bind(reserve,"_State",State);
            Bind(emit,"_State",State,"_Nodes",Nodes,"_Marks",marks,"_Offsets",offsets,"_Groups",groups);
            Bind(recordBalance,"_State",State,"_BalanceStats",balanceStats);
            Bind(checkBalance,"_State",State);
            Bind(startBalance,"_State",State);
            Bind(commitNodes,"_State",State,"_Nodes",Nodes,"_PreviousNodes",previousNodes);
            Bind(commitState,"_State",State,"_PreviousState",previousState);
        }
        void Bind(int kernel,params object[] pairs)
        {
            for(int i=0;i<pairs.Length;i+=2)shader.SetBuffer(kernel,(string)pairs[i],(ComputeBuffer)pairs[i+1]);
        }
        public void BuildUniform(int level,bool reverse=false) { Build(level,0,0,0,0,reverse); }
        public void BuildPath(int level,int x,int y,int z,bool reverse=false) { Build(level,1,x,y,z,reverse); }
        public void BuildPlayer(Vector3 player,PlayerLodPolicy policy,bool reverse=false)
        {
            if(policy==null)throw new ArgumentNullException(nameof(policy));
            for(int i=0;i<3;i++)if(float.IsNaN(player[i]) || float.IsInfinity(player[i]) || Mathf.Abs(player[i])>1000000)
                throw new ArgumentOutOfRangeException(nameof(player));
            thresholds.SetData(policy.CopyThresholds());
            shader.SetVector("_Player",new Vector4(player.x,player.y,player.z,0));
            shader.SetFloat("_Hysteresis",policy.Hysteresis);
            Build(13,2,0,0,0,reverse);
        }
        void Build(int level,int mode,int x,int y,int z,bool reverse)
        {
            if(disposed)throw new ObjectDisposedException(nameof(StageCHierarchyGpu));
            if(level<5 || level>13 || x<0 || y<0 || z<0 || x>=2048 || y>=2048 || z>=2048)
                throw new ArgumentOutOfRangeException("level or lattice focus");
            BindBuffers();
            shader.SetInt("_TargetLevel",level); shader.SetInt("_Mode",mode); shader.SetInt("_Balancing",0);
            shader.SetInt("_Reverse",reverse?1:0);
            shader.SetInts("_Focus",x,y,z);
            shader.Dispatch(reset,1,1,1); shader.Dispatch(roots,8,1,1);
            for(int levelNow=5;levelNow<level;levelNow++)
            {
                shader.SetInt("_Level",levelNow);
                shader.Dispatch(begin,1,1,1); shader.Dispatch(classify,groupCount,1,1);
                shader.Dispatch(scanBlocks,groupCount,1,1); shader.Dispatch(scanGroups,1,1,1);
                shader.Dispatch(reserve,1,1,1); shader.Dispatch(emit,groupCount,1,1);
            }
        }
        public uint[] ReadState() { var result=new uint[8]; State.GetData(result); return result; }
        // The marks are generated by the GPU neighbor pass. No CPU readback is used.
        internal void ApplyBalanceMarks(int round,bool reverse,bool checkOnly)
        {
            if(round<0 || round>=8)throw new ArgumentOutOfRangeException(nameof(round));
            BindBuffers(); shader.SetInt("_Reverse",reverse?1:0); shader.SetInt("_Round",round); shader.SetInt("_Balancing",1);
            shader.Dispatch(begin,1,1,1);
            shader.Dispatch(scanBlocks,groupCount,1,1); shader.Dispatch(scanGroups,1,1,1);
            if(checkOnly) { shader.Dispatch(checkBalance,1,1,1); return; }
            shader.Dispatch(recordBalance,1,1,1);
            shader.Dispatch(reserve,1,1,1); shader.Dispatch(emit,groupCount,1,1);
        }
        internal void StartBalance()
        {
            BindBuffers(); shader.SetInt("_Balancing",1); shader.Dispatch(startBalance,1,1,1);
        }
        // Only a GPU-checked balanced tree may replace the history used for hysteresis.
        public void CommitPlayerState()
        {
            BindBuffers(); shader.Dispatch(commitNodes,groupCount,1,1); shader.Dispatch(commitState,1,1,1);
        }
        public void ClearHistory() { previousState.SetData(new uint[2]); }
        public uint[] ReadBalanceStats() { var result=new uint[8]; balanceStats.GetData(result); return result; }
        public StageCNode[] ReadNodes()
        {
            uint[] state=ReadState();
            if(state[1]!=0 || state[0]>(uint)Capacity)throw new InvalidOperationException("GPU hierarchy rejected");
            var result=new StageCNode[(int)state[0]]; Nodes.GetData(result,0,0,result.Length); return result;
        }
        public void Dispose()
        {
            if(disposed)return; disposed=true;
            Nodes.Dispose(); State.Dispose(); marks.Dispose(); offsets.Dispose(); groups.Dispose(); balanceStats.Dispose();
            previousNodes.Dispose(); previousState.Dispose(); thresholds.Dispose();
        }
    }
}
