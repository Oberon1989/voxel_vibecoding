using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetStage17.Stage18
{
    // The CPU schedules passes and reads diagnostics. All positions, ownership,
    // polygon decisions and indices are constructed by the compute shader.
    public sealed class Stage18Generator : IDisposable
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
        ComputeBuffer map,marks,groups,surface,counts,state,keys,faults,baseVertices,qefDiag,refineStats;
        bool localRefinement=true;
        int localRefinePasses=3;
        string refineTrace="";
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

        public Stage18Generator(ComputeShader shader,bool diagnosticSmoothing=false,bool qefDiagnostics=true,
            int surfaceCapacity=1048576,int indexCapacity=16777216,int qefSubdivision=2,bool approachB=false,bool approachD=false,bool approachE=false)
        {
            this.shader=shader?shader:throw new ArgumentNullException(nameof(shader));
            this.approachB=approachB;this.approachD=approachD;this.approachE=approachE;
            if(surfaceCapacity<1 || indexCapacity<3 || indexCapacity>int.MaxValue/4)
                throw new ArgumentOutOfRangeException();
            this.surfaceCapacity=surfaceCapacity;this.indexCapacity=indexCapacity;
            this.diagnosticSmoothing=diagnosticSmoothing;this.qefDiagnostics=qefDiagnostics;
            this.qefSubdivision=Math.Max(2,qefSubdivision);
        }
        readonly int qefSubdivision;
        readonly bool approachB,approachD,approachE;
        public struct DensityComponent
        {
            public float amplitude; // world units
            public Vector3 k;       // world-space wave vector (rad / world unit)
            public float phase;     // radians
        }
        DensityComponent[] densityComponents;
        // Diagnostic experiment hook: the same density field parameters are
        // uploaded as shader globals for every kernel and every LOD.
        public void SetDensityField(DensityComponent[] components)
        {
            if(components==null || components.Length==0){densityComponents=null;return;}
            if(components.Length>3)throw new ArgumentException("At most 3 sinusoidal components are supported");
            densityComponents=(DensityComponent[])components.Clone();
        }
        void ApplyDensityUniforms()
        {
            int n=densityComponents?.Length??0;
            shader.SetInt("_FieldMode",n>0?1:0);
            shader.SetInt("_NoiseCount",n);
            for(int i=0;i<3;i++){
                float amp=0,phase=0;Vector3 k=Vector3.zero;
                if(i<n){amp=densityComponents[i].amplitude;k=densityComponents[i].k;phase=densityComponents[i].phase;}
                shader.SetFloat("_NoiseAmp"+i,amp);
                shader.SetFloat("_NoisePhase"+i,phase);
                shader.SetVector("_NoiseK"+i,new Vector4(k.x,k.y,k.z,0f));
            }
            shader.SetInt("_RefineMode",(approachE && n>0)?1:0);
        }
        public int QefSubdivision => qefSubdivision;
        public bool ApproachB => approachB;
        public bool ApproachD => approachD;
        public bool ApproachE => approachE;
        public string DebugState { get; private set; } = "";
        public uint FallbackTotal { get; private set; }
        public uint FallbackInternal { get; private set; }
        public uint FallbackFine { get; private set; }
        public uint FallbackFaceRep { get; private set; }
        public uint FallbackNoActive { get; private set; }
        public uint RefineCandidates { get; private set; }
        public uint RefinedCells { get; private set; }
        public uint RefineRejectedCoarser { get; private set; }
        public uint RefineRejectedMaxLevel { get; private set; }
        public uint RefineChildren { get; private set; }
        public uint RefineBalanceSplits { get; private set; }
        public bool RefineCapacityRejected { get; private set; }
        public int RefineRestoreCount { get; private set; }
        public bool LocalRefinement { get => localRefinement; }
        public int LocalRefinePasses { get => localRefinePasses; }
        public void SetLocalRefinement(bool enabled,int passes=3) { localRefinement=enabled;localRefinePasses=Math.Max(1,Math.Min(8,passes)); }
        ComputeBuffer cellKeys,cellKeys2,cellVert,maxLevel,hashSlots,refineBackup;
        ComputeBuffer meta,vertexOwner,transCells,transCounts,transEdges,capCounts,capWork,polyBuf;
        const int TransCapacity=65536, EdgeStride=32;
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
            keys?.Dispose();faults?.Dispose();baseVertices?.Dispose();qefDiag?.Dispose();refineStats?.Dispose();
            cellKeys?.Dispose();cellKeys2?.Dispose();cellVert?.Dispose();maxLevel?.Dispose();hashSlots?.Dispose();refineBackup?.Dispose();
            meta?.Dispose();vertexOwner?.Dispose();transCells?.Dispose();transCounts?.Dispose();transEdges?.Dispose();capCounts?.Dispose();capWork?.Dispose();polyBuf?.Dispose();
            map=marks=groups=surface=counts=state=keys=faults=baseVertices=qefDiag=refineStats=cellKeys=cellKeys2=cellVert=maxLevel=hashSlots=refineBackup=null;
            meta=vertexOwner=transCells=transCounts=transEdges=capCounts=capWork=polyBuf=null;
        }
        void Ensure(int nodes,int leaves)
        {
            if(work==null){work=new Bank(surfaceCapacity,indexCapacity);published=new Bank(surfaceCapacity,indexCapacity);}
            if(nodes!=nodeCapacity || leaves!=leafCapacity){
                // Called only after the previous submission and its readback have completed.
                FreeScratch();nodeCapacity=nodes;leafCapacity=leaves;
                map=Make(nodes,4);marks=Make(leaves,4);
                groups=Make(Math.Max(Groups(leaves),Groups(surfaceCapacity)),4);
                surface=Make(surfaceCapacity,4);counts=Make(surfaceCapacity+Groups(surfaceCapacity),4);state=Make(16,4);
                keys=Make(surfaceCapacity,16);faults=Make(16,4);baseVertices=Make(surfaceCapacity,16);
                if(qefDiagnostics)qefDiag=Make(checked(surfaceCapacity*4),16);
                if(approachB || approachD || approachE){cellKeys=Make(surfaceCapacity,16);cellKeys2=Make(surfaceCapacity,16);cellVert=Make(surfaceCapacity,4);maxLevel=Make(1,4);hashSlots=Make(1<<21,4);}
                if(approachE){
                    refineStats=Make(8,4);refineBackup=Make(surfaceCapacity,16);
                    meta=Make(surfaceCapacity,16);vertexOwner=Make(surfaceCapacity,4);
                    transCells=Make(TransCapacity,4);transCounts=Make(TransCapacity,4);
                    transEdges=Make(checked(TransCapacity*EdgeStride),8);
                    capCounts=Make(TransCapacity+Groups(TransCapacity),4);
                    capWork=Make(checked(TransCapacity*EdgeStride),8);
                    polyBuf=Make(checked(surfaceCapacity*8),4);
                }
            }
            AllocatedBytes=checked(4L*nodes+4L*leaves+4L*Math.Max(Groups(leaves),Groups(surfaceCapacity))+
                40L*surfaceCapacity+80L+2L*(16L*surfaceCapacity+4L*indexCapacity+16)+(qefDiagnostics?64L*surfaceCapacity:0L)+((approachB||approachD||approachE)?36L*surfaceCapacity:0L)+(approachE?16L*surfaceCapacity:0L)+
                (approachE?checked(52L*surfaceCapacity+32L+12L*TransCapacity+16L*TransCapacity*EdgeStride+4L*Groups(TransCapacity)):0L));
            PeakBytes=Math.Max(PeakBytes,AllocatedBytes);
        }
        int K(string name) => shader.FindKernel(name);
        void B(int k,string name,ComputeBuffer b){ if(k<0)return; shader.SetBuffer(k,name,b); }
        void Linear(int k,int count)
        {
            int total=Groups(count);
            for(int g=0;g<total;g+=4096){
                shader.SetInt("_Base",checked(g*256));
                shader.Dispatch(k,Math.Min(4096,total-g),1,1);
            }
        }
        public IEnumerator Build(Stage18DynamicCapacity tree)
        {
            if(busy)throw new InvalidOperationException("Mesh build already in flight");
            if(tree==null || tree.PublishedNodes==null)throw new ArgumentException("No published hierarchy");
            busy=true;Error=null;FaultRecords=Array.Empty<string>();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            bool refEligible=false;
            try {
                Ensure(tree.PublishedNodeCapacity,tree.PublishedLeafCapacity);
                AllocationMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
                state.SetData(new uint[16]);
                if(approachB)maxLevel.SetData(new uint[1]{0});
                if(refineStats!=null)refineStats.SetData(new uint[8]);
                RefineCandidates=RefinedCells=RefineRejectedCoarser=RefineRejectedMaxLevel=RefineChildren=RefineBalanceSplits=0;RefineCapacityRejected=false;RefineRestoreCount=0;refineTrace="";
                var initialFaults=new uint[16];for(int i=8;i<16;i++)initialFaults[i]=uint.MaxValue;
                faults.SetData(initialFaults);
                shader.SetInt("_NodeCapacity",nodeCapacity);shader.SetInt("_LeafCapacity",leafCapacity);
                shader.SetInt("_SurfaceCapacity",surfaceCapacity);shader.SetInt("_IndexCapacity",indexCapacity);
                shader.SetInt("_LeafGroups",Groups(leafCapacity));shader.SetInt("_SurfaceGroups",Groups(surfaceCapacity));
                shader.SetInt("_QefDiagnostics",qefDiagnostics?1:0);shader.SetInt("_QefSubdiv",qefSubdivision);
                ApplyDensityUniforms();
                if(approachB || approachD || approachE){
                    if(diagnosticSmoothing)throw new InvalidOperationException("Approach B/D/E does not support smoothing");
                    int clearh=K("ClearHash"),insh=K("InsertHash"),maxk=K("MaxSurfaceLevel"),exm=K("MarkExpansion"),exs=K("ScanExpansion"),exsc=K("ScatterExpansion"),excommit=K("CommitExpansion"),mu=K("MarkUnique"),mk=K("MarkLeaves"),sc=K("ScanCells"),sct=K("ScatterCells"),cc=K("ClassifyCells"),
                        scl=K("ScanClassified"),ss=K("ScatterSurface"),vertices=K("BuildVertices"),
                        diagnose=K("DiagnoseQef"),count=approachE?-1:K("CountTriangles"),st=approachE?-1:K("ScanTriangles"),
                        emit=approachE?-1:K("EmitTriangles"),finish=approachE?-1:K("Finish");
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
                    if(maxLod<5 || maxLod>14){Error="Invalid max surface LOD "+maxLod;yield break;}
                    if(maxLod>10 && !approachE)maxLod=10;
                    shader.SetInt("_MaxLod",maxLod);
                    yield return null;
                    refEligible=approachE && localRefinement && densityComponents!=null && densityComponents.Length>0;
                    int extractMax=refEligible?Math.Min(14,maxLod+Math.Max(1,localRefinePasses)):maxLod;
                    if(approachD || approachE){shader.SetInt("_ExpansionMode",1);shader.SetInt("_MinExtractLod",5);shader.SetInt("_MaxExtractLod",extractMax);}
                    else {shader.SetInt("_ExpansionMode",0);shader.SetInt("_MinExtractLod",maxLod);shader.SetInt("_MaxExtractLod",maxLod);}
                    Linear(mk,leafCapacity);shader.Dispatch(sc,1,1,1);Linear(sct,leafCapacity);
                    B(clearh,"_HashSlots",hashSlots);B(insh,"_HashSlots",hashSlots);B(insh,"_State",state);
                    int expansionIterations=(approachD||approachE)?1:9;
                    for(int it=0;it<expansionIterations;it++){
                        B(exm,"_CellKeys",cellKeys);B(exm,"_CellKeysOut",cellKeys2);
                        B(exsc,"_CellKeys",cellKeys);B(exsc,"_CellKeysOut",cellKeys2);
                        Linear(exm,surfaceCapacity);shader.Dispatch(exs,1,1,1);Linear(exsc,surfaceCapacity);shader.Dispatch(excommit,1,1,1);
                        var swap=cellKeys;cellKeys=cellKeys2;cellKeys2=swap;
                    }
                    yield return null;
                    B(mu,"_CellKeys",cellKeys);B(mu,"_HashSlots",hashSlots);B(mu,"_Marks",marks);
                    B(mu,"_Groups",groups);B(mu,"_State",state);
                    B(exsc,"_CellKeys",cellKeys);B(exsc,"_CellKeysOut",cellKeys2);
                    Linear(clearh,1<<21);Linear(mu,surfaceCapacity);shader.Dispatch(exs,1,1,1);
                    Linear(exsc,surfaceCapacity);shader.Dispatch(excommit,1,1,1);
                    var uswap=cellKeys;cellKeys=cellKeys2;cellKeys2=uswap;
                    B(insh,"_CellKeys",cellKeys);
                    Linear(clearh,1<<21);Linear(insh,surfaceCapacity);
                    if(refEligible){
                        int mr=K("MarkRefine"), pr=K("PropagateRefine"), rc=K("RecountRefine"), cp=K("CopyRefineBackup"), rst=K("RestoreRefineState"), scr=K("ScanRefine"), sr=K("ScatterRefine");
                        var oread=AsyncGPUReadback.Request(state,16,0);while(!oread.done)yield return null;
                        if(oread.hasError){Error="GPU refinement original-count readback failed";yield break;}
                        uint refineOriginalCount=oread.GetData<uint>()[3];
                        int refineKeyLimit=Math.Max(1,surfaceCapacity*3/4);
                        B(cp,"_CellKeys",cellKeys);B(cp,"_CellKeysOut",refineBackup);Linear(cp,surfaceCapacity);
                        bool refineAborted=false;
                        for(int rp=0;rp<localRefinePasses;rp++){
                            B(mr,"_CellKeys",cellKeys);
                            B(mr,"_Marks",marks);B(mr,"_Groups",groups);B(mr,"_State",state);B(mr,"_RefineStats",refineStats);
                            Linear(mr,surfaceCapacity);
                            B(scr,"_Groups",groups);B(scr,"_State",state);shader.Dispatch(scr,1,1,1);
                            var preRead=AsyncGPUReadback.Request(state,16,0);
                            while(!preRead.done)yield return null;
                            if(preRead.hasError){Error="GPU refinement capacity readback failed";yield break;}
                            uint preCellCount=preRead.GetData<uint>()[1];
                            if(preCellCount>(uint)refineKeyLimit){RefineCapacityRejected=true;refineAborted=true;refineTrace+="p"+rp+":"+preCellCount+">lim(pre) ";break;}
                            B(pr,"_CellKeysRO",cellKeys);B(pr,"_HashSlotsRO",hashSlots);
                            B(pr,"_Marks",marks);B(pr,"_State",state);B(pr,"_RefineStats",refineStats);
                            for(int pi=0;pi<9;pi++){shader.SetInt("_RefineIteration",pi);Linear(pr,surfaceCapacity);}
                            B(rc,"_Marks",marks);B(rc,"_Groups",groups);B(rc,"_State",state);
                            Linear(rc,surfaceCapacity);
                            B(scr,"_Groups",groups);B(scr,"_State",state);shader.Dispatch(scr,1,1,1);
                            var capRead=AsyncGPUReadback.Request(state,16,0);
                            while(!capRead.done)yield return null;
                            if(capRead.hasError){Error="GPU refinement capacity readback failed";yield break;}
                            uint newCellCount=capRead.GetData<uint>()[1];
                            refineTrace+="p"+rp+":"+newCellCount+"/s"+capRead.GetData<uint>()[3]+" ";
                            if(newCellCount>(uint)refineKeyLimit){RefineCapacityRejected=true;refineAborted=true;break;}
                            B(sr,"_CellKeys",cellKeys);B(sr,"_CellKeysOut",cellKeys2);
                            B(sr,"_Marks",marks);B(sr,"_Groups",groups);B(sr,"_State",state);B(sr,"_RefineStats",refineStats);
                            Linear(sr,surfaceCapacity);shader.Dispatch(excommit,1,1,1);
                            var rswap=cellKeys;cellKeys=cellKeys2;cellKeys2=rswap;
                            B(insh,"_CellKeys",cellKeys);
                            Linear(clearh,1<<21);Linear(insh,surfaceCapacity);
                        }
                        if(refineAborted){
                            B(cp,"_CellKeys",refineBackup);B(cp,"_CellKeysOut",cellKeys);Linear(cp,checked((int)refineOriginalCount));
                            shader.SetInt("_RestoreCellCount",checked((int)refineOriginalCount));
                            B(rst,"_State",state);shader.Dispatch(rst,1,1,1);
                            B(insh,"_CellKeys",cellKeys);Linear(clearh,1<<21);Linear(insh,surfaceCapacity);
                            RefineRestoreCount++;
                        }
                    }
                    yield return null;
                    B(cc,"_CellKeys",cellKeys);B(vertices,"_CellKeys",cellKeys);B(count,"_CellKeys",cellKeys);B(emit,"_CellKeys",cellKeys);
                    Linear(cc,surfaceCapacity);shader.Dispatch(scl,1,1,1);Linear(ss,surfaceCapacity);
                    Linear(vertices,surfaceCapacity);
                    if(qefDiagnostics)Linear(diagnose,surfaceCapacity);
                    if(approachE){
                        yield return null;
                        int prep=K("PrepareMeta"),bm=K("BuildMetaCount"),so=K("ScanOctants"),ao=K("AssignOctants"),
                            mt=K("MarkTrans"),str=K("ScanTrans"),at=K("AssignTrans"),ct=K("ClearTrans"),collect=K("CollectTransitions"),
                            cseam=K("CountSeam"),sseam=K("ScanSeam"),eseam=K("EmitSeam"),
                            ccaps=K("CountCaps"),scaps=K("ScanCapGroups"),ecaps=K("EmitCaps"),finE=K("FinishE");
                        shader.SetInt("_TransCapacity",TransCapacity);shader.SetInt("_EdgeStride",EdgeStride);
                        B(prep,"_State",state);shader.Dispatch(prep,1,1,1);
                        B(bm,"_State",state);B(bm,"_Meta",meta);B(bm,"_Counts",counts);B(bm,"_Groups",groups);
                        B(bm,"_CellKeysRO",cellKeys);B(bm,"_SurfaceRO",surface);B(bm,"_VerticesRO",work.Vertices);B(bm,"_HashSlotsRO",hashSlots);
                        Linear(bm,surfaceCapacity);
                        B(so,"_State",state);B(so,"_Counts",counts);B(so,"_GroupsRO",groups);shader.Dispatch(so,1,1,1);
                        B(ao,"_Meta",meta);B(ao,"_State",state);B(ao,"_Vertices",work.Vertices);B(ao,"_VertexKeys",keys);B(ao,"_VertexOwner",vertexOwner);
                        B(ao,"_CountsRO",counts);B(ao,"_CellKeysRO",cellKeys);B(ao,"_SurfaceRO",surface);Linear(ao,surfaceCapacity);
                        B(mt,"_MetaRO",meta);B(mt,"_State",state);B(mt,"_Counts",counts);B(mt,"_Groups",groups);Linear(mt,surfaceCapacity);
                        B(str,"_State",state);B(str,"_Counts",counts);B(str,"_GroupsRO",groups);shader.Dispatch(str,1,1,1);
                        B(at,"_Meta",meta);B(at,"_State",state);B(at,"_TransCells",transCells);B(at,"_CountsRO",counts);Linear(at,surfaceCapacity);
                        B(ct,"_State",state);B(ct,"_TransCounts",transCounts);Linear(ct,TransCapacity);
                        B(collect,"_State",state);B(collect,"_TransCounts",transCounts);B(collect,"_TransEdges",transEdges);
                        B(collect,"_CellKeysRO",cellKeys);B(collect,"_CellVertRO",cellVert);B(collect,"_SurfaceRO",surface);
                        B(collect,"_MetaRO",meta);B(collect,"_VertexOwnerRO",vertexOwner);B(collect,"_HashSlotsRO",hashSlots);B(collect,"_PolyBuf",polyBuf);
                        Linear(collect,surfaceCapacity);
                        B(cseam,"_State",state);B(cseam,"_Counts",counts);B(cseam,"_Groups",groups);
                        B(cseam,"_CellKeysRO",cellKeys);B(cseam,"_CellVertRO",cellVert);B(cseam,"_SurfaceRO",surface);
                        B(cseam,"_MetaRO",meta);B(cseam,"_VertexOwnerRO",vertexOwner);B(cseam,"_HashSlotsRO",hashSlots);B(cseam,"_PolyBuf",polyBuf);
                        Linear(cseam,surfaceCapacity);
                        B(sseam,"_State",state);B(sseam,"_Counts",counts);B(sseam,"_GroupsRO",groups);shader.Dispatch(sseam,1,1,1);
                        B(eseam,"_State",state);B(eseam,"_Indices",work.Indices);B(eseam,"_CountsRO",counts);
                        B(eseam,"_CellKeysRO",cellKeys);B(eseam,"_CellVertRO",cellVert);B(eseam,"_SurfaceRO",surface);
                        B(eseam,"_MetaRO",meta);B(eseam,"_VertexOwnerRO",vertexOwner);B(eseam,"_HashSlotsRO",hashSlots);B(eseam,"_VerticesRO",work.Vertices);B(eseam,"_PolyBuf",polyBuf);
                        Linear(eseam,surfaceCapacity);
                        B(ccaps,"_State",state);B(ccaps,"_CapCounts",capCounts);B(ccaps,"_CapWork",capWork);B(ccaps,"_Groups",groups);
                        B(ccaps,"_TransCountsRO",transCounts);B(ccaps,"_TransEdgesRO",transEdges);Linear(ccaps,TransCapacity);
                        B(scaps,"_State",state);B(scaps,"_CapCounts",capCounts);B(scaps,"_GroupsRO",groups);shader.Dispatch(scaps,1,1,1);
                        B(ecaps,"_State",state);B(ecaps,"_Indices",work.Indices);B(ecaps,"_CapCountsRO",capCounts);
                        B(ecaps,"_TransCountsRO",transCounts);B(ecaps,"_CapWorkRO",capWork);B(ecaps,"_VerticesRO",work.Vertices);
                        Linear(ecaps,TransCapacity);
                        B(finE,"_State",state);B(finE,"_Args",work.Args);shader.Dispatch(finE,1,1,1);
                        yield return null;
                    } else {
                        Linear(count,surfaceCapacity);shader.Dispatch(st,1,1,1);
                        Linear(emit,surfaceCapacity);shader.Dispatch(finish,1,1,1);
                    }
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
                if(read.hasError){Error="GPU mesh diagnostic readback failed";yield break;}
                var data=read.GetData<uint>().ToArray();
                if(refineStats!=null && refEligible){
                    var rread=AsyncGPUReadback.Request(refineStats);
                    while(!rread.done)yield return null;
                    if(!rread.hasError){var rs=rread.GetData<uint>();if(rs.Length>=5){RefineCandidates=rs[0];RefinedCells=rs[1];RefineRejectedCoarser=rs[2];RefineRejectedMaxLevel=rs[3];RefineChildren=rs[4];if(rs.Length>=7)RefineBalanceSplits=rs[6];}}
                }
                ReadbackMs=watch.Elapsed.TotalMilliseconds;
                SurfaceCount=data[0];TriangleCount=data[1];CellKeyCount=data[3];
                DebugState=$"state=[{string.Join(",",data)}]";
                if(refineTrace.Length>0)DebugState+=" trace=["+refineTrace.Trim()+"]";
                FallbackTotal=data.Length>11?data[11]:0u;
                FallbackInternal=data.Length>12?data[12]:0u;
                FallbackFine=data.Length>13?data[13]:0u;
                FallbackFaceRep=data.Length>14?data[14]:0u;
                FallbackNoActive=data.Length>15?data[15]:0u;
                if(data[2]!=0){
                    Error=$"GPU mesh rejected flags=0x{data[2]:x}, surface={data[0]}, triangles={data[1]} {DebugState}";
                    var fr=AsyncGPUReadback.Request(faults);while(!fr.done)yield return null;
                    if(!fr.hasError){
                        var f=fr.GetData<uint>().ToArray();var records=new System.Collections.Generic.List<string>();
                        for(int slot=0;slot<8;slot++)if(f[slot]!=0){
                            uint node=f[8+slot];string box="unavailable";
                            if(node!=uint.MaxValue && node<tree.PublishedNodeCapacity){
                                var nr=AsyncGPUReadback.Request(tree.PublishedNodes,32,checked((int)node*32));
                                while(!nr.done)yield return null;
                                if(!nr.hasError){var n=nr.GetData<uint>().ToArray();
                                    box=$"lattice=({n[0]},{n[1]},{n[2]}) L{n[3]} world=({n[0]*.25-512:F3},{n[1]*.25-512:F3},{n[2]*.25-512:F3})";}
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
        public ComputeBuffer WorkCellKeys => cellKeys;
        public uint CellKeyCount { get; private set; }
        public ComputeBuffer WorkBaseVertices => baseVertices;
        public ComputeBuffer WorkQefDiag => qefDiag;
        // Diagnostic-only dump of the completed work state for independent CPU
        // offline analysis. It does not feed any data back into production.
        public IEnumerator DumpWorkState(string path)
        {
            if(busy || Error!=null || state==null || work==null || keys==null || cellKeys==null || meta==null || surface==null) yield break;
            var sr=AsyncGPUReadback.Request(state);while(!sr.done)yield return null;
            if(sr.hasError)yield break;
            uint[] st=sr.GetData<uint>().ToArray();yield return null;
            int cellCount=checked((int)st[3]),surfaceC=checked((int)st[4]),vertCount=checked((int)st[0]),idxCount=checked((int)(3u*st[1]));
            using(var fs=new FileStream(path,FileMode.Create,FileAccess.Write))
            using(var bw=new BinaryWriter(fs))
            {
                foreach(uint v in st)bw.Write(v);
                bw.Write(cellCount);bw.Write(surfaceC);bw.Write(vertCount);bw.Write(idxCount);
                var cr=AsyncGPUReadback.Request(cellKeys,checked(cellCount*16),0);while(!cr.done)yield return null;
                if(cr.hasError){bw.Write(-1);yield break;}
                var ck=cr.GetData<uint>().ToArray();bw.Write(ck.Length);foreach(uint v in ck)bw.Write(v);yield return null;
                var sr2=AsyncGPUReadback.Request(surface,checked(surfaceC*4),0);while(!sr2.done)yield return null;
                if(sr2.hasError){bw.Write(-1);yield break;}
                var su=sr2.GetData<uint>().ToArray();bw.Write(su.Length);foreach(uint v in su)bw.Write(v);yield return null;
                var mr=AsyncGPUReadback.Request(meta,checked(surfaceC*16),0);while(!mr.done)yield return null;
                if(mr.hasError){bw.Write(-1);yield break;}
                var me=mr.GetData<uint>().ToArray();bw.Write(me.Length);foreach(uint v in me)bw.Write(v);yield return null;
                var vr=AsyncGPUReadback.Request(cellVert,checked(cellCount*4),0);while(!vr.done)yield return null;
                if(vr.hasError){bw.Write(-1);yield break;}
                var cv=vr.GetData<uint>().ToArray();bw.Write(cv.Length);foreach(uint v in cv)bw.Write(v);yield return null;
                var or=AsyncGPUReadback.Request(vertexOwner,checked(vertCount*4),0);while(!or.done)yield return null;
                if(or.hasError){bw.Write(-1);yield break;}
                var vo=or.GetData<uint>().ToArray();bw.Write(vo.Length);foreach(uint v in vo)bw.Write(v);yield return null;
                var wr=AsyncGPUReadback.Request(work.Vertices,checked(vertCount*16),0);while(!wr.done)yield return null;
                if(wr.hasError){bw.Write(-1);yield break;}
                var vv=wr.GetData<Vector4>().ToArray();bw.Write(vv.Length);foreach(var v in vv){bw.Write(v.x);bw.Write(v.y);bw.Write(v.z);bw.Write(v.w);}yield return null;
                var kr=AsyncGPUReadback.Request(keys,checked(vertCount*16),0);while(!kr.done)yield return null;
                if(kr.hasError){bw.Write(-1);yield break;}
                var kk=kr.GetData<Stage18Validator.Box>().ToArray();bw.Write(kk.Length);foreach(var k in kk){bw.Write(k.x);bw.Write(k.y);bw.Write(k.z);bw.Write(k.level);}yield return null;
                var ir=AsyncGPUReadback.Request(work.Indices,checked(idxCount*4),0);while(!ir.done)yield return null;
                if(ir.hasError){bw.Write(-1);yield break;}
                var ix=ir.GetData<uint>().ToArray();bw.Write(ix.Length);foreach(uint v in ix)bw.Write(v);yield return null;
                var hr=AsyncGPUReadback.Request(hashSlots);while(!hr.done)yield return null;
                if(hr.hasError){bw.Write(-1);yield break;}
                var hs=hr.GetData<uint>().ToArray();bw.Write(hs.Length);foreach(uint v in hs)bw.Write(v);
            }
        }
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
