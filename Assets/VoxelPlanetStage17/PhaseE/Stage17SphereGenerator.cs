using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.PhaseC;

namespace VoxelPlanetStage17.PhaseE
{
    // The CPU schedules passes and reads diagnostics. All positions, ownership,
    // polygon decisions and indices are constructed by the compute shader.
    public sealed class Stage17SphereGenerator : IDisposable
    {
        sealed class Bank : IDisposable
        {
            public ComputeBuffer Vertices, Indices, Args;
            public Bank(int surface, int indices)
            {
                try {
                    Vertices=new ComputeBuffer(surface,16);
                    Indices=new ComputeBuffer(indices,4);
                    // D3D11 exposes an indirect-arguments buffer as a byte address UAV.
                    Args=new ComputeBuffer(4,4,ComputeBufferType.IndirectArguments);
                } catch { Dispose(); throw; }
            }
            public void Dispose() { Vertices?.Dispose(); Indices?.Dispose(); Args?.Dispose(); }
        }
        readonly ComputeShader shader;
        readonly int surfaceCapacity,indexCapacity;
        Bank published,work;
        ComputeBuffer map,marks,groups,surface,counts,state,keys,faults,baseVertices;
        int nodeCapacity,leafCapacity;
        bool busy,valid;
        public string Error { get; private set; }
        public string[] FaultRecords { get; private set; }=Array.Empty<string>();
        public uint SurfaceCount { get; private set; }
        public uint TriangleCount { get; private set; }
        public long AllocatedBytes { get; private set; }
        public long PeakBytes { get; private set; }
        public double DispatchMs { get; private set; }
        public double ReadbackMs { get; private set; }
        public double AllocationMs { get; private set; }
        public ComputeBuffer Vertices => valid?published.Vertices:null;
        public ComputeBuffer Indices => valid?published.Indices:null;
        public ComputeBuffer Args => valid?published.Args:null;
        public uint PublishedSurfaceCount { get; private set; }
        public uint PublishedTriangleCount { get; private set; }

