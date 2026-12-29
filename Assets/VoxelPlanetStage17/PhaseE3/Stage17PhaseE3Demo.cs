using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.PhaseC;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace VoxelPlanetStage17.PhaseE3
{
    // Isolated Phase E diagnostic harness. CPU code only schedules dispatches,
    // reads diagnostic data, validates the emitted mesh and renders evidence.
    public sealed class Stage17PhaseE3Demo : MonoBehaviour
    {
        const string EvidenceRoot="C:/unitydev/voxel/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence";
        const string DefaultLook="STAGE17_PHASE_E3_MODE";
        StageC4DynamicCapacity tree;
        Stage17E3Generator mesh;
        Camera eye,observer;
        Material material;
        CommandBuffer eyeDraw,observerDraw;
        RenderTexture target;
        string output,runMode="route";
        bool diagnosticSmoothing,qefDiagnostics,continueOnFailure,approachB,approachD,approachE;
        int qefSubdivision=2,diagnosticRejections;
        int step,processId;
        bool done,failed,ready;
        string error;
        public bool Done=>done;
        public bool Failed=>failed;
        public string Error=>error;
        public bool Ready=>ready;
        Vector3 lodPosition;

        [Serializable] sealed class Record
        {
            public string test,utc,geometryHash,hierarchySHA256,activeLevels,rootCell,focusPoint;
            public int step,processId,segment,segments;
            public Vector3 camera,lodPosition;
            public float distanceToSurface,moveDistance;
            public uint[] leaves;
            public uint vertices,triangles,refined,coarsened;
            public int[] vertexLevels,triangleMinLevels,triangleMaxLevels,transitionSignatureKeys,transitionSignatureCounts;
            public int regularTriangles,transitionTriangles,distinctOutputLevels;
            public uint nearestActiveFallbackTotal,nearestActiveFallbackInternal,nearestActiveFallbackFine,nearestActiveFallbackFaceRep,nearestActiveFallbackNoActive;
            public bool outputGloballyUniform;
            public int growths,publishedNodeCount,nodeCapacity,leafCapacity,nodeHighWater,leafHighWater,surfaceCapacity,indexCapacity;
            public long hierarchyBytes,peakHierarchyBytes,usedHierarchyBytes,meshBytes,peakMeshBytes,budgetBytes;
            public bool gpuTimestampsAvailable;
            public double cameraMs,totalStepMs,diagnosticReadbackMs,meshDispatchMs,meshAllocationMs,meshReadbackMs,
                treeDispatchMs,treeAllocationMs,treeReadbackMs,treeTotalMs,validationMs;
            public Stage17E3Validator.Result validation;
        }
        [Serializable] sealed class HierarchyHashRecord
        {
            public string test,utc,hierarchySHA256,definition;
            public int step,nodeCount,leafCount;
            public uint[] leafCounts;
            public long hierarchyBytes,nodeCapacity,leafCapacity;
        }
        [Serializable] sealed class ImageRecord
        {
            public string file,shotId,title,narrative,mode,utc,geometryHash,source,renderCamera,activeLevels,rootCell,lodRootCell;
            public int shotNumber,step,processId,growths,refined,coarsened,publishedNodeCount;
            public Vector3 camera,lodPosition,lookAt;
            public float cameraFov,distanceToSurface,lodDistanceToSurface;
            public uint[] leaves;
            public uint vertices,triangles,nodeCapacity,leafCapacity;
            public uint surfaceCapacity,indexCapacity;
            public long hierarchyBytes,meshBytes,budgetBytes;
            public bool validationPassed;
            public int boundaryEdges,nonManifoldEdges,windingConflicts,flippedTriangles,
                degenerateTriangles,duplicateTriangles,invalidVertexIndices,missingRaySamples,components,euler;
            public Stage17E3Validator.Result validation;
        }
        [Serializable] sealed class UniformProbe
        {
            public int level,step;
            public string status,error,activeLevels,geometryHash;
            public uint[] leaves;
            public uint vertices,triangles;
            public int growths,nodeCapacity,leafCapacity,nodeHighWater,leafHighWater;
            public long hierarchyBytes,peakHierarchyBytes,meshBytes,meshPeakBytes,budgetBytes;
            public uint nearestActiveFallbackTotal,nearestActiveFallbackInternal,nearestActiveFallbackFine,nearestActiveFallbackFaceRep,nearestActiveFallbackNoActive;
            public Stage17E3Validator.Result validation;
        }
        [Serializable] sealed class SystemInfoRecord
        {
            public string unityVersion,graphicsDeviceName,graphicsDeviceVendor,graphicsDeviceVersion,
                graphicsDeviceType,operatingSystem,processorType,processExecutable,commandLine;
            public int processorCount,systemMemoryMB,graphicsMemoryMB,processId;
            public long maxGraphicsBufferSize;
            public bool supportsComputeShaders,supportsAsyncGPUReadback,gpuTimestampsAvailable=false,
                direct3D11Required=true;
        }
        [Serializable] sealed class Shot
        {
            public int number;
            public string id,title,narrative,mode="shaded+wire";
            public bool useObserver,tangentUp;
            public Vector3 lookAt;
            public float fov=60f;
        }
        sealed class Point
        {
            public string test,note;
            public Vector3 position;
            public PlayerLodPolicy policy;
            public float speed;
            public bool arc;
            public readonly List<Shot> shots=new List<Shot>();
            public Point(string t,Vector3 p,PlayerLodPolicy l,float s,bool a=false){test=t;position=p;policy=l;speed=s;arc=a;}
        }
        readonly List<Point> route=new List<Point>();
        readonly List<ImageRecord> images=new List<ImageRecord>();
        static ComputeShader Load(string name) =>
            Resources.Load<ComputeShader>(name)??throw new InvalidOperationException("Missing "+name);

        void Start()
        {
            try{
                string run=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_RUN");
                if(string.IsNullOrEmpty(run))return;
                foreach(char c in run)if(!char.IsLetterOrDigit(c) && c!='-' && c!='_')throw new Exception("Invalid run ID");
                runMode=Environment.GetEnvironmentVariable(DefaultLook);
                if(string.IsNullOrEmpty(runMode))runMode="route";
                if(runMode!="route" && runMode!="uniform" && runMode!="historical")throw new Exception("Unknown run mode "+runMode);
                diagnosticSmoothing=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_SMOOTH")=="1";
                qefDiagnostics=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_QEFDIAG")!="0";
                continueOnFailure=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CONTINUE")=="1";
                int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_QEFDIV")??"2",out qefSubdivision);
                var approachName=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_APPROACH")??"baseline";
                approachB=approachName=="B";approachD=approachName=="D";approachE=approachName=="E";
                qefSubdivision=Math.Max(2,qefSubdivision);
                processId=System.Diagnostics.Process.GetCurrentProcess().Id;
                output=Path.Combine(EvidenceRoot,run);
                Directory.CreateDirectory(output);
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)throw new Exception("Direct3D11 required");
                tree=new StageC4DynamicCapacity(Load("StageC4DynamicHierarchy"),Load("StageC4DynamicNeighbors"),
                    Load("StageC4DynamicLeaves"),Load("StageC4DynamicStats"),Load("StageC4DynamicValidation"),
                    1048576,1048576,0,5L<<30);
                var meshShader=Resources.Load<ComputeShader>(approachE?"ApproachE/Stage17SphereMeshE3E":approachD?"ApproachD/Stage17SphereMeshE3D":approachB?"ApproachB/Stage17SphereMeshE3B":"Stage17SphereMeshE3");
                if(meshShader==null)throw new InvalidOperationException("Missing mesh compute shader");
                mesh=new Stage17E3Generator(meshShader,diagnosticSmoothing,qefDiagnostics,1048576,16777216,qefSubdivision,approachB,approachD,approachE);
                File.WriteAllText(Path.Combine(output,"mode.json"),"{\"mode\":\""+(diagnosticSmoothing?"QEF_WITH_DIAGNOSTIC_SMOOTHING":"PURE_QEF")+"\",\"approach\":\""+(approachE?"E":approachD?"D":approachB?"B":"baseline")+"\",\"diagnosticSmoothing\":"+(diagnosticSmoothing?"true":"false")+",\"qefDiagnostics\":"+(qefDiagnostics?"true":"false")+",\"qefSubdivision\":"+qefSubdivision+",\"continueOnFailure\":"+(continueOnFailure?"true":"false")+"}\n");
                material=new Material(Shader.Find("Stage17/SphereDrawE3"));
                if(material.shader==null)throw new Exception("Missing Stage17/SphereDrawE3 shader");
                eye=MakeCamera("LOD camera");observer=MakeCamera("Evidence camera");
                eyeDraw=Attach(eye);observerDraw=Attach(observer);
                target=new RenderTexture(1280,720,24);target.Create();
                eye.targetTexture=target;observer.targetTexture=target;
                var info=new SystemInfoRecord{
                    unityVersion=Application.unityVersion,graphicsDeviceName=SystemInfo.graphicsDeviceName,
                    graphicsDeviceVendor=SystemInfo.graphicsDeviceVendor,graphicsDeviceVersion=SystemInfo.graphicsDeviceVersion,
                    graphicsDeviceType=SystemInfo.graphicsDeviceType.ToString(),operatingSystem=SystemInfo.operatingSystem,
                    processorType=SystemInfo.processorType,processorCount=SystemInfo.processorCount,
                    systemMemoryMB=SystemInfo.systemMemorySize,graphicsMemoryMB=SystemInfo.graphicsMemorySize,
                    maxGraphicsBufferSize=SystemInfo.maxGraphicsBufferSize,processId=processId,
                    processExecutable=System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,
                    commandLine=Environment.CommandLine,
                    supportsComputeShaders=SystemInfo.supportsComputeShaders,
                    supportsAsyncGPUReadback=SystemInfo.supportsAsyncGPUReadback,
                    gpuTimestampsAvailable=false,direct3D11Required=true};
                File.WriteAllText(Path.Combine(output,"system-info.json"),JsonUtility.ToJson(info,true));
                ready=true;
            }catch(Exception e){Fail(e.ToString());}
        }
        Camera MakeCamera(string name)
        {
            var c=new GameObject(name).AddComponent<Camera>();
            c.enabled=false;c.clearFlags=CameraClearFlags.SolidColor;
            c.backgroundColor=new Color(.025f,.035f,.055f);c.nearClipPlane=.1f;c.farClipPlane=30000;
            c.renderingPath=RenderingPath.Forward;c.fieldOfView=60f;c.aspect=16f/9f;return c;
        }
        CommandBuffer Attach(Camera c)
        {
            var b=new CommandBuffer{name="Stage17 generated triangles and wire overlay"};
            c.AddCommandBuffer(CameraEvent.AfterForwardOpaque,b);return b;
        }
        void DrawBuffers(ComputeBuffer vertices,ComputeBuffer indices,ComputeBuffer args)
        {
            material.SetBuffer("_Vertices",vertices);material.SetBuffer("_Indices",indices);
            material.SetFloat("_Wire",1f);
            foreach(var b in new[]{eyeDraw,observerDraw}){
                b.Clear();
                b.DrawProceduralIndirect(Matrix4x4.identity,material,0,MeshTopology.Triangles,args);
                b.DrawProceduralIndirect(Matrix4x4.identity,material,1,MeshTopology.Triangles,args);
            }
        }
        void Mark(string text)
        {
            if(output!=null)try{File.AppendAllText(Path.Combine(output,"progress.log"),DateTime.UtcNow.ToString("O")+" step="+step+" "+text+"\n");}catch{}
        }
        void Fail(string reason)
        {
            failed=true;error=reason;
            if(output!=null)try{File.AppendAllText(Path.Combine(output,"failure.txt"),reason+"\n");}catch{}
            Debug.LogError("Stage17 Phase E: "+reason);
        }
        public void Begin()
        {
            if(!ready)throw new InvalidOperationException("Not ready");
            StartCoroutine(runMode=="uniform"?RunUniform():runMode=="historical"?RunHistorical():RunRoute());
        }
        static PlayerLodPolicy Uniform(int level)
        {
            var r=new float[8];int splits=level-5;
            for(int i=0;i<8;i++)r[i]=i<splits?30000-i*1000:100-(i-splits)*10;
            return new PlayerLodPolicy(r,0);
        }
        static string ActiveLevels(uint[] leaves)
        {
            if(leaves==null)return "";
            var parts=new List<string>();
            for(int i=0;i<leaves.Length;i++)if(leaves[i]!=0)parts.Add("L"+(i+5));
            return string.Join(",",parts);
        }
        static string RootCell(Vector3 position)
        {
            Vector3 src=position.sqrMagnitude>0?position.normalized*500f:Vector3.zero;
            int ix=Mathf.Clamp(Mathf.FloorToInt((src.x+512f)/128f),0,7);
            int iy=Mathf.Clamp(Mathf.FloorToInt((src.y+512f)/128f),0,7);
            int iz=Mathf.Clamp(Mathf.FloorToInt((src.z+512f)/128f),0,7);
            return ix+","+iy+","+iz;
        }
        static Vector3 SurfaceArc(float angleDeg,float altitude)
        {
            float a=angleDeg*Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a),0,-Mathf.Cos(a))*(500f+altitude);
        }
        static Vector3 TangentTarget(Vector3 position,float pitchDeg)
        {
            Vector3 outward=position.normalized;
            Vector3 tangent=Vector3.ProjectOnPlane(Vector3.right,outward).normalized;
            if(tangent.sqrMagnitude<.5f)tangent=Vector3.ProjectOnPlane(Vector3.forward,outward).normalized;
            Vector3 dir=(Mathf.Cos(pitchDeg*Mathf.Deg2Rad)*tangent+
                Mathf.Sin(pitchDeg*Mathf.Deg2Rad)*(-outward)).normalized;
            return position+dir*100f;
        }
        void AddShot(Point p,int number,string id,string title,string narrative,Vector3 lookAt,
            float fov,bool observerShot=false,bool tangentUp=false,string mode="shaded+wire")
        {
            p.shots.Add(new Shot{number=number,id=id,title=title,narrative=narrative,lookAt=lookAt,
                fov=fov,useObserver=observerShot,tangentUp=tangentUp,mode=mode});
        }
        List<Point> BuildRoute()
        {
            var p=PlayerLodPolicy.Default();
            Vector3 obsLook=new Vector3(0,0,-500);
            // A: far from the planet, full adaptive default policy.
            var far=new Point("A-far",new Vector3(0,0,-2200),p,0);
            AddShot(far,1,"entire-planet","Entire planet","Full planet from 1700 m above the surface with adaptive default LOD.",
                Vector3.zero,55f);
            route.Add(far);
            // B: slow scripted approach crossing progressively finer LOD thresholds.
            route.Add(new Point("B-approach",new Vector3(0,0,-1800),p,60));
            route.Add(new Point("B-approach",new Vector3(0,0,-1400),p,60));
            var medium=new Point("B-approach",new Vector3(0,0,-1100),p,60);
            AddShot(medium,2,"medium-distance-surface","Medium-distance surface","Medium distance view of the generated surface and wire overlay.",
                Vector3.zero,60f);
            route.Add(medium);
            route.Add(new Point("B-approach",new Vector3(0,0,-800),p,60));
            var approaching=new Point("B-approach",new Vector3(0,0,-650),p,60);
            AddShot(approaching,8,"camera-approaching-surface","Camera approaching the surface","Approach view with mixed LOD bands around the player position.",
                Vector3.zero,55f);
            route.Add(approaching);
            route.Add(new Point("B-approach",new Vector3(0,0,-600),p,30));
            route.Add(new Point("B-approach",new Vector3(0,0,-570),p,15));
            route.Add(new Point("B-approach",new Vector3(0,0,-550),p,15));
            var transitions=new Point("B-approach",new Vector3(0,0,-535),p,15);
            AddShot(transitions,5,"l13-l12-transition","L13/L12 transition","Tangential view at 35 m altitude centered on the L13/L12 boundary.",
                TangentTarget(new Vector3(0,0,-535),42f),32f,false,true);
            AddShot(transitions,6,"l12-l11-transition","L12/L11 transition","Tangential view at 35 m altitude centered on the L12/L11 boundary.",
                TangentTarget(new Vector3(0,0,-535),28f),32f,false,true);
            AddShot(transitions,7,"mixed-lod-boundary","Mixed-LOD boundary","Wide tangential view across L13, L12, L11 and L10 transition rings.",
                TangentTarget(new Vector3(0,0,-535),34f),55f,false,true);
            route.Add(transitions);
            // C: close to the surface.
            var close=new Point("C-close",new Vector3(0,0,-515),p,10);
            AddShot(close,3,"closeup-shaded-wire","Close-up shaded surface with wireframe","Oblique close-up showing shaded surface and actual triangle-edge wire overlay.",
                TangentTarget(new Vector3(0,0,-515),38f),45f,false,true);
            route.Add(close);
            var fine=new Point("C-close",new Vector3(0,0,-505),p,5);
            AddShot(fine,4,"fine-l13-mesh","Fine L13 mesh","Nadir close view of the L13 region generated around the camera.",
                Vector3.zero,55f);
            route.Add(fine);
            // D: movement along the surface at 15 m altitude.
            route.Add(new Point("D-surface",new Vector3(0,0,-515),p,10));
            var arc15=new Point("D-surface",SurfaceArc(15,15),p,60,true);
            AddShot(arc15,9,"camera-moving-across-lod-boundary","Camera moving across an LOD boundary",
                "Camera on a surface arc crossing an L5 root boundary and LOD thresholds; tangential view along the motion direction.",
                TangentTarget(SurfaceArc(15,15),25f),55f,false,true);
            // Replace the tangent target with the true along-arc forward tangent.
            Vector3 pos15=SurfaceArc(15,15);
            Vector3 outward15=pos15.normalized;
            Vector3 tangent15=new Vector3(Mathf.Cos(15f*Mathf.Deg2Rad),0,Mathf.Sin(15f*Mathf.Deg2Rad));
            Vector3 forward15=(Mathf.Cos(25f*Mathf.Deg2Rad)*tangent15+Mathf.Sin(25f*Mathf.Deg2Rad)*(-outward15)).normalized;
            arc15.shots[0].lookAt=pos15+forward15*100f;
            arc15.shots[0].tangentUp=true;
            route.Add(arc15);
            route.Add(new Point("D-surface",SurfaceArc(30,15),p,60,true));
            route.Add(new Point("D-surface",SurfaceArc(45,15),p,60,true));
            route.Add(new Point("D-surface",SurfaceArc(60,15),p,60,true));
            // F: keep moving along the surface across multiple L5 root boundaries.
            route.Add(new Point("F-roots",SurfaceArc(75,15),p,120,true));
            route.Add(new Point("F-roots",SurfaceArc(90,15),p,120,true));
            route.Add(new Point("F-roots",SurfaceArc(105,15),p,120,true));
            route.Add(new Point("F-roots",SurfaceArc(120,15),p,120,true));
            // G: slow radial retreat allowing coarsening.
            Vector3 dir120=new Vector3(Mathf.Sin(120f*Mathf.Deg2Rad),0,-Mathf.Cos(120f*Mathf.Deg2Rad));
            route.Add(new Point("G-retreat",dir120*900f,p,300));
            route.Add(new Point("G-retreat",dir120*1500f,p,300));
            route.Add(new Point("G-retreat",dir120*2200f,p,300));
            // Return over the outside of the planet at high altitude (no chord through the sphere).
            Vector3 arcRadius=new Vector3(0,0,-2200);
            route.Add(new Point("G-return",new Vector3(Mathf.Sin(90f*Mathf.Deg2Rad),0,-Mathf.Cos(90f*Mathf.Deg2Rad))*2200f,p,600,true));
            route.Add(new Point("G-return",new Vector3(Mathf.Sin(60f*Mathf.Deg2Rad),0,-Mathf.Cos(60f*Mathf.Deg2Rad))*2200f,p,600,true));
            route.Add(new Point("G-return",new Vector3(Mathf.Sin(30f*Mathf.Deg2Rad),0,-Mathf.Cos(30f*Mathf.Deg2Rad))*2200f,p,600,true));
            route.Add(new Point("G-return",arcRadius,p,600,true));
            // Fixed evidence camera for same-region before/after refinement and coarsening.
            var beforeRefine=new Point("H-before-refinement",new Vector3(0,0,-1800),p,300);
            AddShot(beforeRefine,10,"registered-before-refinement","Same region before refinement",
                "Fixed evidence camera at z=-690 looking at the z=-500 surface region while the LOD camera is far at z=-1800.",
                obsLook,45f,true);
            route.Add(beforeRefine);
            var refined=new Point("H-after-refinement",new Vector3(0,0,-515),p,600);
            AddShot(refined,11,"registered-after-refinement","Same region after refinement",
                "Same fixed evidence camera after the LOD camera moved to z=-515; the actual mesh at the region is refined to L13.",
                obsLook,45f,true);
            route.Add(refined);
            var stableRefined=new Point("H-stationary-refined",new Vector3(0,0,-515),p,0);
            AddShot(stableRefined,12,"registered-before-coarsening","Same region before coarsening",
                "Same fixed evidence camera while the LOD camera stays stationary at z=-515 (stationary-after-refinement test).",
                obsLook,45f,true);
            route.Add(stableRefined);
            var coarsened=new Point("G-coarsen",new Vector3(0,0,-4000),p,1000);
            AddShot(coarsened,13,"registered-after-coarsening","Same region after coarsening",
                "Same fixed evidence camera after the LOD camera moved to z=-4000; the region coarsens while framing stays fixed.",
                obsLook,45f,true);
            route.Add(coarsened);
            route.Add(new Point("G-stationary-coarsened",new Vector3(0,0,-4000),p,0));
            // H: repeated fast forward/backward trajectories along the same path.
            for(int cycle=1;cycle<=2;cycle++){
                route.Add(new Point("H-repeat-approach-cycle"+cycle,new Vector3(0,0,-515),p,1000));
                route.Add(new Point("H-repeat-retreat-cycle"+cycle,new Vector3(0,0,-4000),p,1000));
            }
            return route;
        }
        void EnsureShotOrder()
        {
            // All 13 required screenshots are attached explicitly to route points.
        }
        void SetLodPolicy(Point point)
        {
            // Policy is passed to Begin; no CPU hierarchy work is performed here.
        }
        void RoutePointDistance(Vector3 a,Vector3 b,out float distance,out bool arc)
        {
            distance=Vector3.Distance(a,b);arc=false;
        }
        static void ComputeLodStats(Stage17E3Validator.Box[] keys,uint[] ix,out int[] vertexLevels,
            out int[] minLevels,out int[] maxLevels,out int[] sigKeys,out int[] sigCounts,
            out int regular,out int transition,out int distinct)
        {
            vertexLevels=new int[9];minLevels=new int[9];maxLevels=new int[9];
            for(int i=0;i<keys.Length;i++){
                int l=(int)keys[i].level;
                if(l>=5 && l<=13)vertexLevels[l-5]++;
            }
            var counts=new Dictionary<int,int>();regular=0;transition=0;
            for(int t=0;t+2<ix.Length;t+=3){
                int la=(int)keys[ix[t]].level,lb=(int)keys[ix[t+1]].level,lc=(int)keys[ix[t+2]].level;
                int lo=Math.Min(la,Math.Min(lb,lc)),hi=Math.Max(la,Math.Max(lb,lc));
                if(lo>=5 && lo<=13)minLevels[lo-5]++;
                if(hi>=5 && hi<=13)maxLevels[hi-5]++;
                if(la==lb && lb==lc)regular++;else transition++;
                int a=la,b=lb,c=lc;
                if(a>b){int s=a;a=b;b=s;} if(b>c){int s=b;b=c;c=s;} if(a>b){int s=a;a=b;b=s;}
                int sig=a*100+b*10+c;
                counts.TryGetValue(sig,out int n);counts[sig]=n+1;
            }
            var list=new List<int>(counts.Keys);list.Sort();
            sigKeys=list.ToArray();sigCounts=new int[sigKeys.Length];
            for(int i=0;i<sigKeys.Length;i++)sigCounts[i]=counts[sigKeys[i]];
            distinct=0;for(int i=0;i<vertexLevels.Length;i++)if(vertexLevels[i]>0)distinct++;
        }
        IEnumerator WaitPublished(Point point,double cameraMs,Stopwatch totalWatch,Vector3 previousPos)
        {
            Mark($"tree-begin camera={lodPosition}");
            bool submitted=false;
            double waitSubmit=0;
            var sw=Stopwatch.StartNew();
            while(!submitted){
                submitted=tree.Begin(lodPosition,point.policy);
                if(!submitted){
                    if(!string.IsNullOrEmpty(tree.Metrics.Error))break;
                    yield return null;
                }
            }
            waitSubmit=sw.Elapsed.TotalMilliseconds;
            if(!submitted){Fail("Hierarchy submission rejected "+tree.Metrics.Error);yield break;}
            Mark("tree-submitted");
            var tickWatch=Stopwatch.StartNew();
            while(tree.State==StageC4DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
            if(tree.State!=StageC4DynamicCapacity.UpdateState.Published){Fail("Hierarchy "+tree.Metrics.Error);yield break;}
            Mark($"tree-published nodes={tree.Metrics.NodeHighWater} leaves={tree.Metrics.LeafHighWater} leafCapacity={tree.Metrics.LeafCapacity} growths={tree.Metrics.Growths}");
            yield return mesh.Build(tree);
            Mark($"mesh-built error={mesh.Error} surface={mesh.SurfaceCount} triangles={mesh.TriangleCount} {mesh.DebugState}");
            if(mesh.Error!=null){
                File.WriteAllLines(Path.Combine(output,$"gpu-rejections-{step:D3}.txt"),mesh.FaultRecords);
                Fail(point.test+" camera="+lodPosition+" "+mesh.Error);yield break;
            }
            // Sequential diagnostic readbacks avoid concurrent D3D11 map failures on this device.
            var diagWatch=Stopwatch.StartNew();
            var vr=AsyncGPUReadback.Request(mesh.WorkVertices,checked((int)mesh.SurfaceCount*16),0);
            while(!vr.done)yield return null;
            if(vr.hasError){Fail($"Mesh vertex readback V={mesh.SurfaceCount} T={mesh.TriangleCount}");yield break;}
            var v=vr.GetData<Vector4>().ToArray();
            yield return null;
            var kr=AsyncGPUReadback.Request(mesh.WorkKeys,checked((int)mesh.SurfaceCount*16),0);
            while(!kr.done)yield return null;
            if(kr.hasError){Fail($"Mesh key readback V={mesh.SurfaceCount} T={mesh.TriangleCount}");yield break;}
            var k=kr.GetData<Stage17E3Validator.Box>().ToArray();
            yield return null;
            var ir=AsyncGPUReadback.Request(mesh.WorkIndices,checked((int)mesh.TriangleCount*12),0);
            while(!ir.done)yield return null;
            if(ir.hasError){Fail($"Mesh index readback V={mesh.SurfaceCount} T={mesh.TriangleCount}");yield break;}
            var ix=ir.GetData<uint>().ToArray();
            double diagnosticReadbackMs=diagWatch.Elapsed.TotalMilliseconds;
            var valWatch=Stopwatch.StartNew();
            var validation=Stage17E3Validator.Validate(v,ix,k,Path.Combine(output,$"rejections-{step:D3}.txt"));
            valWatch.Stop();
            ComputeLodStats(k,ix,out int[] vertexLevels,out int[] triangleMinLevels,out int[] triangleMaxLevels,
                out int[] transitionSignatureKeys,out int[] transitionSignatureCounts,
                out int regularTriangles,out int transitionTriangles,out int distinctOutputLevels);
            Mark($"validated edgeMs={validation.edgeMs:F1} [v={validation.vertexMs:F1} tri={validation.triangleMs:F1} dict={validation.edgesMs:F1} roots={validation.rootsMs:F1}] rayMs={validation.rayMs:F1} hashMs={validation.hashMs:F1}");
            var m=tree.Metrics;
            var rec=new Record{test=point.test,utc=DateTime.UtcNow.ToString("O"),step=step,processId=processId,
                camera=eye.transform.position,lodPosition=lodPosition,
                distanceToSurface=lodPosition.magnitude-500f,moveDistance=Vector3.Distance(previousPos,lodPosition),
                vertices=mesh.SurfaceCount,triangles=mesh.TriangleCount,geometryHash=validation.geometrySHA256,
                vertexLevels=vertexLevels,triangleMinLevels=triangleMinLevels,triangleMaxLevels=triangleMaxLevels,
                transitionSignatureKeys=transitionSignatureKeys,transitionSignatureCounts=transitionSignatureCounts,
                regularTriangles=regularTriangles,transitionTriangles=transitionTriangles,
                distinctOutputLevels=distinctOutputLevels,outputGloballyUniform=distinctOutputLevels<=1,
                nearestActiveFallbackTotal=mesh.FallbackTotal,nearestActiveFallbackInternal=mesh.FallbackInternal,
                nearestActiveFallbackFine=mesh.FallbackFine,nearestActiveFallbackFaceRep=mesh.FallbackFaceRep,
                nearestActiveFallbackNoActive=mesh.FallbackNoActive,
                validation=validation,growths=m.Growths,hierarchyBytes=m.AllocatedBytes,peakHierarchyBytes=m.PeakBytes,
                usedHierarchyBytes=m.UsedBytes,meshBytes=mesh.AllocatedBytes,peakMeshBytes=mesh.PeakBytes,
                nodeCapacity=m.NodeCapacity,leafCapacity=m.LeafCapacity,nodeHighWater=m.NodeHighWater,
                leafHighWater=m.LeafHighWater,surfaceCapacity=1048576,indexCapacity=16777216,budgetBytes=m.BudgetBytes,
                cameraMs=cameraMs,totalStepMs=totalWatch.Elapsed.TotalMilliseconds,diagnosticReadbackMs=diagnosticReadbackMs,
                gpuTimestampsAvailable=false,
                meshDispatchMs=mesh.DispatchMs,meshAllocationMs=mesh.AllocationMs,meshReadbackMs=mesh.ReadbackMs,
                treeDispatchMs=m.DispatchMs,treeAllocationMs=m.AllocationMs,treeReadbackMs=m.ReadbackMs,
                treeTotalMs=m.TotalMs,validationMs=valWatch.Elapsed.TotalMilliseconds,
                rootCell=RootCell(lodPosition),focusPoint=(lodPosition.sqrMagnitude>0?lodPosition.normalized*500f:Vector3.zero).ToString("F2")};
            rec.segments=currentSegments;rec.segment=currentSegment;
            yield return ReadHierarchyStats(rec);
            if(m.GrowthEvents.Count>0){
                foreach(var g in m.GrowthEvents)try{File.AppendAllText(Path.Combine(output,"growth-events.jsonl"),
                    JsonUtility.ToJson(new GrowthRecord{step=step,test=point.test,oldNodes=g.OldNodes,oldLeaves=g.OldLeaves,
                        nodes=g.Nodes,leaves=g.Leaves,requiredNodes=g.RequiredNodes,requiredLeaves=g.RequiredLeaves})+ "\n");}catch{}
            }
            Mark("stats-read");
            if(point.test=="H-stationary-refined" && point.shots.Count>0) yield return HashPublishedLeaves(rec);
            if(!validation.passed){
                yield return DumpQefDiagnostics(mesh.SurfaceCount,step);
                if(continueOnFailure){
                    diagnosticRejections++;
                    File.AppendAllText(Path.Combine(output,"failure-samples.jsonl"),JsonUtility.ToJson(rec)+"\n");
                    Mark("validation-rejected diagnostic-continue");
                    step++;yield break;
                }
                DrawBuffers(mesh.WorkVertices,mesh.WorkIndices,mesh.WorkArgs);
                CaptureSet(point,rec,-1,"REJECTED","Rejected candidate","Validation rejected candidate mesh",new Vector3(0,0,-1900),0,true);
                Fail(point.test+" independent mesh validation failed at "+lodPosition);yield break;
            }
            mesh.Publish();DrawBuffers(mesh.Vertices,mesh.Indices,mesh.Args);
            if(tree.State!=StageC4DynamicCapacity.UpdateState.Published){Fail("Published view invalid after mesh build");yield break;}
            File.AppendAllText(Path.Combine(output,"samples.jsonl"),JsonUtility.ToJson(rec)+"\n");
            Mark("sample-written");
            // Capture required shots only at the scripted point endpoint, never at intermediate samples.
            if(currentSegment==currentSegments)foreach(var shot in point.shots){
                if(shot.useObserver){
                    Vector3 obsPos=new Vector3(0,0,-690);
                    observer.transform.position=obsPos;
                    CaptureShot(shot,rec,obsPos,true);
                }else{
                    eye.transform.position=rec.lodPosition;lodPosition=rec.lodPosition;
                    CaptureShot(shot,rec,rec.lodPosition,false);
                }
            }
            step++;
        }
        [Serializable] sealed class GrowthRecord
        {
            public int step,oldNodes,oldLeaves,nodes,leaves;
            public uint requiredNodes,requiredLeaves;
            public string test;
        }
        IEnumerator DumpQefDiagnostics(uint vertices,int dumpStep=-1)
        {
            if(!qefDiagnostics || mesh.WorkBaseVertices==null || mesh.WorkQefDiag==null)yield break;
            string suffix=dumpStep>=0?$"-{dumpStep:D3}":"";
            var br=AsyncGPUReadback.Request(mesh.WorkBaseVertices,checked((int)vertices*16),0);
            while(!br.done)yield return null;
            if(!br.hasError){
                var b=br.GetData<Vector4>().ToArray();yield return null;
                using(var w=new BinaryWriter(new FileStream(Path.Combine(output,"base-vertices"+suffix+".bin"),FileMode.Create,FileAccess.Write)))
                    foreach(var v in b){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}
            }
            var dr=AsyncGPUReadback.Request(mesh.WorkQefDiag,checked((int)vertices*64),0);
            while(!dr.done)yield return null;
            if(!dr.hasError){
                var d=dr.GetData<Vector4>().ToArray();
                using(var w=new BinaryWriter(new FileStream(Path.Combine(output,"qef-diag"+suffix+".bin"),FileMode.Create,FileAccess.Write)))
                    foreach(var v in d){w.Write(v.x);w.Write(v.y);w.Write(v.z);w.Write(v.w);}
            }
            yield return null;
        }
        void CaptureSet(Point point,Record rec,int number,string id,string title,string narrative,Vector3 pos,float fov,bool reject)
        {
            var shot=new Shot{number=number,id=id,title=title,narrative=narrative,lookAt=Vector3.zero,fov=55f};
            var c=observer;c.transform.position=pos;
            var s=new Shot{number=number,id=id,title=title,narrative=narrative,useObserver=true,lookAt=Vector3.zero,fov=fov};
            CaptureShot(s,rec,pos,true,reject);
        }
        IEnumerator RunRoute()
        {
            BuildRoute();EnsureShotOrder();
            var points=route;
            if(points.Count==0){Fail("Empty route");yield break;}
            Vector3 previous=points[0].position;
            previousSegmentPosition=previous;
            eye.transform.position=previous;lodPosition=previous;
            foreach(var point in points){
                if(failed)yield break;
                float pathDistance;
                if(point.arc && previous.sqrMagnitude>0){
                    float angle=Vector3.Angle(previous.normalized,point.position.normalized);
                    pathDistance=Mathf.Max(previous.magnitude,point.position.magnitude)*angle*Mathf.Deg2Rad;
                }else pathDistance=Vector3.Distance(previous,point.position);
                int segments=point.speed>0?Mathf.Clamp(Mathf.CeilToInt(pathDistance/Mathf.Max(25,point.speed*2)),1,4):1;
                for(int s=1;s<=segments;s++){
                    if(failed)yield break;
                    var totalWatch=Stopwatch.StartNew();
                    var camWatch=Stopwatch.StartNew();
                    float frac=(float)s/segments;
                    Vector3 pos;
                    if(point.arc && previous.sqrMagnitude>0){
                        Vector3 dir=Vector3.Slerp(previous.normalized,point.position.normalized,frac).normalized;
                        float radius=Mathf.Lerp(previous.magnitude,point.position.magnitude,frac);
                        pos=dir*radius;
                    }else pos=Vector3.Lerp(previous,point.position,frac);
                    eye.transform.position=pos;lodPosition=pos;
                    double cameraMs=camWatch.Elapsed.TotalMilliseconds;
                    // Capture the per-point segment metadata on the record through a small closure-free field.
                    currentSegment=s;currentSegments=segments;
                    Vector3 prevSample=previousSegmentPosition;
                    yield return WaitPublished(point,cameraMs,totalWatch,prevSample);
                    previousSegmentPosition=pos;
                }
                previous=point.position;
            }
            WriteImageManifest();
            if(continueOnFailure && diagnosticRejections>0){
                Fail("Diagnostic continue run recorded "+diagnosticRejections+" rejected sample(s); PURE_QEF is not accepted");
            }
            done=true;
        }
        IEnumerator RunHistorical()
        {
            // Exact camera/policy sequence of the preserved Phase E smoke runs
            // (uniform L5/L6, A-far x4, then B-approach to z=-737.5).
            var def=PlayerLodPolicy.Default();
            var pts=new List<Point>{
                new Point("uniform-L5",new Vector3(10000,0,0),Uniform(5),0),
                new Point("uniform-L6",new Vector3(10000,0,0),Uniform(6),0),
                new Point("A-far",new Vector3(7500,0,-550),def,0),
                new Point("A-far",new Vector3(5000,0,-1100),def,0),
                new Point("A-far",new Vector3(2500,0,-1650),def,0),
                new Point("A-far",new Vector3(0,0,-2200),def,0),
                new Point("B-approach",new Vector3(0,0,-1850),def,0),
                new Point("B-approach",new Vector3(0,0,-1500),def,0),
                new Point("B-approach",new Vector3(0,0,-1150),def,0),
                new Point("B-approach",new Vector3(0,0,-800),def,0),
                new Point("B-approach",new Vector3(0,0,-737.5f),def,0)
            };
            Vector3 prev=pts[0].position;eye.transform.position=prev;lodPosition=prev;
            currentSegments=1;
            foreach(var point in pts){
                if(failed)break;
                var totalWatch=Stopwatch.StartNew();eye.transform.position=point.position;lodPosition=point.position;
                Vector3 prevSample=prev;currentSegment=1;
                yield return WaitPublished(point,0,totalWatch,prevSample);
                prev=point.position;
            }
            WriteImageManifest();
            if(continueOnFailure && diagnosticRejections>0)
                Fail("Historical diagnostic run recorded "+diagnosticRejections+" rejected sample(s); PURE_QEF is not accepted");
            done=true;
        }
        Vector3 previousSegmentPosition;
        int currentSegment,currentSegments;
        void CaptureShot(Shot shot,Record rec,Vector3 camPos,bool observerCamera,bool rejected=false)
        {
            var c=observerCamera?observer:eye;
            c.transform.position=camPos;
            c.fieldOfView=shot.fov;c.aspect=16f/9f;
            Vector3 forward=(shot.lookAt-camPos);
            if(forward.sqrMagnitude<1e-8f)forward=Vector3.forward;
            forward.Normalize();
            Vector3 up=shot.tangentUp?camPos.normalized:Vector3.up;
            if(Mathf.Abs(Vector3.Dot(forward,up))>.999f)up=Vector3.forward;
            c.transform.rotation=Quaternion.LookRotation(forward,up);
            c.Render();
            var old=RenderTexture.active;RenderTexture.active=target;
            var tex=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            string file;
            try{
                tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);tex.Apply();
                string active=ActiveLevels(rec.leaves);
                string[] hud=new string[]{
                    $"STAGE17 PHASE E  SHOT {shot.number:D2}  STEP {step}",
                    $"{shot.id.ToUpperInvariant()}  PID {processId}",
                    $"IMG CAM {camPos.x:F1},{camPos.y:F1},{camPos.z:F1} D {(camPos.magnitude-500f):F1}M FOV {shot.fov:F0}",
                    $"LOD CAM {rec.lodPosition.x:F1},{rec.lodPosition.y:F1},{rec.lodPosition.z:F1} D {(rec.lodPosition.magnitude-500f):F1}M",
                    $"ACTIVE {active}",
                    $"L5-9 {rec.leaves[0]},{rec.leaves[1]},{rec.leaves[2]},{rec.leaves[3]},{rec.leaves[4]}  L10-13 {rec.leaves[5]},{rec.leaves[6]},{rec.leaves[7]},{rec.leaves[8]}",
                    $"V {rec.vertices}/{rec.surfaceCapacity} T {rec.triangles}/{rec.indexCapacity} GROWTH {rec.growths}",
                    $"TOPO B{rec.validation.boundaryEdges} NM{rec.validation.nonManifoldEdges} W{rec.validation.windingConflicts} FLIP{rec.validation.flippedTriangles} DEG{rec.validation.degenerateTriangles} DUP{rec.validation.duplicateTriangles}",
                    $"INV {rec.validation.invalidVertexIndices} RAYMISS {rec.validation.missingRaySamples} RMULT {rec.validation.rayMultipleHits} COMP {rec.validation.components} EULER {rec.validation.euler} EDGE1 {rec.validation.edgesUsedOnce}",
                    $"HASH {rec.geometryHash.Substring(0,16)} PASS {rec.validation.passed} {shot.mode.ToUpperInvariant()}"
                };
                DrawHud(tex,hud);
                file=rejected?$"REJECTED-{step:D3}-{shot.id}.png":$"{shot.number:D2}-{shot.id}.png";
                File.WriteAllBytes(Path.Combine(output,file),tex.EncodeToPNG());
                var ir=new ImageRecord{file=file,shotNumber=shot.number,shotId=shot.id,title=shot.title,narrative=shot.narrative,
                    mode=shot.mode,utc=DateTime.UtcNow.ToString("O"),geometryHash=rec.geometryHash,
                    source="Unity Camera.Render to 1280x720 RenderTexture from GPU-generated vertex/index buffers (shaded pass plus triangle-edge wire pass); HUD composited into the captured frame",
                    renderCamera=observerCamera?"fixed-evidence-camera":"lod-camera",
                    activeLevels=ActiveLevels(rec.leaves),rootCell=RootCell(camPos),lodRootCell=rec.rootCell,
                    camera=camPos,lodPosition=rec.lodPosition,lookAt=shot.lookAt,cameraFov=shot.fov,
                    distanceToSurface=camPos.magnitude-500f,lodDistanceToSurface=rec.lodPosition.magnitude-500f,
                    leaves=(uint[])rec.leaves.Clone(),vertices=rec.vertices,triangles=rec.triangles,
                    nodeCapacity=(uint)rec.nodeCapacity,leafCapacity=(uint)rec.leafCapacity,
                    surfaceCapacity=(uint)rec.surfaceCapacity,indexCapacity=(uint)rec.indexCapacity,
                    hierarchyBytes=rec.hierarchyBytes,meshBytes=rec.meshBytes,budgetBytes=rec.budgetBytes,
                    validationPassed=rec.validation.passed,boundaryEdges=rec.validation.boundaryEdges,
                    nonManifoldEdges=rec.validation.nonManifoldEdges,windingConflicts=rec.validation.windingConflicts,
                    flippedTriangles=rec.validation.flippedTriangles,degenerateTriangles=rec.validation.degenerateTriangles,
                    duplicateTriangles=rec.validation.duplicateTriangles,invalidVertexIndices=rec.validation.invalidVertexIndices,
                    missingRaySamples=rec.validation.missingRaySamples,components=rec.validation.components,euler=rec.validation.euler,
                    publishedNodeCount=rec.publishedNodeCount,validation=rec.validation,
                    step=step,processId=processId,growths=rec.growths,refined=(int)rec.refined,coarsened=(int)rec.coarsened};
                images.Add(ir);
                File.WriteAllText(Path.Combine(output,file+".json"),JsonUtility.ToJson(ir,true));
                File.AppendAllText(Path.Combine(output,"screenshots.jsonl"),JsonUtility.ToJson(ir)+"\n");
                Mark($"captured {file}");
            }finally{RenderTexture.active=old;Destroy(tex);}
        }
        IEnumerator ReadHierarchyStats(Record rec)
        {
            var stats=AsyncGPUReadback.Request(tree.PublishedStats);
            while(!stats.done)yield return null;
            if(stats.hasError)throw new InvalidOperationException("Hierarchy stats readback");
            var d=stats.GetData<uint>();rec.leaves=new uint[9];
            for(int i=0;i<9;i++)rec.leaves[i]=d[i];
            rec.refined=d[12];rec.coarsened=d[13];
            // C4 stats word 14 is the current published node count when valid.
            rec.publishedNodeCount=checked((int)d[14]);
            rec.activeLevels=ActiveLevels(rec.leaves);
        }
        IEnumerator HashPublishedLeaves(Record rec)
        {
            int leafCount=0;for(int i=0;i<rec.leaves.Length;i++)leafCount=checked(leafCount+(int)rec.leaves[i]);
            if(leafCount<=0)yield break;
            var request=AsyncGPUReadback.Request(tree.PublishedLeaves,checked(leafCount*4),0);
            while(!request.done)yield return null;
            if(request.hasError)throw new InvalidOperationException("Hierarchy leaf hash readback failed");
            var data=request.GetData<uint>();
            byte[] raw=new byte[8+data.Length*4];
            Buffer.BlockCopy(BitConverter.GetBytes(rec.publishedNodeCount),0,raw,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes(data.Length),0,raw,4,4);
            for(int i=0;i<data.Length;i++){
                uint x=data[i];int o=8+i*4;
                raw[o]=(byte)(x&255);raw[o+1]=(byte)((x>>8)&255);raw[o+2]=(byte)((x>>16)&255);raw[o+3]=(byte)((x>>24)&255);
            }
            string hash;using(var sha=SHA256.Create()){
                var h=sha.ComputeHash(raw);var sb=new System.Text.StringBuilder(h.Length*2);
                foreach(byte b in h)sb.Append(b.ToString("x2"));hash=sb.ToString();
            }
            rec.hierarchySHA256=hash;
            var record=new HierarchyHashRecord{test=rec.test,utc=DateTime.UtcNow.ToString("O"),step=step,
                nodeCount=rec.publishedNodeCount,leafCount=leafCount,leafCounts=(uint[])rec.leaves.Clone(),
                hierarchyBytes=rec.hierarchyBytes,nodeCapacity=rec.nodeCapacity,leafCapacity=rec.leafCapacity,
                hierarchySHA256=hash,
                definition="SHA-256 over little-endian publishedNodeCount (int32), leafCount (int32) and the published C4 leaf-node index array (leafCount x uint32) in GPU scatter order, read back after the validated adaptive update at H-stationary-refined. Diagnostic hierarchy hash only."};
            File.WriteAllText(Path.Combine(output,"hierarchy-hash.json"),JsonUtility.ToJson(record,true));
            Mark("hierarchy-hash +"+hash);
        }
        void WriteImageManifest()
        {
            // screenshots.jsonl is appended at capture time; keep one JSON array as well.
            if(images.Count>0){
                var sb=new System.Text.StringBuilder();sb.Append("[\n");
                for(int i=0;i<images.Count;i++){sb.Append(JsonUtility.ToJson(images[i],true));sb.Append(i+1<images.Count?",\n":"\n");}
                sb.Append("]\n");File.WriteAllText(Path.Combine(output,"screenshots.json"),sb.ToString());
            }
        }
        IEnumerator RunUniform()
        {
            var observations=new List<UniformProbe>();
            int originalStep=step;
            // Supported uniform levels L5..L10 are generated and validated independently.
            for(int level=5;level<=10 && !failed;level++){
                step++;Mark($"uniform-L{level} begin");
                eye.transform.position=new Vector3(10000,0,0);lodPosition=eye.transform.position;
                var point=new Point("uniform-L"+level,eye.transform.position,Uniform(level),0);
                var probe=new UniformProbe{level=level,step=step};
                bool submitted=false;var sw=Stopwatch.StartNew();
                while(!submitted){submitted=tree.Begin(lodPosition,point.policy);if(!submitted){if(!string.IsNullOrEmpty(tree.Metrics.Error))break;yield return null;}}
                if(!submitted){probe.status="FAILED_SUBMIT";probe.error=tree.Metrics.Error;observations.Add(probe);Fail($"Uniform L{level} rejected: {tree.Metrics.Error}");yield break;}
                while(tree.State==StageC4DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
                if(tree.State!=StageC4DynamicCapacity.UpdateState.Published){
                    probe.status="FAILED_HIERARCHY";probe.error=tree.Metrics.Error;
                    probe.growths=tree.Metrics.Growths;probe.hierarchyBytes=tree.Metrics.AllocatedBytes;probe.peakHierarchyBytes=tree.Metrics.PeakBytes;probe.budgetBytes=tree.Metrics.BudgetBytes;
                    observations.Add(probe);Fail($"Uniform L{level} hierarchy: {tree.Metrics.Error}");yield break;
                }
                yield return mesh.Build(tree);
                if(mesh.Error!=null){
                    probe.status="GPU_REJECTED";probe.error=mesh.Error;observations.Add(probe);Fail($"Uniform L{level} GPU: {mesh.Error}");yield break;
                }
                var vr=AsyncGPUReadback.Request(mesh.WorkVertices,checked((int)mesh.SurfaceCount*16),0);while(!vr.done)yield return null;
                if(vr.hasError){probe.status="READBACK_VERTEX_ERROR";observations.Add(probe);Fail($"Uniform L{level} vertex readback");yield break;}
                var v=vr.GetData<Vector4>().ToArray();yield return null;
                var kr=AsyncGPUReadback.Request(mesh.WorkKeys,checked((int)mesh.SurfaceCount*16),0);while(!kr.done)yield return null;
                if(kr.hasError){probe.status="READBACK_KEY_ERROR";observations.Add(probe);Fail($"Uniform L{level} key readback");yield break;}
                var k=kr.GetData<Stage17E3Validator.Box>().ToArray();yield return null;
                var ir=AsyncGPUReadback.Request(mesh.WorkIndices,checked((int)mesh.TriangleCount*12),0);while(!ir.done)yield return null;
                if(ir.hasError){probe.status="READBACK_INDEX_ERROR";observations.Add(probe);Fail($"Uniform L{level} index readback");yield break;}
                var ix=ir.GetData<uint>().ToArray();
                var val=Stage17E3Validator.Validate(v,ix,k,Path.Combine(output,$"rejections-uniform-L{level}.txt"));
                var m=tree.Metrics;uint[] leaves=null;
                var stats=AsyncGPUReadback.Request(tree.PublishedStats);while(!stats.done)yield return null;
                if(!stats.hasError){var d=stats.GetData<uint>();leaves=new uint[9];for(int i=0;i<9;i++)leaves[i]=d[i];}
                probe.status=val.passed?"VALIDATED":"VALIDATION_FAILED";
                probe.error=val.passed?null:"independent validation";
                probe.validation=val;probe.geometryHash=val.geometrySHA256;probe.activeLevels=ActiveLevels(leaves);
                probe.vertices=mesh.SurfaceCount;probe.triangles=mesh.TriangleCount;probe.leaves=leaves;
                probe.growths=m.Growths;probe.nodeCapacity=m.NodeCapacity;probe.leafCapacity=m.LeafCapacity;
                probe.nodeHighWater=m.NodeHighWater;probe.leafHighWater=m.LeafHighWater;
                probe.hierarchyBytes=m.AllocatedBytes;probe.peakHierarchyBytes=m.PeakBytes;
                probe.meshBytes=mesh.AllocatedBytes;probe.meshPeakBytes=mesh.PeakBytes;probe.budgetBytes=m.BudgetBytes;
                observations.Add(probe);
                File.AppendAllText(Path.Combine(output,"uniform-probes.jsonl"),JsonUtility.ToJson(probe)+"\n");
                Mark($"uniform-L{level} {probe.status} V={mesh.SurfaceCount} T={mesh.TriangleCount} leaves={m.LeafHighWater}");
                if(!val.passed){
                    DrawBuffers(mesh.WorkVertices,mesh.WorkIndices,mesh.WorkArgs);
                    var rec=new Record{step=step,processId=processId,test=point.test,utc=DateTime.UtcNow.ToString("O"),
                        camera=lodPosition,lodPosition=lodPosition,vertices=mesh.SurfaceCount,triangles=mesh.TriangleCount,
                        validation=val,leaves=leaves,geometryHash=val.geometrySHA256,hierarchyBytes=m.AllocatedBytes,
                        nearestActiveFallbackTotal=mesh.FallbackTotal,nearestActiveFallbackInternal=mesh.FallbackInternal,
                        nearestActiveFallbackFine=mesh.FallbackFine,nearestActiveFallbackFaceRep=mesh.FallbackFaceRep,
                        nearestActiveFallbackNoActive=mesh.FallbackNoActive,
                        peakHierarchyBytes=m.PeakBytes,meshBytes=mesh.AllocatedBytes,peakMeshBytes=mesh.PeakBytes,
                        nodeCapacity=m.NodeCapacity,leafCapacity=m.LeafCapacity,surfaceCapacity=1048576,indexCapacity=16777216,budgetBytes=m.BudgetBytes,
                        nodeHighWater=m.NodeHighWater,leafHighWater=m.LeafHighWater,growths=m.Growths,rootCell=RootCell(lodPosition),
                        focusPoint=(lodPosition.sqrMagnitude>0?lodPosition.normalized*500f:Vector3.zero).ToString("F2")};
                    pulseUniformMesh(rec);
                    Fail($"Uniform L{level} independent validation failed V={mesh.SurfaceCount} T={mesh.TriangleCount}");yield break;
                }
                mesh.Publish();DrawBuffers(mesh.Vertices,mesh.Indices,mesh.Args);
            }
            // Explicit probes for levels L11..L13: the validated C4 bank plan plus the
            // fixed 5 GiB budget rejects these before allocating an unsupported mesh.
            for(int level=11;level<=13 && !failed;level++){
                step++;Mark($"uniform-L{level} unsupported probe begin");
                eye.transform.position=new Vector3(10000,0,0);lodPosition=eye.transform.position;
                var probe=new UniformProbe{level=level,step=step};
                bool submitted=false;
                for(int guard=0;guard<600 && !submitted;guard++){
                    submitted=tree.Begin(lodPosition,Uniform(level));
                    if(!submitted)yield return null;
                }
                if(!submitted){
                    probe.status="UNSUPPORTED_CAPACITY_REJECTED";probe.error=tree.Metrics.Error;
                    probe.growths=tree.Metrics.Growths;probe.hierarchyBytes=tree.Metrics.AllocatedBytes;
                    probe.peakHierarchyBytes=tree.Metrics.PeakBytes;probe.budgetBytes=tree.Metrics.BudgetBytes;
                    probe.nodeCapacity=tree.Metrics.NodeCapacity;probe.leafCapacity=tree.Metrics.LeafCapacity;
                    probe.nodeHighWater=tree.Metrics.NodeHighWater;probe.leafHighWater=tree.Metrics.LeafHighWater;
                    observations.Add(probe);
                    File.AppendAllText(Path.Combine(output,"uniform-probes.jsonl"),JsonUtility.ToJson(probe)+"\n");
                    Mark($"uniform-L{level} {probe.status} error={probe.error}");
                    continue;
                }
                while(tree.State==StageC4DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
                var m=tree.Metrics;
                if(tree.State==StageC4DynamicCapacity.UpdateState.Rejected){
                    probe.status="UNSUPPORTED_CAPACITY_REJECTED";probe.error=m.Error;
                    probe.growths=m.Growths;probe.hierarchyBytes=m.AllocatedBytes;probe.peakHierarchyBytes=m.PeakBytes;probe.budgetBytes=m.BudgetBytes;
                    probe.nodeCapacity=m.NodeCapacity;probe.leafCapacity=m.LeafCapacity;probe.nodeHighWater=m.NodeHighWater;probe.leafHighWater=m.LeafHighWater;
                    observations.Add(probe);
                    File.AppendAllText(Path.Combine(output,"uniform-probes.jsonl"),JsonUtility.ToJson(probe)+"\n");
                    Mark($"uniform-L{level} {probe.status} error={probe.error}");
                }else{
                    // If a policy unexpectedly fits in capacity, validate the generated mesh too.
                    probe.status="PUBLISHED_UNEXPECTED";
                    probe.error=null;
                    probe.growths=m.Growths;probe.hierarchyBytes=m.AllocatedBytes;probe.peakHierarchyBytes=m.PeakBytes;probe.budgetBytes=m.BudgetBytes;
                    probe.nodeCapacity=m.NodeCapacity;probe.leafCapacity=m.LeafCapacity;probe.nodeHighWater=m.NodeHighWater;probe.leafHighWater=m.LeafHighWater;
                    observations.Add(probe);
                    File.AppendAllText(Path.Combine(output,"uniform-probes.jsonl"),JsonUtility.ToJson(probe)+"\n");
                    Fail($"Uniform L{level} was unexpectedly published; capacity assumption invalid");yield break;
                }
            }
            if(!failed){step=originalStep;done=true;}
        }
        void pulseUniformMesh(Record rec)
        {
            var shot=new Shot{number=0,id="UNIFORM-REJECTED",title="Rejected uniform mesh",narrative="Independent validation rejected this uniform mesh",useObserver=true,lookAt=Vector3.zero,fov=55f};
            CaptureShot(shot,rec,new Vector3(0,0,-1900),true,true);
        }
        // ---- Compact deterministic 5x7 HUD compositor (diagnostic overlay only) ----
        static readonly Dictionary<char,string[]> Glyph=BuildGlyphs();
        static Dictionary<char,string[]> BuildGlyphs()
        {
            var g=new Dictionary<char,string[]>();
            void A(char c,params string[] rows){g[c]=rows;}
            A(' ', "     ","     ","     ","     ","     ","     ","     ");
            A('A', " ### ","#   #","#   #","#####","#   #","#   #","#   #");
            A('B', "#### ","#   #","#   #","#### ","#   #","#   #","#### ");
            A('C', " ### ","#   #","#    ","#    ","#    ","#   #"," ### ");
            A('D', "#### ","#   #","#   #","#   #","#   #","#   #","#### ");
            A('E', "#####","#    ","#    ","#### ","#    ","#    ","#####");
            A('F', "#####","#    ","#    ","#### ","#    ","#    ","#    ");
            A('G', " ### ","#   #","#    ","# ###","#   #","#   #"," ### ");
            A('H', "#   #","#   #","#   #","#####","#   #","#   #","#   #");
            A('I', " ### ","  #  ","  #  ","  #  ","  #  ","  #  "," ### ");
            A('J', "  ###","   # ","   # ","   # ","   # ","#  # "," ##  ");
            A('K', "#   #","#  # ","# #  ","##   ","# #  ","#  # ","#   #");
            A('L', "#    ","#    ","#    ","#    ","#    ","#    ","#####");
            A('M', "#   #","## ##","# # #","# # #","#   #","#   #","#   #");
            A('N', "#   #","##  #","# # #","#  ##","#   #","#   #","#   #");
            A('O', " ### ","#   #","#   #","#   #","#   #","#   #"," ### ");
            A('P', "#### ","#   #","#   #","#### ","#    ","#    ","#    ");
            A('Q', " ### ","#   #","#   #","#   #","# # #","#  # "," ## #");
            A('R', "#### ","#   #","#   #","#### ","# #  ","#  # ","#   #");
            A('S', " ### ","#   #","#    "," ### ","    #","#   #"," ### ");
            A('T', "#####","  #  ","  #  ","  #  ","  #  ","  #  ","  #  ");
            A('U', "#   #","#   #","#   #","#   #","#   #","#   #"," ### ");
            A('V', "#   #","#   #","#   #","#   #","#   #"," # # ","  #  ");
            A('W', "#   #","#   #","#   #","# # #","# # #","## ##","#   #");
            A('X', "#   #","#   #"," # # ","  #  "," # # ","#   #","#   #");
            A('Y', "#   #","#   #"," # # ","  #  ","  #  ","  #  ","  #  ");
            A('Z', "#####","    #","   # ","  #  "," #   ","#    ","#####");
            A('0', " ### ","#   #","#  ##","# # #","##  #","#   #"," ### ");
            A('1', "  #  "," ##  ","  #  ","  #  ","  #  ","  #  "," ### ");
            A('2', " ### ","#   #","    #","   # ","  #  "," #   ","#####");
            A('3', "#####","   # ","  #  ","   # ","    #","#   #"," ### ");
            A('4', "   # ","  ## "," # # ","#  # ","#####","   # ","   # ");
            A('5', "#####","#    ","#### ","    #","    #","#   #"," ### ");
            A('6', "  ## "," #   ","#    ","#### ","#   #","#   #"," ### ");
            A('7', "#####","    #","   # ","  #  "," #   "," #   "," #   ");
            A('8', " ### ","#   #","#   #"," ### ","#   #","#   #"," ### ");
            A('9', " ### ","#   #","#   #"," ####","    #","   # "," ##  ");
            A('.', "     ","     ","     ","     ","     "," ##  "," ##  ");
            A(',', "     ","     ","     ","     "," ##  "," ##  "," #   ");
            A(':', "     "," ##  "," ##  ","     "," ##  "," ##  ","     ");
            A('-', "     ","     ","     ","#####","     ","     ","     ");
            A('+', "     ","  #  ","  #  ","#####","  #  ","  #  ","     ");
            A('=', "     ","     ","#####","     ","#####","     ","     ");
            A('/', "    #","    #","   # ","  #  "," #   ","#    ","#    ");
            A('(', "   # ","  #  "," #   "," #   "," #   ","  #  ","   # ");
            A(')', " #   ","  #  ","   # ","   # ","   # ","  #  "," #   ");
            A('[', " ### "," #   "," #   "," #   "," #   "," #   "," ### ");
            A(']', " ### ","   # ","   # ","   # ","   # ","   # "," ### ");
            A('_', "     ","     ","     ","     ","     ","     ","#####");
            A('#', " # # "," # # ","#####"," # # ","#####"," # # "," # # ");
            A('%', "##  #","## # ","   # ","  #  "," #   "," # ##","#  ##");
            A('?', " ### ","#   #","    #","   # ","  #  ","     ","  #  ");
            return g;
        }
        static void DrawHud(Texture2D tex,string[] lines)
        {
            int scale=2,pad=8,lineH=18,glyphW=12,panelW=0;
            foreach(var l in lines)panelW=Mathf.Max(panelW,l.Length*glyphW);
            panelW+=pad*2;int panelH=lines.Length*lineH+pad*2;
            panelW=Mathf.Min(panelW,tex.width);panelH=Mathf.Min(panelH,tex.height);
            var px=tex.GetPixels32();
            int w=tex.width,h=tex.height;
            for(int y=0;y<panelH;y++)for(int x=0;x<panelW;x++){
                int idx=(h-1-y)*w+x;var c=px[idx];
                px[idx]=new Color32((byte)(c.r*0.34f),(byte)(c.g*0.34f),(byte)(c.b*0.34f),255);
            }
            for(int li=0;li<lines.Length;li++){
                string line=lines[li].ToUpperInvariant();
                int top=pad+li*lineH;
                for(int ci=0;ci<line.Length;ci++){
                    char ch=line[ci];
                    if(!Glyph.TryGetValue(ch,out var rows))Glyph.TryGetValue('?',out rows);
                    if(rows==null)continue;
                    int left=pad+ci*glyphW;
                    for(int gy=0;gy<7;gy++)for(int gx=0;gx<5;gx++){
                        if(rows[gy][gx]!='#')continue;
                        for(int sy=0;sy<scale;sy++)for(int sx=0;sx<scale;sx++){
                            int x=left+gx*scale+sx,y=top+gy*scale+sy;
                            if(x<0||x>=w||y<0||y>=h)continue;
                            px[(h-1-y)*w+x]=new Color32(238,246,255,255);
                        }
                    }
                }
            }
            tex.SetPixels32(px);tex.Apply();
        }
        void OnDestroy()
        {
            if(eye && eyeDraw!=null)eye.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque,eyeDraw);
            if(observer && observerDraw!=null)observer.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque,observerDraw);
            eyeDraw?.Dispose();observerDraw?.Dispose();mesh?.Dispose();tree?.Dispose();
            if(target){target.Release();Destroy(target);}if(material)Destroy(material);
        }
    }
}
