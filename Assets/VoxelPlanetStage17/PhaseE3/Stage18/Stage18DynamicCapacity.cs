using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetStage17.Stage18
{
    // All buffers in a bank are private until the GPU has validated the entire update.
    // Published views are valid until the next successful Tick. Submit their GPU uses
    // on the graphics queue before that Tick; the retirement readback then fences reuse.
    public sealed class Stage18DynamicCapacity : IDisposable
    {
        public enum UpdateState { Idle, Running, Published, Rejected }
        public sealed class Diagnostics
        {
            public long RequestedBytes,AllocatedBytes,UsedBytes,PeakBytes,BudgetBytes;
            public int NodeCapacity,LeafCapacity,PairCapacity,NodeHighWater,LeafHighWater,PairHighWater,Growths;
            public double ReadbackMs,AllocationMs,DispatchMs,TotalMs,LastUpdateMs;
            public string Error;
            public readonly System.Collections.Generic.List<Growth> GrowthEvents=new System.Collections.Generic.List<Growth>();
            public long RemainingBytes { get { return BudgetBytes-AllocatedBytes; } }
        }
        public sealed class Growth
        {
            public int OldNodes,OldLeaves,OldPairs,Nodes,Leaves,Pairs;
            public uint RequiredNodes,RequiredLeaves,RequiredPairs;
            public long RequestedBytes;
        }
        readonly ComputeShader hierarchy,neighbors,leaves,stats,validation;
        readonly long budget;
        readonly int initialNodes,initialLeaves,initialPairs;
        readonly Func<string,int,int,bool> rejectAllocation;
        readonly ComputeBuffer emptyNodes,emptyState,zoneHalf;
        Stage18CubeLodPolicy cubePolicy;
        Bank published,work;
        AsyncGPUReadbackRequest diagnosticRead,retirement;
        sealed class Packet
        {
            public readonly uint[] Words=new uint[20];
            public volatile bool Ready;
            public bool Error;
            public double Milliseconds;
        }
        Packet packet;
        bool pending,retiring,withPairs,disposed;
        Vector3 player;
        Stage18PlayerLodPolicy policy;
        readonly Stopwatch transaction=new Stopwatch();
        public readonly Diagnostics Metrics=new Diagnostics();
        public UpdateState State { get; private set; }
        public ComputeBuffer PublishedNodes { get { return published?.Nodes; } }
        public ComputeBuffer PublishedState { get { return published?.State; } }
        public ComputeBuffer PublishedLeaves { get { return published?.Leaves; } }
        public ComputeBuffer PublishedLeafState { get { return published?.LeafState; } }
        public ComputeBuffer PublishedPairs { get { return published?.Pairs; } }
        public ComputeBuffer PublishedPairState { get { return published?.NeighborState; } }
        public ComputeBuffer PublishedStats { get { return published?.Stats; } }
        public ComputeBuffer PublishedValidation { get { return published?.Validation; } }
        // Diagnostic readback of the published balance-round split counts.
        public uint[] ReadPublishedBalanceStats()
        {
            if(published==null || published.BalanceStats==null)return new uint[0];
            var result=new uint[16];published.BalanceStats.GetData(result);return result;
        }
        public int PublishedNodeCapacity { get { return published?.N??0; } }
        public int PublishedLeafCapacity { get { return published?.L??0; } }
        public int PublishedPairCapacity { get { return published?.P??0; } }
        public Stage18SpatialLodPolicyMode SpatialPolicy { get { return cubePolicy!=null?Stage18SpatialLodPolicyMode.Cubic:Stage18SpatialLodPolicyMode.Radial; } }
        public Stage18CubeLodPolicy CubePolicy { get { return cubePolicy; } }
        // Selects the spatial LOD policy used by the GPU hierarchy classifier.
        // null keeps the original radial Stage18PlayerLodPolicy regression control.
        public void SetCubeLodPolicy(Stage18CubeLodPolicy policy) { cubePolicy=policy; }

        sealed class Bank : IDisposable
        {
            public readonly int N,L,P,G;
            public readonly long Bytes;
            public ComputeBuffer Nodes,State,Marks,Offsets,Groups,BalanceStats,Thresholds;
            public ComputeBuffer Leaves,LeafGroups,LeafState,NeighborState,Stats,Validation,Diagnostics;
            public ComputeBuffer Counts,NeighborOffsets,NeighborGroups,Pairs;
            readonly System.Collections.Generic.List<ComputeBuffer> buffers=new System.Collections.Generic.List<ComputeBuffer>();
            readonly Func<string,int,int,bool> reject;
            public static long Plan(int n,int l,int p)
            {
                if(n<512 || n>int.MaxValue/32 || l<1 || l>n || p<0 || p>int.MaxValue/80)
                    throw new ArgumentOutOfRangeException("capacity");
                long g=((long)n+255)/256;
                return checked(40L*n+4L*l+8L*g+352L+(p>0?8L*n+4L*g+80L*p:0));
            }
            static void CheckBuffer(string name,int count,int stride)
            {
                long bytes=checked((long)count*stride);
                long limit=Math.Min((long)int.MaxValue,SystemInfo.maxGraphicsBufferSize);
                if(count<1 || bytes>limit)throw new ArgumentOutOfRangeException(name,$"{count} × {stride} = {bytes} bytes exceeds {limit}");
            }
            ComputeBuffer Add(string name,int count,int stride)
            {
                CheckBuffer(name,count,stride);
                if(reject!=null && reject(name,count,stride))throw new InvalidOperationException($"Injected allocation failure {name}: {(long)count*stride} bytes");
                try { var b=new ComputeBuffer(count,stride);buffers.Add(b);return b; }
                catch(Exception e){throw new InvalidOperationException($"Allocation failed {name}: {(long)count*stride} bytes",e);}
            }
            public Bank(int n,int l,int p,Func<string,int,int,bool> reject)
            {
                N=n;L=l;P=p;G=checked((int)(((long)n+255)/256));Bytes=Plan(n,l,p);this.reject=reject;
                try {
                    Nodes=Add("Nodes",N,32);State=Add("TreeState",8,4);
                    Marks=Add("Marks",N,4);Offsets=Add("Offsets",N,4);Groups=Add("Groups",G,4);
                    BalanceStats=Add("BalanceStats",16,4);Thresholds=Add("Thresholds",16,4);
                    Leaves=Add("Leaves",L,4);LeafGroups=Add("LeafGroups",G,4);LeafState=Add("LeafState",4,4);
                    NeighborState=Add("NeighborState",4,4);Stats=Add("Stats",24,4);Validation=Add("Validation",4,4);
                    Diagnostics=Add("Diagnostics",20,4);
                    if(P>0){Counts=Add("NeighborCounts",N,4);NeighborOffsets=Add("NeighborOffsets",N,4);
                        NeighborGroups=Add("NeighborGroups",G,4);Pairs=Add("NeighborPairs",P,80);}
                } catch {Dispose();throw;}
            }
            public void Dispose(){foreach(var b in buffers)b.Dispose();buffers.Clear();}
        }

        public Stage18DynamicCapacity(ComputeShader hierarchy,ComputeShader neighbors,ComputeShader leaves,
            ComputeShader stats,ComputeShader validation,int initialNodes,int initialLeaves,int initialPairs,long budgetBytes,
            Func<string,int,int,bool> rejectAllocation=null)
        {
            if(!SystemInfo.supportsComputeShaders || !SystemInfo.supportsAsyncGPUReadback)
                throw new NotSupportedException("Compute shaders and asynchronous GPU readback are required");
            this.hierarchy=hierarchy??throw new ArgumentNullException(nameof(hierarchy));
            this.neighbors=neighbors??throw new ArgumentNullException(nameof(neighbors));
            this.leaves=leaves??throw new ArgumentNullException(nameof(leaves));
            this.stats=stats??throw new ArgumentNullException(nameof(stats));
            this.validation=validation??throw new ArgumentNullException(nameof(validation));
            if(budgetBytes<64)throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            Bank.Plan(initialNodes,initialLeaves,initialPairs);
            this.initialNodes=initialNodes;this.initialLeaves=initialLeaves;this.initialPairs=initialPairs;
            budget=budgetBytes;this.rejectAllocation=rejectAllocation;Metrics.BudgetBytes=budget;
            emptyNodes=new ComputeBuffer(1,32);
            try {emptyState=new ComputeBuffer(8,4);emptyState.SetData(new uint[8]);zoneHalf=new ComputeBuffer(15,4);zoneHalf.SetData(new int[15]);}
            catch {emptyNodes.Dispose();throw;}
            UpdateMemory();
        }
        long LiveBytes { get { return checked(64L+(published?.Bytes??0)+(work?.Bytes??0)); } }
        void UpdateMemory()
        {
            Metrics.AllocatedBytes=LiveBytes;Metrics.PeakBytes=Math.Max(Metrics.PeakBytes,LiveBytes);
        }
        void AllocateWork(int n,int l,int p)
        {
            long plan=Bank.Plan(n,l,p);long needed=checked(64L+(published?.Bytes??0)+plan);
            Metrics.RequestedBytes=needed;
            if(needed>budget)throw new InvalidOperationException($"Budget exceeded for bank N={n}, L={l}, P={p}: requested {needed} bytes, budget {budget}");
            if(retiring)throw new InvalidOperationException("Retired bank is still in use");
            work?.Dispose();work=null;UpdateMemory();
            var watch=Stopwatch.StartNew();
            try {work=new Bank(n,l,p,rejectAllocation);}
            finally {watch.Stop();Metrics.AllocationMs+=watch.Elapsed.TotalMilliseconds;UpdateMemory();}
            Metrics.NodeCapacity=n;Metrics.LeafCapacity=l;Metrics.PairCapacity=p;
        }
        static int Grow(int current,uint required,int stride)
        {
            long limit=Math.Min(int.MaxValue/stride,SystemInfo.maxGraphicsBufferSize/stride);
            long next=Math.Max((long)required,checked((long)current+(current+1L)/2));
            long alignment=next>=1048576?65536:256;
            next=checked(((next+alignment-1)/alignment)*alignment);
            if(next>limit){if(required>limit)throw new InvalidOperationException($"Capacity {required} exceeds {limit} at stride {stride}");next=limit;}
            return checked((int)next);
        }
        static void Bind(ComputeShader s,int k,params object[] pairs)
        {for(int i=0;i<pairs.Length;i+=2)s.SetBuffer(k,(string)pairs[i],(ComputeBuffer)pairs[i+1]);}
        static void Single(ComputeShader s,string kernel)
        {s.SetInt("_DispatchBase",0);s.Dispatch(s.FindKernel(kernel),1,1,1);}
        // D3D11 limits one dispatch dimension to 65,535 groups. Use smaller chunks
        // and a global element offset. All chunks finish before a scan or reserve.
        static void Linear(ComputeShader s,string kernel,int count)
        {
            int k=s.FindKernel(kernel);long groups=((long)count+255)/256;
            const int chunk=4096;
            for(long g=0;g<groups;g+=chunk){
                s.SetInt("_DispatchBase",checked((int)(g*256)));
                s.Dispatch(k,(int)Math.Min(chunk,groups-g),1,1);
            }
            s.SetInt("_DispatchBase",0);
        }
        void SetHierarchy(Bank b,bool reverse)
        {
            var s=hierarchy;int K(string name)=>s.FindKernel(name);
            s.SetInt("_Capacity",b.N);s.SetInt("_GroupCount",b.G);s.SetInt("_TargetLevel",14);
            s.SetInt("_Mode",2);s.SetInt("_Balancing",0);s.SetInt("_Reverse",reverse?1:0);
            s.SetInt("_DispatchBase",0);s.SetVector("_Player",new Vector4(player.x,player.y,player.z,0));
            s.SetInt("_PolicyMode",cubePolicy!=null?1:0);
            s.SetInt("_ZoneHysteresisCells",cubePolicy!=null?cubePolicy.HysteresisCells:0);
            if(cubePolicy!=null){
                zoneHalf.SetData(cubePolicy.HalfExtentTable());
                s.SetInts("_PlayerFixed",Stage18CubeLodPolicy.PlayerFixed(player));
            } else s.SetInts("_PlayerFixed",0,0,0);
            s.SetFloat("_Hysteresis",policy.Hysteresis);b.Thresholds.SetData(policy.CopyThresholds());
            var prev=published?.Nodes??emptyNodes;var prevState=published?.State??emptyState;
            Bind(s,K("Reset"),"_State",b.State);Bind(s,K("Roots"),"_State",b.State,"_Nodes",b.Nodes);
            Bind(s,K("Begin"),"_State",b.State);
            Bind(s,K("Classify"),"_State",b.State,"_Nodes",b.Nodes,"_Marks",b.Marks,
                "_PreviousNodes",prev,"_PreviousState",prevState,"_Thresholds",b.Thresholds,"_ZoneHalf",zoneHalf);
            Bind(s,K("ScanBlocks"),"_Marks",b.Marks,"_Offsets",b.Offsets,"_Groups",b.Groups,"_State",b.State);
            Bind(s,K("ScanGroups"),"_Groups",b.Groups,"_State",b.State);
            Bind(s,K("Reserve"),"_State",b.State);
            Bind(s,K("Emit"),"_State",b.State,"_Nodes",b.Nodes,"_Marks",b.Marks,"_Offsets",b.Offsets,"_Groups",b.Groups);
            Bind(s,K("StartBalance"),"_State",b.State);Bind(s,K("RecordBalance"),"_State",b.State,"_BalanceStats",b.BalanceStats);
            Bind(s,K("CheckBalance"),"_State",b.State);
        }
        void ScanEmit(Bank b,bool balancing,int round,bool checkOnly)
        {
            var s=hierarchy;s.SetInt("_Balancing",balancing?1:0);s.SetInt("_Round",round);
            if(balancing)Single(s,"Begin");
            Linear(s,"ScanBlocks",b.N);Single(s,"ScanGroups");
            if(checkOnly){Single(s,"CheckBalance");return;}
            if(balancing)Single(s,"RecordBalance");
            Single(s,"Reserve");Linear(s,"Emit",b.N);
        }
        void SetNeighbors(Bank b,bool reverse)
        {
            var s=neighbors;int K(string name)=>s.FindKernel(name);
            s.SetInt("_Capacity",b.N);s.SetInt("_GroupCount",b.G);s.SetInt("_PairCapacity",b.P);
            s.SetInt("_Reverse",reverse?1:0);s.SetInt("_DispatchBase",0);
            Bind(s,K("ResetNeighbors"),"_TreeState",b.State,"_NeighborState",b.NeighborState);
            Bind(s,K("ClearBalance"),"_BalanceMarks",b.Marks,"_TreeState",b.State);
            Bind(s,K("MarkBalance"),"_NodesRead",b.Nodes,"_TreeState",b.State,"_NeighborState",b.NeighborState,"_BalanceMarks",b.Marks);
            Bind(s,K("PropagateBalance"),"_NeighborState",b.NeighborState,"_WritableTreeState",b.State);
            if(withPairs && b.P>0){
                Bind(s,K("CountNeighbors"),"_NodesRead",b.Nodes,"_TreeState",b.State,"_Counts",b.Counts,"_NeighborState",b.NeighborState);
                Bind(s,K("ScanBlocks"),"_Counts",b.Counts,"_Offsets",b.NeighborOffsets,"_Groups",b.NeighborGroups);
                Bind(s,K("ScanGroups"),"_Groups",b.NeighborGroups,"_NeighborState",b.NeighborState);
                Bind(s,K("ReservePairs"),"_NeighborState",b.NeighborState);
                Bind(s,K("EmitNeighbors"),"_NodesRead",b.Nodes,"_TreeState",b.State,"_Offsets",b.NeighborOffsets,
                    "_Groups",b.NeighborGroups,"_Pairs",b.Pairs,"_NeighborState",b.NeighborState);
            }
        }
        void Submit(Bank b,bool reverse)
        {
            var watch=Stopwatch.StartNew();
            SetHierarchy(b,reverse);SetNeighbors(b,reverse);
            var h=hierarchy;Single(h,"Reset");h.Dispatch(h.FindKernel("Roots"),8,1,1);
            for(int level=5;level<14;level++){
                h.SetInt("_Level",level);Single(h,"Begin");Linear(h,"Classify",b.N);ScanEmit(b,false,0,false);
            }
            Single(h,"StartBalance");
            for(int round=0;round<=9;round++){
                Single(neighbors,"ResetNeighbors");Linear(neighbors,"ClearBalance",b.N);
                Linear(neighbors,"MarkBalance",b.N);Single(neighbors,"PropagateBalance");
                ScanEmit(b,true,round==9?0:round,round==9);
            }
            var v=validation;int vr=v.FindKernel("ResetValidation"),vn=v.FindKernel("ValidateNodes"),vf=v.FindKernel("FinishValidation");
            v.SetInt("_Capacity",b.N);
            Bind(v,vr,"_TreeState",b.State,"_Validation",b.Validation);
            Bind(v,vn,"_Nodes",b.Nodes,"_TreeState",b.State,"_Validation",b.Validation);
            Bind(v,vf,"_TreeState",b.State,"_Validation",b.Validation);
            Single(v,"ResetValidation");Linear(v,"ValidateNodes",b.N);Single(v,"FinishValidation");
            var l=leaves;l.SetInt("_Capacity",b.N);l.SetInt("_GroupCount",b.G);l.SetInt("_LeafCapacity",b.L);
            int lc=l.FindKernel("CountLeaves"),ls=l.FindKernel("ScanLeafGroups"),le=l.FindKernel("ScatterLeaves");
            Bind(l,lc,"_Nodes",b.Nodes,"_TreeState",b.State,"_LeafGroups",b.LeafGroups);
            Bind(l,ls,"_TreeState",b.State,"_LeafGroups",b.LeafGroups,"_LeafState",b.LeafState);
            Bind(l,le,"_Nodes",b.Nodes,"_TreeState",b.State,"_LeafGroups",b.LeafGroups,"_LeafState",b.LeafState,"_Leaves",b.Leaves);
            Linear(l,"CountLeaves",b.N);Single(l,"ScanLeafGroups");Linear(l,"ScatterLeaves",b.N);
            if(withPairs && b.P>0){Single(neighbors,"ResetNeighbors");Linear(neighbors,"CountNeighbors",b.N);
                Linear(neighbors,"ScanBlocks",b.N);Single(neighbors,"ScanGroups");Single(neighbors,"ReservePairs");
                Linear(neighbors,"EmitNeighbors",b.N);}
            var s=stats;int sr=s.FindKernel("ResetStats"),sc=s.FindKernel("CollectCurrent"),sp=s.FindKernel("CollectPrevious");
            var prev=published?.Nodes??emptyNodes;var prevState=published?.State??emptyState;
            s.SetInt("_Capacity",b.N);s.SetInt("_PreviousCapacity",published?.N??0);
            Bind(s,sr,"_TreeState",b.State,"_Stats",b.Stats);
            foreach(int k in new[]{sc,sp})Bind(s,k,"_TreeState",b.State,"_NodesRead",b.Nodes,"_PreviousNodes",prev,
                "_PreviousState",prevState,"_Stats",b.Stats);
            Single(s,"ResetStats");Linear(s,"CollectCurrent",b.N);
            if(published!=null)Linear(s,"CollectPrevious",published.N);
            watch.Stop();Metrics.DispatchMs+=watch.Elapsed.TotalMilliseconds;
            int pack=v.FindKernel("PackDiagnostics");
            Bind(v,pack,"_TreeState",b.State,"_LeafDiagnostics",b.LeafState,"_NeighborDiagnostics",b.NeighborState,
                "_Validation",b.Validation,"_Packet",b.Diagnostics);
            Single(v,"PackDiagnostics");
            var destination=new Packet();packet=destination;long started=Stopwatch.GetTimestamp();
            pending=true;
            diagnosticRead=AsyncGPUReadback.Request(b.Diagnostics,request=>{
                try {
                    destination.Error=request.hasError;
                    if(!destination.Error){var words=request.GetData<uint>();for(int i=0;i<20;i++)destination.Words[i]=words[i];}
                }catch{destination.Error=true;}
                destination.Milliseconds=(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency;
                destination.Ready=true;
            });
        }
        void Reject(string reason)
        {
            Metrics.Error=reason;State=UpdateState.Rejected;pending=false;transaction.Stop();Metrics.TotalMs=transaction.Elapsed.TotalMilliseconds;
        }
        void FenceFailedWork()
        {
            if(work!=null){retirement=AsyncGPUReadback.Request(work.State);retiring=true;}
        }
        // Returns false while an earlier transaction or retirement is still in flight.
        public bool Begin(Vector3 position,Stage18PlayerLodPolicy settings,bool materializePairs=false,bool reverse=false)
        {
            if(disposed)throw new ObjectDisposedException(nameof(Stage18DynamicCapacity));
            if(pending)return false;
            if(retiring){if(!retirement.done)return false;retiring=false;}
            if(settings==null)throw new ArgumentNullException(nameof(settings));
            for(int d=0;d<3;d++)if(float.IsNaN(position[d]) || float.IsInfinity(position[d]) || Mathf.Abs(position[d])>1000000)
                throw new ArgumentOutOfRangeException(nameof(position));
            player=position;policy=settings;withPairs=materializePairs;reverseOrder=reverse;
            Metrics.Error=null;Metrics.Growths=0;Metrics.AllocationMs=0;Metrics.DispatchMs=0;Metrics.ReadbackMs=0;
            Metrics.GrowthEvents.Clear();
            transaction.Restart();State=UpdateState.Running;
            try {
                if(work==null)AllocateWork(Math.Max(initialNodes,published?.N??0),Math.Max(initialLeaves,published?.L??0),
                    Math.Max(withPairs?Math.Max(1,initialPairs):initialPairs,published?.P??0));
                else if(withPairs && work.P==0)AllocateWork(work.N,work.L,Math.Max(1,initialPairs));
                Submit(work,reverseOrder);return true;
            }catch(Exception e){FenceFailedWork();Reject(e.Message);return false;}
        }
        bool reverseOrder;
        public void Tick()
        {
            if(!pending)return;
            if(!packet.Ready)return;
            pending=false;Metrics.ReadbackMs+=packet.Milliseconds;
            if(packet.Error){
                Reject("Asynchronous GPU diagnostic readback failed");return;
            }
            var words=packet.Words;
            uint[] t=new uint[8],l=new uint[4],v=new uint[4];
            Array.Copy(words,0,t,0,8);Array.Copy(words,8,l,0,4);Array.Copy(words,16,v,0,4);
            uint pairError=0,pairRequired=0,pairCount=0;
            if(withPairs){pairCount=words[12];pairError=words[13];pairRequired=words[15];}
            bool nodeGrow=t[1]==1 && t[7]==1 && t[6]>(uint)work.N;
            bool leafGrow=l[1]!=0 && l[2]>(uint)work.L;
            bool pairGrow=withPairs && pairError==1 && pairRequired>(uint)work.P;
            if(nodeGrow || leafGrow || pairGrow){
                try {
                    int n=nodeGrow?Grow(work.N,t[6],32):work.N;
                    int lc=leafGrow?Grow(work.L,l[2],4):work.L;
                    int pc=pairGrow?Grow(work.P,pairRequired,80):work.P;
                    Metrics.GrowthEvents.Add(new Growth{OldNodes=work.N,OldLeaves=work.L,OldPairs=work.P,
                        Nodes=n,Leaves=Math.Min(lc,n),Pairs=pc,RequiredNodes=t[6],RequiredLeaves=l[2],RequiredPairs=pairRequired});
                    AllocateWork(n,Math.Min(lc,n),pc);Metrics.Growths++;Submit(work,reverseOrder);return;
                }catch(Exception e){FenceFailedWork();Reject(e.Message);return;}
            }
            if(t[1]!=0 || t[5]!=1 || l[1]!=0 || v[0]!=0 || (withPairs && pairError!=0)){
                Reject($"GPU validation rejected tree={t[1]} leaf={l[1]} validation={v[0]} pairs={pairError}");return;
            }
            Metrics.NodeHighWater=Math.Max(Metrics.NodeHighWater,checked((int)t[0]));
            Metrics.LeafHighWater=Math.Max(Metrics.LeafHighWater,checked((int)l[0]));
            Metrics.PairHighWater=Math.Max(Metrics.PairHighWater,checked((int)pairCount));
            Metrics.UsedBytes=checked(32L*t[0]+4L*l[0]+80L*pairCount);
            var old=published;published=work;work=old;
            if(work!=null){retirement=AsyncGPUReadback.Request(work.State);retiring=true;}
            UpdateMemory();transaction.Stop();Metrics.TotalMs=transaction.Elapsed.TotalMilliseconds;
            Metrics.LastUpdateMs=Metrics.TotalMs;State=UpdateState.Published;
            Metrics.NodeCapacity=published.N;Metrics.LeafCapacity=published.L;Metrics.PairCapacity=published.P;
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            // Explicit teardown only. No blocking waits occur in Begin or Tick.
            if(pending)diagnosticRead.WaitForCompletion();
            if(retiring)retirement.WaitForCompletion();
            if(published!=null){var barrier=AsyncGPUReadback.Request(published.State);barrier.WaitForCompletion();}
            work?.Dispose();published?.Dispose();emptyNodes.Dispose();emptyState.Dispose();zoneHalf.Dispose();
        }
    }
}