        public Stage17SphereGenerator(ComputeShader shader,int surfaceCapacity=1048576,int indexCapacity=16777216)
        {
            this.shader=shader?shader:throw new ArgumentNullException(nameof(shader));
            if(surfaceCapacity<1 || indexCapacity<3 || indexCapacity>int.MaxValue/4)
                throw new ArgumentOutOfRangeException();
            this.surfaceCapacity=surfaceCapacity;this.indexCapacity=indexCapacity;
        }
        static int Groups(int n) => checked((int)(((long)n+255)/256));
        static ComputeBuffer Make(int n,int stride)
        {
            long bytes=checked((long)n*stride);
            if(n<1 || bytes>Math.Min(int.MaxValue,SystemInfo.maxGraphicsBufferSize))
                throw new InvalidOperationException($"Buffer request {n} x {stride} exceeds device limit");
            return new ComputeBuffer(n,stride);
        }
        void FreeScratch()
        {
            map?.Dispose();marks?.Dispose();groups?.Dispose();surface?.Dispose();counts?.Dispose();state?.Dispose();
            keys?.Dispose();faults?.Dispose();baseVertices?.Dispose();
            map=marks=groups=surface=counts=state=keys=faults=baseVertices=null;
        }
        void Ensure(int nodes,int leaves)
        {
            if(work==null){work=new Bank(surfaceCapacity,indexCapacity);published=new Bank(surfaceCapacity,indexCapacity);}
            if(nodes!=nodeCapacity || leaves!=leafCapacity){
                // Called only after the previous submission and its readback have completed.
                FreeScratch();nodeCapacity=nodes;leafCapacity=leaves;
                map=Make(nodes,4);marks=Make(leaves,4);
                groups=Make(Math.Max(Groups(leaves),Groups(surfaceCapacity)),4);
                surface=Make(surfaceCapacity,4);counts=Make(surfaceCapacity,4);state=Make(4,4);
                keys=Make(surfaceCapacity,16);faults=Make(16,4);baseVertices=Make(surfaceCapacity,16);
            }
            AllocatedBytes=checked(4L*nodes+4L*leaves+4L*Math.Max(Groups(leaves),Groups(surfaceCapacity))+
                40L*surfaceCapacity+80L+2L*(16L*surfaceCapacity+4L*indexCapacity+16));
            PeakBytes=Math.Max(PeakBytes,AllocatedBytes);
        }
        int K(string name) => shader.FindKernel(name);
        void B(int k,string name,ComputeBuffer b) => shader.SetBuffer(k,name,b);
        void Linear(int k,int count)
        {
            int total=Groups(count);
            for(int g=0;g<total;g+=4096){
                shader.SetInt("_Base",checked(g*256));
                shader.Dispatch(k,Math.Min(4096,total-g),1,1);
            }
        }
        public IEnumerator Build(StageC4DynamicCapacity tree)
        {
            if(busy)throw new InvalidOperationException("Mesh build already in flight");
            if(tree==null || tree.PublishedNodes==null)throw new ArgumentException("No published hierarchy");
            busy=true;Error=null;FaultRecords=Array.Empty<string>();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            try {
                Ensure(tree.PublishedNodeCapacity,tree.PublishedLeafCapacity);
                AllocationMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                state.SetData(new uint[4]);
                var initialFaults=new uint[16];for(int i=8;i<16;i++)initialFaults[i]=uint.MaxValue;
                faults.SetData(initialFaults);
                shader.SetInt("_NodeCapacity",nodeCapacity);shader.SetInt("_LeafCapacity",leafCapacity);
                shader.SetInt("_SurfaceCapacity",surfaceCapacity);shader.SetInt("_IndexCapacity",indexCapacity);
                shader.SetInt("_LeafGroups",Groups(leafCapacity));shader.SetInt("_SurfaceGroups",Groups(surfaceCapacity));
                int classify=K("ClassifySurface"),ss=K("ScanSurface"),scatter=K("ScatterSurface"),
                    vertices=K("BuildVertices"),smooth=K("SmoothVertices"),count=K("CountTriangles"),st=K("ScanTriangles"),
                    emit=K("EmitTriangles"),finish=K("Finish");
                B(classify,"_Nodes",tree.PublishedNodes);B(classify,"_TreeState",tree.PublishedState);
                B(classify,"_Leaves",tree.PublishedLeaves);B(classify,"_LeafState",tree.PublishedLeafState);
                B(classify,"_Map",map);B(classify,"_Marks",marks);B(classify,"_Groups",groups);B(classify,"_State",state);
                B(ss,"_Groups",groups);B(ss,"_State",state);
                B(scatter,"_Marks",marks);B(scatter,"_Groups",groups);B(scatter,"_Leaves",tree.PublishedLeaves);
                B(scatter,"_Surface",surface);B(scatter,"_Map",map);B(scatter,"_State",state);
                B(vertices,"_Nodes",tree.PublishedNodes);B(vertices,"_TreeState",tree.PublishedState);
                B(vertices,"_Surface",surface);B(vertices,"_BaseVertices",baseVertices);B(vertices,"_Vertices",work.Vertices);
                B(vertices,"_VertexKeys",keys);B(vertices,"_State",state);
                B(smooth,"_Nodes",tree.PublishedNodes);B(smooth,"_TreeState",tree.PublishedState);
                B(smooth,"_Surface",surface);B(smooth,"_Map",map);B(smooth,"_BaseVertices",baseVertices);
                B(smooth,"_Vertices",work.Vertices);B(smooth,"_State",state);
                foreach(int k in new[]{count,emit}){
                    B(k,"_Nodes",tree.PublishedNodes);B(k,"_TreeState",tree.PublishedState);
                    B(k,"_Map",map);B(k,"_Surface",surface);B(k,"_State",state);B(k,"_Groups",groups);
                    B(k,"_Vertices",work.Vertices);
                }
                foreach(int k in new[]{classify,ss,scatter,count,st,emit})B(k,"_Faults",faults);
                B(count,"_Counts",counts);B(st,"_Groups",groups);B(st,"_State",state);
                B(emit,"_Counts",counts);B(emit,"_Indices",work.Indices);
                B(finish,"_State",state);B(finish,"_Args",work.Args);
                Linear(classify,leafCapacity);shader.Dispatch(ss,1,1,1);Linear(scatter,leafCapacity);
                Linear(vertices,surfaceCapacity);Linear(smooth,surfaceCapacity);
                Linear(count,surfaceCapacity);shader.Dispatch(st,1,1,1);
                Linear(emit,surfaceCapacity);shader.Dispatch(finish,1,1,1);
                DispatchMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                var read=AsyncGPUReadback.Request(state);
                while(!read.done)yield return null;
                ReadbackMs=watch.Elapsed.TotalMilliseconds;
                if(read.hasError){Error="GPU mesh diagnostic readback failed";yield break;}
                var data=read.GetData<uint>();
                SurfaceCount=data[0];TriangleCount=data[1];
                if(data[2]!=0){
                    Error=$"GPU mesh rejected flags=0x{data[2]:x}, surface={data[0]}, triangles={data[1]}";
                    var fr=AsyncGPUReadback.Request(faults);while(!fr.done)yield return null;
                    if(!fr.hasError){
                        var f=fr.GetData<uint>();var records=new System.Collections.Generic.List<string>();
                        for(int slot=0;slot<8;slot++)if(f[slot]!=0){
                            uint node=f[8+slot];string box="unavailable";
                            if(node!=uint.MaxValue && node<tree.PublishedNodeCapacity){
                                var nr=AsyncGPUReadback.Request(tree.PublishedNodes,32,checked((int)node*32));
                                while(!nr.done)yield return null;
                                if(!nr.hasError){var n=nr.GetData<uint>();
                                    box=$"lattice=({n[0]},{n[1]},{n[2]}) L{n[3]} world=({n[0]*.5-512:F3},{n[1]*.5-512:F3},{n[2]*.5-512:F3})";}
                            }
                            records.Add($"bit={1<<slot} count={f[slot]} firstNode={node} {box}");
                        }
                        FaultRecords=records.ToArray();
                    }
                    yield break;
                }
                if(SurfaceCount==0 || TriangleCount==0 || SurfaceCount>surfaceCapacity || 3UL*TriangleCount>(ulong)indexCapacity){
                    Error="Invalid mesh counts";yield break;
                }
                // The caller must independently validate the work bank before publication.
            } finally {busy=false;}
        }
        public ComputeBuffer WorkVertices => work?.Vertices;
        public ComputeBuffer WorkIndices => work?.Indices;
        public ComputeBuffer WorkArgs => work?.Args;
        public ComputeBuffer WorkKeys => keys;
        public void Publish()
        {
            if(busy || Error!=null || SurfaceCount==0 || TriangleCount==0)
                throw new InvalidOperationException("No completed mesh");
            var old=published;published=work;work=old;valid=true;
            PublishedSurfaceCount=SurfaceCount;PublishedTriangleCount=TriangleCount;
        }
        public void Dispose()
        {
            FreeScratch();published?.Dispose();work?.Dispose();published=work=null;valid=false;
        }
    }
}
