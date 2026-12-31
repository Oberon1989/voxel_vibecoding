using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetStage17.Stage18
{
    // Stage 18 L14 local adaptive validation harness. CPU code only schedules
    // dispatches, reads diagnostics, validates emitted GPU geometry and renders.
    public sealed class Stage18Demo : MonoBehaviour
    {
        const string EvidenceRoot="C:/unitydev/voxel/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage18/Evidence";
        const int SurfaceCapacity=1048576,IndexCapacity=16777216,TransCapacity=65536;
        Stage18DynamicCapacity tree;
        Stage18Generator mesh;
        Stage18CubeLodGpuDiagnostics cubeDiag;
        Camera camera;
        Material material;
        CommandBuffer draw;
        RenderTexture target;
        Stage18CubeLodPolicy defaultPolicy;
        int cubeCells=32,cubeHysteresis=1,processId,step,shotNumber;
        bool ready,done,failed;
        string output,error;
        Vector3 playerPosition;
        public bool Done=>done;
        public bool Failed=>failed;
        public string Error=>error;
        public bool Ready=>ready;

        [Serializable] sealed class SampleRecord
        {
            public string test,phase,utc,geometryHash,hierarchySHA256,activeLevels;
            public int step,processId,index,refined,coarsened,growths;
            public Vector3 playerPosition;
            public uint vertices,triangles;
            public uint[] leaves;
            public int[] vertexLevels;
            public int transitionTriangles,regularTriangles,distinctOutputLevels;
            public bool l14Present,l14Local,l13L14TransitionPresent,adaptiveMixed;
            public double l14VertexFraction;
            public bool validationPassed;
            public int boundaryEdges,nonManifoldEdges,windingConflicts,flippedTriangles,degenerateTriangles,
                duplicateTriangles,invalidVertexIndices,missingRaySamples,components,euler;
            public Stage18Validator.Result validation;
            public Stage18CubeLodDiagnostics cubeLod;
            public int nodeCapacity,leafCapacity,nodeHighWater,leafHighWater,surfaceCapacity,indexCapacity;
            public long hierarchyBytes,peakHierarchyBytes,meshBytes,peakMeshBytes,budgetBytes;
            public uint nearestActiveFallbackTotal,refineCandidates,refinedCells,refineRejectedMaxLevel,refinedChildren;
            public bool refineCapacityRejected;
            public int refineRestoreCount;
            public double meshDispatchMs,treeDispatchMs;
            public bool gpuTimestampsAvailable;
        }
        [Serializable] sealed class DensityRecord
        {
            public string id,description,geometryHash,activeLevels,error;
            public int step,processId;
            public float h,minLambdaOverH,maxAmplitudeOverH;
            public uint vertices,triangles,refineCandidates,refinedCells,refineRejectedMaxLevel,refinedChildren;
            public bool localRefinement,refineCapacityRejected,validationPassed,l14Present,l14Local;
            public int refineRestoreCount;
            public Stage18Validator.Result validation;
            public DensityAccuracy accuracy;
            public Stage18CubeLodDiagnostics cubeLod;
        }
        [Serializable] sealed class SummaryRecord
        {
            public string stage="Stage18",utc,decisionNote;
            public int processId,samples,densityCases,passedSamples,passedDensity,errors;
            public bool allValidated,allL14Present,allL13L14Transitions,all2to1Balanced,allL14Local,determinismSelfCheck;
            public bool l15Rejected,l14CellWidthVerified,l13CellWidthVerified,l15OutOfScope=true;
            public string l15RejectReason;
            public long maxMeshPeakBytes,maxHierarchyPeakBytes,maxTotalPeakBytes,budgetBytes;
            public int maxVertices,maxTriangles,maxNodeCapacity,maxLeafCapacity,maxNodeHighWater,maxLeafHighWater;
            public int maxGrowths,refineCapacityRejections,refineRestores;
            public uint maxRefineCandidates,maxRefinedCells,maxRefineRejectedMaxLevel;
            public bool gpuTimestampsAvailable=false;
            public string coordinates="lattice unit 0.25 m; L13 width 2 units = 0.5 m; L14 width 1 unit = 0.25 m; centered fixed point 1/1024 lattice; domain 4096 units = 1024 m";
        }

        static ComputeShader Load(string name) =>
            Resources.Load<ComputeShader>(name)??throw new InvalidOperationException("Missing "+name);

        void Start()
        {
            try{
                string run=Environment.GetEnvironmentVariable("STAGE18_RUN");
                if(string.IsNullOrEmpty(run))return;
                foreach(char c in run)if(!char.IsLetterOrDigit(c) && c!='-' && c!='_')throw new Exception("Invalid run ID");
                int.TryParse(Environment.GetEnvironmentVariable("STAGE18_CUBE_CELLS")??"32",out cubeCells);
                int.TryParse(Environment.GetEnvironmentVariable("STAGE18_CUBE_HYSTERESIS")??"1",out cubeHysteresis);
                if(cubeCells<1 || cubeCells>256)throw new Exception("CUBE_CELLS out of range");
                if(cubeHysteresis<0 || cubeHysteresis>4)throw new Exception("CUBE_HYSTERESIS out of range");
                Stage18CubeLodPolicy.VerifyLevelRepresentation();
                processId=System.Diagnostics.Process.GetCurrentProcess().Id;
                output=Path.Combine(EvidenceRoot,run);
                Directory.CreateDirectory(output);
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)throw new Exception("Direct3D11 required");
                var table=new int[15];table[6]=Stage18CubeLodPolicy.UniformHalfExtent;
                for(int l=7;l<=14;l++)table[l]=cubeCells*checked((int)(1u<<(14-l)));
                defaultPolicy=Stage18CubeLodPolicy.FromLatticeExtents(table,cubeHysteresis);
                tree=new Stage18DynamicCapacity(Load("Stage18/StageC4DynamicHierarchy"),Load("Stage18/StageC4DynamicNeighbors"),
                    Load("Stage18/StageC4DynamicLeaves"),Load("Stage18/StageC4DynamicStats"),Load("Stage18/StageC4DynamicValidation"),
                    1048576,1048576,0,5L<<30);
                var meshShader=Load("Stage18/Stage17SphereMeshE3E");
                mesh=new Stage18Generator(meshShader,false,false,SurfaceCapacity,IndexCapacity,2,false,false,true);
                mesh.SetLocalRefinement(true,5);
                cubeDiag=new Stage18CubeLodGpuDiagnostics(Load("Stage18/Stage17CubeLodDiagnostics"));
                material=new Material(Shader.Find("Stage17/SphereDrawE3"));
                if(material.shader==null)throw new Exception("Missing Stage17/SphereDrawE3 shader");
                camera=new GameObject("Stage18 camera").AddComponent<Camera>();
                camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.025f,.035f,.055f);camera.nearClipPlane=.1f;camera.farClipPlane=30000;
                camera.renderingPath=RenderingPath.Forward;camera.fieldOfView=60f;camera.aspect=16f/9f;
                draw=new CommandBuffer{name="Stage18 generated triangles and wire overlay"};
                camera.AddCommandBuffer(CameraEvent.AfterForwardOpaque,draw);
                target=new RenderTexture(1280,720,24);target.Create();camera.targetTexture=target;
                File.WriteAllText(Path.Combine(output,"mode.json"),
                    "{\"stage\":18,\"approach\":\"E\",\"spatialPolicy\":\"cubic\",\"cubeCells\":"+cubeCells+
                    ",\"cubeHysteresis\":"+cubeHysteresis+",\"maxLevel\":14,\"qefSubdivision\":2}\n");
                ready=true;
            }catch(Exception e){Fail(e.ToString());}
        }
        void Fail(string reason)
        {
            failed=true;error=reason;
            if(output!=null)try{File.AppendAllText(Path.Combine(output,"failure.txt"),reason+"\n");}catch{}
            Debug.LogError("Stage18: "+reason);
        }
        void Mark(string text)
        {
            if(output!=null)try{File.AppendAllText(Path.Combine(output,"progress.log"),DateTime.UtcNow.ToString("O")+" step="+step+" "+text+"\n");}catch{}
        }
        public void Begin()
        {
            if(!ready)throw new InvalidOperationException("Not ready");
            StartCoroutine(RunSuite());
        }
        void Draw(bool wire)
        {
            material.SetBuffer("_Vertices",mesh.Vertices);material.SetBuffer("_Indices",mesh.Indices);
            material.SetFloat("_Wire",wire?1f:0f);
            draw.Clear();
            draw.DrawProceduralIndirect(Matrix4x4.identity,material,0,MeshTopology.Triangles,mesh.Args);
            draw.DrawProceduralIndirect(Matrix4x4.identity,material,1,MeshTopology.Triangles,mesh.Args);
        }
        void Capture(string id,string title,string mode,Vector3 camPos,Vector3 lookAt,float fov,SampleRecord rec)
        {
            camera.transform.position=camPos;camera.fieldOfView=fov;camera.aspect=16f/9f;
            Vector3 forward=lookAt-camPos;if(forward.sqrMagnitude<1e-8f)forward=Vector3.forward;
            forward.Normalize();Vector3 up=camPos.normalized;
            if(Mathf.Abs(Vector3.Dot(forward,up))>.999f)up=Vector3.forward;
            camera.transform.rotation=Quaternion.LookRotation(forward,up);
            camera.Render();
            var old=RenderTexture.active;RenderTexture.active=target;
            var tex=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            try{
                tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);tex.Apply();
                shotNumber++;
                string file=shotNumber.ToString("D2")+"-"+id+".png";
                File.WriteAllBytes(Path.Combine(output,file),tex.EncodeToPNG());
                string meta="{\"file\":\""+file+"\",\"shotId\":\""+id+"\",\"title\":\""+title+"\",\"mode\":\""+mode+
                    "\",\"step\":"+rec.step+",\"processId\":"+processId+",\"geometryHash\":\""+rec.geometryHash+
                    "\",\"activeLevels\":\""+rec.activeLevels+"\",\"vertices\":"+rec.vertices+",\"triangles\":"+rec.triangles+
                    ",\"playerPosition\":["+(rec.playerPosition.x.ToString("R",CultureInfo.InvariantCulture))+","+
                    (rec.playerPosition.y.ToString("R",CultureInfo.InvariantCulture))+","+
                    (rec.playerPosition.z.ToString("R",CultureInfo.InvariantCulture))+"]"+
                    ",\"camera\":["+(camPos.x.ToString("R",CultureInfo.InvariantCulture))+","+
                    (camPos.y.ToString("R",CultureInfo.InvariantCulture))+","+
                    (camPos.z.ToString("R",CultureInfo.InvariantCulture))+"]"+
                    ",\"lookAt\":["+(lookAt.x.ToString("R",CultureInfo.InvariantCulture))+","+
                    (lookAt.y.ToString("R",CultureInfo.InvariantCulture))+","+
                    (lookAt.z.ToString("R",CultureInfo.InvariantCulture))+"]"+
                    ",\"validationPassed\":"+(rec.validationPassed?"true":"false")+
                    ",\"boundaryEdges\":"+rec.boundaryEdges+",\"nonManifoldEdges\":"+rec.nonManifoldEdges+
                    ",\"flippedTriangles\":"+rec.flippedTriangles+",\"degenerateTriangles\":"+rec.degenerateTriangles+
                    ",\"duplicateTriangles\":"+rec.duplicateTriangles+",\"euler\":"+rec.euler+"}\n";
                File.WriteAllText(Path.Combine(output,file+".json"),meta);
                File.AppendAllText(Path.Combine(output,"screenshots.jsonl"),meta);
                Mark("captured "+file);
            }finally{RenderTexture.active=old;Destroy(tex);}
        }
        static uint[] ActiveLeaves(uint[] stats,int count)
        {
            var r=new uint[count];for(int i=0;i<count;i++)r[i]=stats[i];return r;
        }
        static string ActiveLevels(uint[] leaves)
        {
            var parts=new List<string>();for(int i=0;i<leaves.Length;i++)if(leaves[i]!=0)parts.Add("L"+(i+5));
            return string.Join(",",parts);
        }
        IEnumerator BuildStatRecord(Stage18DynamicCapacity tree,Stage18Generator mesh,Stage18CubeLodPolicy policy,
            Vector3 pos,string test,string phase,int index,Action<SampleRecord> done)
        {
            playerPosition=pos;
            var treeWatch=System.Diagnostics.Stopwatch.StartNew();
            bool submitted=false;
            tree.SetCubeLodPolicy(policy);
            for(int guard=0;guard<1200 && !submitted;guard++){
                submitted=tree.Begin(pos,new Stage18PlayerLodPolicy(new float[]{6400,3200,1600,800,400,200,100,50,25},5));
                if(!submitted){if(!string.IsNullOrEmpty(tree.Metrics.Error))break;yield return null;}
            }
            if(!submitted){Fail("Hierarchy submit rejected "+test+": "+tree.Metrics.Error);yield break;}
            while(tree.State==Stage18DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
            if(tree.State!=Stage18DynamicCapacity.UpdateState.Published){Fail("Hierarchy rejected "+test+": "+tree.Metrics.Error);yield break;}
            var tm=tree.Metrics;
            double treeDispatchMs=tm.DispatchMs;
            yield return mesh.Build(tree);
            if(mesh.Error!=null){Fail("Mesh rejected "+test+": "+mesh.Error);yield break;}
            uint V=mesh.SurfaceCount,T=mesh.TriangleCount;
            yield return null;
            var vr=AsyncGPUReadback.Request(mesh.WorkVertices,checked((int)V*16),0);while(!vr.done)yield return null;
            if(vr.hasError){Fail("Vertex readback "+test);yield break;}
            var v=vr.GetData<Vector4>().ToArray();yield return null;
            var kr=AsyncGPUReadback.Request(mesh.WorkKeys,checked((int)V*16),0);while(!kr.done)yield return null;
            if(kr.hasError){Fail("Key readback "+test);yield break;}
            var k=kr.GetData<Stage18Validator.Box>().ToArray();yield return null;
            var ir=AsyncGPUReadback.Request(mesh.WorkIndices,checked((int)T*12),0);while(!ir.done)yield return null;
            if(ir.hasError){Fail("Index readback "+test);yield break;}
            var ix=ir.GetData<uint>().ToArray();
            string rej=Path.Combine(output,"rejections-"+test+"-"+(index+1).ToString("D3")+".txt");
            var val=Stage18Validator.Validate(v,ix,k,rej);
            int[] vertexLevels=new int[10];int regular=0,transition=0,distinct=0;
            for(int i=0;i<k.Length;i++){int l=(int)k[i].level;if(l>=5 && l<=14)vertexLevels[l-5]++;}
            for(int t=0;t+2<ix.Length;t+=3){
                int la=(int)k[ix[t]].level,lb=(int)k[ix[t+1]].level,lc=(int)k[ix[t+2]].level;
                if(la==lb && lb==lc)regular++;else transition++;
            }
            for(int i=0;i<10;i++)if(vertexLevels[i]>0)distinct++;
            uint[] leaves=null;int pubNodes=0,refined=0,coarsened=0;
            yield return null;
            var stats=AsyncGPUReadback.Request(tree.PublishedStats);while(!stats.done)yield return null;
            if(!stats.hasError){
                var dd=stats.GetData<uint>();
                if(dd.Length>=17){
                    leaves=ActiveLeaves(dd.ToArray(),10);refined=checked((int)dd[13]);coarsened=checked((int)dd[14]);
                    pubNodes=checked((int)dd[15]);
                }
            }
            Stage18CubeLodDiagnostics cld=null;
            uint[] words=null;bool diagDone=false;
            yield return cubeDiag.Run(tree.PublishedNodes,tree.PublishedState,tree.PublishedNodeCapacity,
                pubNodes,Stage18SpatialLodPolicyMode.Cubic,policy,pos,w=>{words=w;diagDone=true;});
            if(diagDone && words!=null){
                cld=new Stage18CubeLodDiagnostics{test=test,runMode="stage18",step=step,processId=processId,
                    spatialPolicy="cubic",playerPosition=pos,uniformControl=policy.UniformControl,
                    cubicHysteresisCells=policy.HysteresisCells,refinementCount=0,coarseningCount=0,
                    zones=Stage18CubeLodDiagnosticsUtil.BuildZones(policy,pos,words),validation=val};
                Stage18CubeLodDiagnosticsUtil.ApplyGpuWords(cld,words);
                yield return null;
                if(pubNodes>0){
                    var nr=AsyncGPUReadback.Request(tree.PublishedNodes,checked(pubNodes*32),0);
                    while(!nr.done)yield return null;
                    if(!nr.hasError){
                        var raw=nr.GetData<uint>().ToArray();
                        var nodes=new Stage18Node[pubNodes];
                        for(int i=0;i<nodes.Length;i++){
                            int o=i*8;nodes[i]=new Stage18Node{X=raw[o],Y=raw[o+1],Z=raw[o+2],Level=raw[o+3],
                                Child=raw[o+4],Parent=raw[o+5],Flags=raw[o+6],Reserved=raw[o+7]};
                        }
                        Stage18CubeLodDiagnosticsUtil.CpuValidate(cld,nodes,pubNodes,tm.NodeCapacity);
                    }
                }
            }
            string hierarchyHash=null;
            int leafTotal=0;if(leaves!=null)for(int i=0;i<leaves.Length;i++)leafTotal=checked(leafTotal+(int)leaves[i]);
            if(leafTotal>0 && tree.PublishedLeaves!=null){
                yield return null;
                var lr=AsyncGPUReadback.Request(tree.PublishedLeaves,checked(leafTotal*4),0);
                while(!lr.done)yield return null;
                if(!lr.hasError){
                    var ld=lr.GetData<uint>().ToArray();
                    using(var sha=SHA256.Create()){
                        var raw=new byte[8+ld.Length*4];
                        Buffer.BlockCopy(BitConverter.GetBytes(pubNodes),0,raw,0,4);
                        Buffer.BlockCopy(BitConverter.GetBytes(ld.Length),0,raw,4,4);
                        for(int i=0;i<ld.Length;i++){
                            uint x=ld[i];int o=8+i*4;
                            raw[o]=(byte)(x&255);raw[o+1]=(byte)((x>>8)&255);
                            raw[o+2]=(byte)((x>>16)&255);raw[o+3]=(byte)((x>>24)&255);
                        }
                        var h=sha.ComputeHash(raw);
                        var sb=new System.Text.StringBuilder(h.Length*2);
                        foreach(byte b in h)sb.Append(b.ToString("x2"));
                        hierarchyHash=sb.ToString();
                    }
                }
            }
            var rec=new SampleRecord{test=test,phase=phase,utc=DateTime.UtcNow.ToString("O"),
                step=step,processId=processId,index=index,playerPosition=pos,
                geometryHash=val.geometrySHA256,hierarchySHA256=hierarchyHash,leaves=leaves,
                activeLevels=ActiveLevels(leaves??new uint[10]),vertices=V,triangles=T,
                vertexLevels=vertexLevels,regularTriangles=regular,transitionTriangles=transition,
                distinctOutputLevels=distinct,
                l14Present=vertexLevels[9]>0,
                l14VertexFraction=V>0?(double)vertexLevels[9]/V:0.0,
                l13L14TransitionPresent=(HasTransition(ix,k,13,14) || (cld!=null && cld.neighbors.l13L14Pairs>0)),
                adaptiveMixed=distinct>1,
                validation=val,validationPassed=val.passed,
                boundaryEdges=val.boundaryEdges,nonManifoldEdges=val.nonManifoldEdges,
                windingConflicts=val.windingConflicts,flippedTriangles=val.flippedTriangles,
                degenerateTriangles=val.degenerateTriangles,duplicateTriangles=val.duplicateTriangles,
                invalidVertexIndices=val.invalidVertexIndices,missingRaySamples=val.missingRaySamples,
                components=val.components,euler=val.euler,
                refined=refined,coarsened=coarsened,growths=tm.Growths,
                nodeCapacity=tm.NodeCapacity,leafCapacity=tm.LeafCapacity,
                nodeHighWater=tm.NodeHighWater,leafHighWater=tm.LeafHighWater,
                surfaceCapacity=SurfaceCapacity,indexCapacity=IndexCapacity,budgetBytes=tm.BudgetBytes,
                hierarchyBytes=tm.AllocatedBytes,peakHierarchyBytes=tm.PeakBytes,
                meshBytes=mesh.AllocatedBytes,peakMeshBytes=mesh.PeakBytes,
                nearestActiveFallbackTotal=mesh.FallbackTotal,
                refineCandidates=mesh.RefineCandidates,refinedCells=mesh.RefinedCells,
                refineRejectedMaxLevel=mesh.RefineRejectedMaxLevel,refinedChildren=mesh.RefineChildren,
                refineCapacityRejected=mesh.RefineCapacityRejected,refineRestoreCount=mesh.RefineRestoreCount,
                meshDispatchMs=mesh.DispatchMs,treeDispatchMs=treeDispatchMs,
                cubeLod=cld,gpuTimestampsAvailable=false};
            rec.l14Local=rec.l14Present && V>0 && rec.l14VertexFraction<0.65 && rec.adaptiveMixed;
            done(rec);
        }
        static bool HasTransition(uint[] ix,Stage18Validator.Box[] k,int fine,int coarse)
        {
            for(int t=0;t+2<ix.Length;t+=3){
                int la=(int)k[ix[t]].level,lb=(int)k[ix[t+1]].level,lc=(int)k[ix[t+2]].level;
                int mn=Math.Min(la,Math.Min(lb,lc)),mx=Math.Max(la,Math.Max(lb,lc));
                if(mn==coarse && mx==fine)return true;
            }
            return false;
        }
        static Vector3 SurfacePoint(float angleDeg,float altitude)
        {
            float a=angleDeg*Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a),0,-Mathf.Cos(a))*(500f+altitude);
        }
        static Vector3 Tangent(float angleDeg)
        {
            float a=angleDeg*Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        }
        Vector3 SurfaceFor(Vector3 p){return p.sqrMagnitude>0?p.normalized*500f:Vector3.zero;}
        IEnumerator RunSuite()
        {
            var summary=new SummaryRecord{utc=DateTime.UtcNow.ToString("O"),processId=processId,budgetBytes=tree.Metrics.BudgetBytes};
            try{Stage18CubeLodPolicy.Uniform(15);summary.l15Rejected=false;summary.l15RejectReason="L15 was accepted (unexpected)";}
            catch(ArgumentOutOfRangeException e){summary.l15Rejected=true;summary.l15RejectReason=e.Message;}
            summary.l14CellWidthVerified=Math.Abs(defaultPolicy.CellWorldSize(14)-0.25)<1e-12;
            summary.l13CellWidthVerified=Math.Abs(defaultPolicy.CellWorldSize(13)-0.5)<1e-12;
            summary.allValidated=true;summary.allL14Present=true;summary.allL13L14Transitions=true;
            summary.all2to1Balanced=true;summary.allL14Local=true;
            var samples=new List<SampleRecord>();
            int index=0;
            // Default adaptive policy includes L14 locally around the player. Keep
            // the player within the 8 m L14 zone of the surface.
            var pts=new List<(string test,string phase,Vector3 pos,Stage18CubeLodPolicy policy)>();
            float[] angles={0f,20f,40f,60f};
            foreach(float a in angles)pts.Add(("adaptive-L14-angle"+a.ToString("0",CultureInfo.InvariantCulture),"adaptive",SurfacePoint(a,3f),defaultPolicy));
            // Movement forward and reverse across L13/L14 zone boundaries:
            // zero L14 extent to force only L5..L13 with transitions, then back.
            var tableNoL14=new int[15];tableNoL14[6]=Stage18CubeLodPolicy.UniformHalfExtent;
            for(int l=7;l<=13;l++)tableNoL14[l]=cubeCells*checked((int)(1u<<(14-l)));
            var noL14=Stage18CubeLodPolicy.FromLatticeExtents(tableNoL14,cubeHysteresis);
            float[] movAngles={0f,0.5f,1.0f,1.5f,2.0f};
            foreach(float a in movAngles)pts.Add(("move-forward-angle"+a.ToString("0.0#",CultureInfo.InvariantCulture),"move-forward",SurfacePoint(a,3f),defaultPolicy));
            for(int i=movAngles.Length-1;i>=0;i--)pts.Add(("move-reverse-angle"+movAngles[i].ToString("0.0#",CultureInfo.InvariantCulture),"move-reverse",SurfacePoint(movAngles[i],3f),defaultPolicy));
            // Repeated identical positions for deterministic hashes.
            for(int r=0;r<3;r++)pts.Add(("repeat-position-"+(r+1),"repeat",SurfacePoint(1.0f,3f),defaultPolicy));
            // L12/L13 transition configuration without L14 zone.
            pts.Add(("l12-l13-no-l14","l12-l13",SurfacePoint(0f,3f),noL14));
            // Lateral crossing of L14 zone boundary from a fixed observer point.
            Vector3 baseP=SurfacePoint(0f,3f);
            foreach(float dx in new[]{0f,4f,8f,12f,16f})pts.Add(("l14-zone-lateral-"+dx.ToString("0",CultureInfo.InvariantCulture),"lateral",baseP+new Vector3(dx,0,0),defaultPolicy));
            string only=Environment.GetEnvironmentVariable("STAGE18_ONLY")??"";
            bool doSamples=only!="density",doDensity=only!="samples";
            if(doSamples)foreach(var item in pts){
                if(failed)yield break;
                step++;index++;
                SampleRecord rec=null;
                yield return BuildStatRecord(tree,mesh,item.policy,item.pos,item.test,item.phase,index,r=>{rec=r;});
                if(rec==null || failed)break;
                if(item.phase=="adaptive" || item.phase=="move-forward" || item.phase=="move-reverse" || item.phase=="repeat"){
                    mesh.Publish();
                    if(item.phase=="adaptive" && index==1){
                        // Capture L14 close-up, L13/L14 transition and mixed view.
                        Draw(false);Capture("l14-closeup-shaded","L14 close-up shaded","shaded",item.pos,SurfaceFor(item.pos),50f,rec);
                        Draw(true);Capture("l14-closeup-wire","L14 close-up actual triangle wireframe","shaded+wire",item.pos,SurfaceFor(item.pos),50f,rec);
                        Vector3 t=Tangent(0f);Vector3 boundaryCam=SurfaceFor(item.pos)+t*9f+item.pos.normalized*2.5f;
                        Vector3 look=SurfaceFor(item.pos)+t*16f-item.pos.normalized*1.2f;
                        Draw(false);Capture("l13-l14-transition-shaded","L13/L14 transition shaded","shaded",boundaryCam,look,45f,rec);
                        Draw(true);Capture("l13-l14-transition-wire","L13/L14 transition actual triangle wireframe","shaded+wire",boundaryCam,look,45f,rec);
                        Vector3 wideCam=item.pos.normalized*525f;
                        Draw(false);Capture("mixed-l12-l13-l14-shaded","Mixed L12/L13/L14 boundary shaded","shaded",wideCam,SurfaceFor(item.pos),55f,rec);
                        Draw(true);Capture("mixed-l12-l13-l14-wire","Mixed L12/L13/L14 boundary actual triangle wireframe","shaded+wire",wideCam,SurfaceFor(item.pos),55f,rec);
                        Draw(true);
                    }
                }
                samples.Add(rec);
                summary.samples++;
                if(rec.validationPassed)summary.passedSamples++;
                if(!rec.validationPassed)summary.allValidated=false;
                if(!rec.l14Present && item.policy!=noL14)summary.allL14Present=false;
                if(item.policy!=noL14 && !rec.l13L14TransitionPresent)summary.allL13L14Transitions=false;
                if(item.policy!=noL14 && !rec.l14Local)summary.allL14Local=false;
                if(rec.cubeLod==null || !rec.cubeLod.neighbors.balanced2to1 || (rec.cubeLod.cpuValidationExecuted && !rec.cubeLod.cpuBalanced2to1))
                    summary.all2to1Balanced=false;
                summary.maxMeshPeakBytes=Math.Max(summary.maxMeshPeakBytes,rec.peakMeshBytes);
                summary.maxHierarchyPeakBytes=Math.Max(summary.maxHierarchyPeakBytes,rec.peakHierarchyBytes);
                summary.maxTotalPeakBytes=Math.Max(summary.maxTotalPeakBytes,rec.peakMeshBytes+rec.peakHierarchyBytes);
                summary.maxVertices=Math.Max(summary.maxVertices,(int)rec.vertices);
                summary.maxTriangles=Math.Max(summary.maxTriangles,(int)rec.triangles);
                summary.maxNodeCapacity=Math.Max(summary.maxNodeCapacity,rec.nodeCapacity);
                summary.maxLeafCapacity=Math.Max(summary.maxLeafCapacity,rec.leafCapacity);
                summary.maxNodeHighWater=Math.Max(summary.maxNodeHighWater,rec.nodeHighWater);
                summary.maxLeafHighWater=Math.Max(summary.maxLeafHighWater,rec.leafHighWater);
                summary.maxGrowths=Math.Max(summary.maxGrowths,rec.growths);
                summary.maxRefineCandidates=Math.Max(summary.maxRefineCandidates,rec.refineCandidates);
                summary.maxRefinedCells=Math.Max(summary.maxRefinedCells,rec.refinedCells);
                summary.maxRefineRejectedMaxLevel=Math.Max(summary.maxRefineRejectedMaxLevel,rec.refineRejectedMaxLevel);
                if(rec.refineCapacityRejected)summary.refineCapacityRejections++;
                summary.refineRestores+=rec.refineRestoreCount;
                File.AppendAllText(Path.Combine(output,"samples.jsonl"),JsonUtility.ToJson(rec)+"\n");
                Mark("sample "+index+" "+item.test+" pass="+rec.validationPassed+" V="+rec.vertices+" T="+rec.triangles+
                    " levels="+rec.activeLevels+" L14="+rec.l14Present+" trans13-14="+rec.l13L14TransitionPresent+
                    " balance="+(rec.cubeLod!=null && rec.cubeLod.neighbors.balanced2to1));
            }
            // Determinism self-check inside one process is covered by repeat-position
            // samples; cross-process comparison is done from samples.jsonl.
            var reps=samples.FindAll(r=>r.phase=="repeat");
            summary.determinismSelfCheck=reps.Count>=3;
            for(int i=1;i<reps.Count;i++)if(reps[i].geometryHash!=reps[0].geometryHash || reps[i].hierarchySHA256!=reps[0].hierarchySHA256)
                summary.determinismSelfCheck=false;
            if(!failed && doDensity){
                // L14 density cases: low frequency, multifrequency, high amplitude.
                var cases=new List<(string id,string desc,float lambdaRatio,float ampRatio,Stage18Generator.DensityComponent[] comps,bool refine,bool subdivSample)>();
                float h=0.25f;
                Vector3 dir=new Vector3(1f,0.6180339f,-0.4142136f).normalized;
                Stage18Generator.DensityComponent Comp(float lr,float ar,float phase){
                    float lambda=lr*h,amp=ar*h;
                    return new Stage18Generator.DensityComponent{amplitude=amp,k=dir*(2f*Mathf.PI/lambda),phase=phase};
                }
                // Fields use the Stage17 accepted route-noise family, here resolved
                // against L14 h=0.25 m: gentle slopes A*2pi/lambda<=0.079.
                cases.Add(("l14-low-frequency","Single low-frequency component lambda=32m (128h) A=0.08m (0.32h)",128f,0.32f,new[]{Comp(128f,0.32f,0.37f)},true,true));
                cases.Add(("l14-multifrequency","Three components lambda=32/16/8m (128/64/32h) A=0.08/0.04/0.02m (0.32/0.16/0.08h)",8f,0.32f,
                    new[]{Comp(128f,0.32f,0.37f),Comp(64f,0.16f,1.13f),Comp(32f,0.08f,2.71f)},true,true));
                cases.Add(("l14-high-amplitude","High amplitude A=0.20m (0.8h) at resolved lambda=16m (64h)",64f,0.8f,new[]{Comp(64f,0.8f,0.37f)},true,true));
                foreach(var c in cases){
                    if(failed)yield break;
                    step++;
                    mesh.SetLocalRefinement(c.refine,5);
                    mesh.SetDensityField(c.comps);
                    SampleRecord rec=null;
                    yield return BuildStatRecord(tree,mesh,defaultPolicy,SurfacePoint(15f,3f),c.id,"density",step,r=>{rec=r;});
                    if(rec==null || failed)break;
                    mesh.Publish();
                    var dr=new DensityRecord{id=c.id,description=c.desc,step=rec.step,processId=processId,
                        h=h,minLambdaOverH=c.lambdaRatio,maxAmplitudeOverH=c.ampRatio,
                        vertices=rec.vertices,triangles=rec.triangles,geometryHash=rec.geometryHash,
                        activeLevels=rec.activeLevels,validation=rec.validation,validationPassed=rec.validationPassed,
                        l14Present=rec.l14Present,l14Local=rec.l14Local,
                        refineCandidates=rec.refineCandidates,refinedCells=rec.refinedCells,
                        refineRejectedMaxLevel=rec.refineRejectedMaxLevel,refinedChildren=rec.refinedChildren,
                        localRefinement=mesh.LocalRefinement,refineCapacityRejected=rec.refineCapacityRejected,
                        refineRestoreCount=rec.refineRestoreCount,cubeLod=rec.cubeLod,
                        error=rec.validationPassed?null:"independent validation failed"};
                    summary.densityCases++;
                    if(rec.validationPassed)summary.passedDensity++;else summary.allValidated=false;
                    if(!rec.l14Present)summary.allL14Present=false;
                    if(!rec.l14Local)summary.allL14Local=false;
                    summary.maxVertices=Math.Max(summary.maxVertices,(int)rec.vertices);
                    summary.maxTriangles=Math.Max(summary.maxTriangles,(int)rec.triangles);
                    summary.maxMeshPeakBytes=Math.Max(summary.maxMeshPeakBytes,rec.peakMeshBytes);
                    summary.maxHierarchyPeakBytes=Math.Max(summary.maxHierarchyPeakBytes,rec.peakHierarchyBytes);
                    summary.maxTotalPeakBytes=Math.Max(summary.maxTotalPeakBytes,rec.peakMeshBytes+rec.peakHierarchyBytes);
                    summary.maxRefineCandidates=Math.Max(summary.maxRefineCandidates,rec.refineCandidates);
                    summary.maxRefinedCells=Math.Max(summary.maxRefinedCells,rec.refinedCells);
                    summary.maxRefineRejectedMaxLevel=Math.Max(summary.maxRefineRejectedMaxLevel,rec.refineRejectedMaxLevel);
                    if(rec.refineCapacityRejected)summary.refineCapacityRejections++;
                    summary.refineRestores+=rec.refineRestoreCount;
                    if(c.id=="l14-low-frequency"){
                        Vector3 pos=SurfacePoint(15f,3f);
                        Draw(false);Capture("l14-density-lowfreq-shaded","L14 procedural density shaded","shaded",pos,SurfaceFor(pos),50f,rec);
                        Draw(true);Capture("l14-density-lowfreq-wire","L14 procedural density actual triangle wireframe","shaded+wire",pos,SurfaceFor(pos),50f,rec);
                    }
                    if(c.id=="l14-high-amplitude"){
                        Vector3 pos=SurfacePoint(15f,3f);
                        Draw(false);Capture("l14-density-highamp-shaded","L14 high-amplitude density shaded","shaded",pos,SurfaceFor(pos),50f,rec);
                        Draw(true);Capture("l14-density-highamp-wire","L14 high-amplitude density actual triangle wireframe","shaded+wire",pos,SurfaceFor(pos),50f,rec);
                    }
                    if(c.id=="l14-multifrequency"){
                        Vector3 pos=SurfacePoint(15f,3f);
                        Draw(false);Capture("l14-density-multifreq-shaded","L14 multifrequency density shaded","shaded",pos,SurfaceFor(pos),50f,rec);
                        Draw(true);Capture("l14-density-multifreq-wire","L14 multifrequency density actual triangle wireframe","shaded+wire",pos,SurfaceFor(pos),50f,rec);
                    }
                    File.AppendAllText(Path.Combine(output,"density.jsonl"),JsonUtility.ToJson(dr)+"\n");
                    Mark("density "+c.id+" pass="+rec.validationPassed+" V="+rec.vertices+" T="+rec.triangles+
                        " levels="+rec.activeLevels+" refine="+rec.refineCandidates+"/"+rec.refinedCells);
                    mesh.SetDensityField(null);
                }
            }
            summary.errors=failed?1:0;
            summary.allValidated=summary.allValidated && summary.passedSamples==summary.samples && summary.passedDensity==summary.densityCases;
            summary.utc=DateTime.UtcNow.ToString("O");
            summary.decisionNote="Stage18 acceptance is decided after cross-process determinism and visual inspection of captured images; this file records machine-measured samples only.";
            File.WriteAllText(Path.Combine(output,"summary.json"),JsonUtility.ToJson(summary,true));
            done=true;
        }
        void OnDestroy()
        {
            if(camera && draw!=null)camera.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque,draw);
            draw?.Dispose();mesh?.Dispose();tree?.Dispose();cubeDiag?.Dispose();
            if(target){target.Release();Destroy(target);}if(material)Destroy(material);
        }
    }
}
