using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.PhaseC;

namespace VoxelPlanetStage17.PhaseE3
{
    // The CPU schedules passes and reads diagnostics. All positions, ownership,
    // polygon decisions and indices are constructed by the compute shader.
    public sealed class Stage17E3Generator : IDisposable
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
        readonly bool diagnosticSmoothing,qefDiagnostics;
        Bank published,work;
        ComputeBuffer map,marks,groups,surface,counts,state,keys,faults,baseVertices,qefDiag;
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

        public Stage17E3Generator(ComputeShader shader,bool diagnosticSmoothing=false,bool qefDiagnostics=true,
            int surfaceCapacity=1048576,int indexCapacity=16777216,int qefSubdivision=2,bool approachB=false,bool approachD=false)
        {
            this.shader=shader?shader:throw new ArgumentNullException(nameof(shader));
            this.approachB=approachB;this.approachD=approachD;
            if(surfaceCapacity<1 || indexCapacity<3 || indexCapacity>int.MaxValue/4)
                throw new ArgumentOutOfRangeException();
            this.surfaceCapacity=surfaceCapacity;this.indexCapacity=indexCapacity;
            this.diagnosticSmoothing=diagnosticSmoothing;this.qefDiagnostics=qefDiagnostics;
            this.qefSubdivision=Math.Max(2,qefSubdivision);
        }
        readonly int qefSubdivision;
        readonly bool approachB,approachD;
        public int QefSubdivision => qefSubdivision;
        public bool ApproachB => approachB;
        public bool ApproachD => approachD;
        public string DebugState { get; private set; } = "";
        ComputeBuffer cellKeys,cellKeys2,cellVert,maxLevel,hashSlots;
        public bool DiagnosticSmoothing => diagnosticSmoothing;
        public bool QefDiagnosticsEnabled => qefDiagnostics;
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
            keys?.Dispose();faults?.Dispose();baseVertices?.Dispose();qefDiag?.Dispose();
            cellKeys?.Dispose();cellKeys2?.Dispose();cellVert?.Dispose();maxLevel?.Dispose();hashSlots?.Dispose();
            map=marks=groups=surface=counts=state=keys=faults=baseVertices=qefDiag=cellKeys=cellKeys2=cellVert=maxLevel=hashSlots=null;
        }
        void Ensure(int nodes,int leaves)
        {
            if(work==null){work=new Bank(surfaceCapacity,indexCapacity);published=new Bank(surfaceCapacity,indexCapacity);}
            if(nodes!=nodeCapacity || leaves!=leafCapacity){
                // Called only after the previous submission and its readback have completed.
                FreeScratch();nodeCapacity=nodes;leafCapacity=leaves;
                map=Make(nodes,4);marks=Make(leaves,4);
                groups=Make(Math.Max(Groups(leaves),Groups(surfaceCapacity)),4);
                surface=Make(surfaceCapacity,4);counts=Make(surfaceCapacity+Groups(surfaceCapacity),4);state=Make(4,4);
                keys=Make(surfaceCapacity,16);faults=Make(16,4);baseVertices=Make(surfaceCapacity,16);
                if(qefDiagnostics)qefDiag=Make(checked(surfaceCapacity*4),16);
                if(approachB || approachD){cellKeys=Make(surfaceCapacity,16);cellKeys2=Make(surfaceCapacity,16);cellVert=Make(surfaceCapacity,4);maxLevel=Make(1,4);hashSlots=Make(1<<21,4);}
            }
            AllocatedBytes=checked(4L*nodes+4L*leaves+4L*Math.Max(Groups(leaves),Groups(surfaceCapacity))+
                40L*surfaceCapacity+80L+2L*(16L*surfaceCapacity+4L*indexCapacity+16)+(qefDiagnostics?64L*surfaceCapacity:0L)+((approachB||approachD)?36L*surfaceCapacity:0L));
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
                if(approachB)maxLevel.SetData(new uint[1]{0});
                var initialFaults=new uint[16];for(int i=8;i<16;i++)initialFaults[i]=uint.MaxValue;
                faults.SetData(initialFaults);
                shader.SetInt("_NodeCapacity",nodeCapacity);shader.SetInt("_LeafCapacity",leafCapacity);
                shader.SetInt("_SurfaceCapacity",surfaceCapacity);shader.SetInt("_IndexCapacity",indexCapacity);
                shader.SetInt("_LeafGroups",Groups(leafCapacity));shader.SetInt("_SurfaceGroups",Groups(surfaceCapacity));
                shader.SetInt("_QefDiagnostics",qefDiagnostics?1:0);shader.SetInt("_QefSubdiv",qefSubdivision);
                if(approachB || approachD){
                    if(diagnosticSmoothing)throw new InvalidOperationException("Approach B/D does not support smoothing");
                    int clearh=K("ClearHash"),insh=K("InsertHash"),maxk=K("MaxSurfaceLevel"),exm=K("MarkExpansion"),exs=K("ScanExpansion"),exsc=K("ScatterExpansion"),excommit=K("CommitExpansion"),mu=K("MarkUnique"),mk=K("MarkLeaves"),sc=K("ScanCells"),sct=K("ScatterCells"),cc=K("ClassifyCells"),
                        scl=K("ScanClassified"),ss=K("ScatterSurface"),vertices=K("BuildVertices"),
                        diagnose=K("DiagnoseQef"),count=K("CountTriangles"),st=K("ScanTriangles"),
                        emit=K("EmitTriangles"),finish=K("Finish");
                    B(maxk,"_Nodes",tree.PublishedNodes);B(maxk,"_TreeState",tree.PublishedState);B(maxk,"_Leaves",tree.PublishedLeaves);B(maxk,"_LeafState",tree.PublishedLeafState);B(maxk,"_MaxLevel",maxLevel);
                    B(mk,"_Nodes",tree.PublishedNodes);B(mk,"_TreeState",tree.PublishedState);B(mk,"_MaxLevel",maxLevel);
                    B(mk,"_Leaves",tree.PublishedLeaves);B(mk,"_LeafState",tree.PublishedLeafState);
                    B(mk,"_Map",map);B(mk,"_Marks",marks);B(mk,"_Groups",groups);B(mk,"_State",state);B(mk,"_Faults",faults);
                    B(sc,"_Groups",groups);B(sc,"_State",state);B(sc,"_Faults",faults);
                    B(sct,"_Nodes",tree.PublishedNodes);B(sct,"_TreeState",tree.PublishedState);
                    B(sct,"_Leaves",tree.PublishedLeaves);B(sct,"_Marks",marks);B(sct,"_Groups",groups);
                    B(sct,"_Map",map);B(sct,"_CellKeys",cellKeys);B(sct,"_State",state);B(sct,"_Faults",faults);
                    B(cc,"_CellKeys",cellKeys);B(cc,"_CellVert",cellVert);B(cc,"_Marks",marks);
                    B(cc,"_Groups",groups);B(cc,"_State",state);B(cc,"_Faults",faults);
                    B(scl,"_Groups",groups);B(scl,"_State",state);B(scl,"_Faults",faults);
                    B(ss,"_Marks",marks);B(ss,"_Groups",groups);B(ss,"_Surface",surface);
                    B(ss,"_CellVert",cellVert);B(ss,"_State",state);B(ss,"_Faults",faults);
                    B(vertices,"_CellKeys",cellKeys);B(vertices,"_CellVert",cellVert);B(vertices,"_Surface",surface);
                    B(vertices,"_BaseVertices",baseVertices);B(vertices,"_Vertices",work.Vertices);
                    B(vertices,"_VertexKeys",keys);B(vertices,"_State",state);
                    if(qefDiagnostics){
                        B(diagnose,"_CellKeys",cellKeys);B(diagnose,"_Surface",surface);
                        B(diagnose,"_BaseVertices",baseVertices);B(diagnose,"_QefDiag",qefDiag);B(diagnose,"_State",state);
                    }
                    foreach(int k in new[]{count,emit}){
                        B(k,"_Nodes",tree.PublishedNodes);B(k,"_TreeState",tree.PublishedState);B(k,"_CellKeys",cellKeys);
                        B(k,"_CellVert",cellVert);B(k,"_Surface",surface);B(k,"_State",state);
                    }
                    foreach(int k in new[]{mk,sc,sct,cc,scl,ss,count,st,emit})B(k,"_Faults",faults);
                    B(count,"_Counts",counts);B(count,"_Groups",groups);B(count,"_HashSlots",hashSlots);B(st,"_Groups",groups);B(st,"_Counts",counts);B(st,"_State",state);
                    B(emit,"_Counts",counts);B(emit,"_Indices",work.Indices);B(emit,"_Vertices",work.Vertices);B(emit,"_HashSlots",hashSlots);
                    B(finish,"_State",state);B(finish,"_Args",work.Args);
                    B(exm,"_Marks",marks);B(exm,"_Groups",groups);B(exm,"_State",state);B(exm,"_MaxLevel",maxLevel);
                    B(exm,"_Nodes",tree.PublishedNodes);B(exm,"_TreeState",tree.PublishedState);
                    B(exs,"_Groups",groups);B(exs,"_State",state);
                    B(exsc,"_Marks",marks);B(exsc,"_Groups",groups);B(exsc,"_State",state);B(excommit,"_State",state);
                    Linear(maxk,leafCapacity);
                    var mlread=AsyncGPUReadback.Request(maxLevel);while(!mlread.done)yield return null;
                    if(mlread.hasError){Error="Max level readback failed";yield break;}
                    int maxLod=checked((int)mlread.GetData<uint>()[0]);
                    if(maxLod<5 || maxLod>13){Error="Invalid max surface LOD "+maxLod;yield break;}
                    if(maxLod>10)maxLod=10;
                    shader.SetInt("_MaxLod",maxLod);
                    if(approachD){shader.SetInt("_ExpansionMode",1);shader.SetInt("_MinExtractLod",5);shader.SetInt("_MaxExtractLod",maxLod);}
                    else {shader.SetInt("_ExpansionMode",0);shader.SetInt("_MinExtractLod",maxLod);shader.SetInt("_MaxExtractLod",maxLod);}
                    Linear(mk,leafCapacity);shader.Dispatch(sc,1,1,1);Linear(sct,leafCapacity);
                    B(clearh,"_HashSlots",hashSlots);B(insh,"_HashSlots",hashSlots);B(insh,"_State",state);
                    int expansionIterations=approachD?1:9;
                    for(int it=0;it<expansionIterations;it++){
                        B(exm,"_CellKeys",cellKeys);B(exm,"_CellKeysOut",cellKeys2);
                        B(exsc,"_CellKeys",cellKeys);B(exsc,"_CellKeysOut",cellKeys2);
                        Linear(exm,surfaceCapacity);shader.Dispatch(exs,1,1,1);Linear(exsc,surfaceCapacity);shader.Dispatch(excommit,1,1,1);
                        var swap=cellKeys;cellKeys=cellKeys2;cellKeys2=swap;
                    }
                    B(mu,"_CellKeys",cellKeys);B(mu,"_HashSlots",hashSlots);B(mu,"_Marks",marks);
                    B(mu,"_Groups",groups);B(mu,"_State",state);
                    B(exsc,"_CellKeys",cellKeys);B(exsc,"_CellKeysOut",cellKeys2);
                    Linear(clearh,1<<21);Linear(mu,surfaceCapacity);shader.Dispatch(exs,1,1,1);
                    Linear(exsc,surfaceCapacity);shader.Dispatch(excommit,1,1,1);
                    var uswap=cellKeys;cellKeys=cellKeys2;cellKeys2=uswap;
                    B(insh,"_CellKeys",cellKeys);
                    Linear(clearh,1<<21);Linear(insh,surfaceCapacity);
                    B(cc,"_CellKeys",cellKeys);B(vertices,"_CellKeys",cellKeys);B(count,"_CellKeys",cellKeys);B(emit,"_CellKeys",cellKeys);
                    Linear(cc,surfaceCapacity);shader.Dispatch(scl,1,1,1);Linear(ss,surfaceCapacity);
                    Linear(vertices,surfaceCapacity);
                    if(qefDiagnostics)Linear(diagnose,surfaceCapacity);
                    Linear(count,surfaceCapacity);shader.Dispatch(st,1,1,1);
                    Linear(emit,surfaceCapacity);shader.Dispatch(finish,1,1,1);
                } else {
                    int classify=K("ClassifySurface"),ss=K("ScanSurface"),scatter=K("ScatterSurface"),
                        vertices=K("BuildVertices"),diagnose=K("DiagnoseQef"),smooth=K("SmoothVertices"),count=K("CountTriangles"),st=K("ScanTriangles"),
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
                    if(qefDiagnostics){
                        B(diagnose,"_Nodes",tree.PublishedNodes);B(diagnose,"_TreeState",tree.PublishedState);
                        B(diagnose,"_Surface",surface);B(diagnose,"_BaseVertices",baseVertices);
                        B(diagnose,"_QefDiag",qefDiag);B(diagnose,"_State",state);
                    }
                    if(diagnosticSmoothing){
                        B(smooth,"_Nodes",tree.PublishedNodes);B(smooth,"_TreeState",tree.PublishedState);
                        B(smooth,"_Surface",surface);B(smooth,"_Map",map);B(smooth,"_BaseVertices",baseVertices);
                        B(smooth,"_Vertices",work.Vertices);B(smooth,"_State",state);
                    }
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
                    Linear(vertices,surfaceCapacity);
                    if(qefDiagnostics)Linear(diagnose,surfaceCapacity);
                    if(diagnosticSmoothing)Linear(smooth,surfaceCapacity);
                    Linear(count,surfaceCapacity);shader.Dispatch(st,1,1,1);
                    Linear(emit,surfaceCapacity);shader.Dispatch(finish,1,1,1);
                }
                DispatchMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                var read=AsyncGPUReadback.Request(state);
                while(!read.done)yield return null;
                ReadbackMs=watch.Elapsed.TotalMilliseconds;
                if(read.hasError){Error="GPU mesh diagnostic readback failed";yield break;}
                var data=read.GetData<uint>().ToArray();
                SurfaceCount=data[0];TriangleCount=data[1];
                if(data[2]!=0){
                    Error=$"GPU mesh rejected flags=0x{data[2]:x}, surface={data[0]}, triangles={data[1]}";
                    var fr=AsyncGPUReadback.Request(faults);while(!fr.done)yield return null;
                    if(!fr.hasError){
                        var f=fr.GetData<uint>().ToArray();var records=new System.Collections.Generic.List<string>();
                        for(int slot=0;slot<8;slot++)if(f[slot]!=0){
                            uint node=f[8+slot];string box="unavailable";
                            if(node!=uint.MaxValue && node<tree.PublishedNodeCapacity){
                                var nr=AsyncGPUReadback.Request(tree.PublishedNodes,32,checked((int)node*32));
                                while(!nr.done)yield return null;
                                if(!nr.hasError){var n=nr.GetData<uint>().ToArray();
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
        public ComputeBuffer WorkBaseVertices => baseVertices;
        public ComputeBuffer WorkQefDiag => qefDiag;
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
