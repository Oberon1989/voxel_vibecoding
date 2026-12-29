using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.PhaseC;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace VoxelPlanetStage17.Interactive
{
    // Diagnostic view of the actual C4 GPU hierarchy. No terrain mesh is generated.
    public sealed class Stage17InteractiveDemo : MonoBehaviour
    {
        // Diagnostic drawing has its own capacity. It never limits the C4 hierarchy.
        const int SelectionCapacity=1048576, MarkerLayer=30;
        const string EvidenceRoot="C:/unitydev/voxel/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/C4_InteractiveEvidence";
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        readonly PlayerLodPolicy policy=PlayerLodPolicy.Default();
        StageC4DynamicCapacity manager;
        ComputeShader view;
        ComputeBuffer selected,args,counters,packet,radiiBuffer;
        AsyncGPUReadbackRequest readback;
        Material solid,wire;
        Camera eye,overview;
        Transform player;
        GameObject marker,reference,detail;
        RenderTexture inset;
        bool reading,waiting,hasPublished,automatic,failed,showWire=true,showCells=true,showInset=true,showRoots=true;
        bool forceSubmit,ack;
        Vector3 submitted,publishedPosition;
        uint[] values=new uint[60];
        string error="",runId,output;
        float yaw,pitch,speed=35,moveMs;
        double lastSubmit,lastPublish;
        int selectKernel,finishKernel,sequence,waypoint;
        double captureAt;
        uint stationaryHash0,stationaryHash1;
        string stationaryTest;
        bool stationarySeen,observedRefine,observedCoarsen;
        long repeatPeak;
        double nextPathSample;
        StreamWriter pathLog;
        GameObject rootGrid;
        CommandBuffer diagnosticDraw;
        RenderTexture backgroundTarget;
        bool backgroundIssued,backgroundAck,segmentReady,captureQueued;
        int segmentStep,segmentSteps,captureIndex;
        string captureTest;
        Vector3 segmentStart;
        public Vector3 startPosition=new Vector3(0,0,-520);
        public Vector3 routeDirection=Vector3.right;
        public float routeDurationSeconds=2;
        public float travelSpeed=120,fastTravelSpeed=2500,thresholdTravelSpeed=30;
        public float simulationStepSeconds=.8333333f,waypointWaitSeconds=.1f;
        public int maxSegmentSteps=4;
        double simulationTime,segmentDuration;
        public bool BackgroundDone {get;private set;}
        public bool BackgroundReady {get{return manager!=null && player!=null && !failed;}}
        public bool BackgroundFailed {get{return failed;}}
        public string BackgroundError {get{return error;}}
        readonly List<Step> path=new List<Step>();
        Step target,previous;
        float travel;
        enum Mode { Idle, Moving, Awaiting, Capture }
        Mode mode;
        [Serializable] sealed class Step
        {
            public string test;
            public Vector3 position;
            public bool capture;
            public Step(string t,Vector3 p,bool c=false){test=t;position=p;capture=c;}
        }
        [Serializable] sealed class Sample
        {
            public string test,utc,run,source,hash,flags,phase;
            public int index,waypoint,balanceIterations;
            public Vector3 camera,published;
            public uint[] levels,neighborProbes;
            public uint nodes,leaves,refined,coarsened,validationErrors,treeErrors,selectionErrors,selected;
            public int nodeCapacity,leafCapacity,growths;
            public long allocatedBytes,peakBytes,usedBytes;
            public double dispatchMs,readbackMs,allocationMs,transactionMs,cameraUpdateMs;
            public string gpu,api;
        }
        [Serializable] sealed class CaptureInfo
        {public string test,utc,source,hash,phase,view;public bool wire;public int index;public Vector3 camera,published;public uint[] levels;}
        [Serializable] sealed class PathSample
        {public string utc,test,phase;public Vector3 camera,published;public int waypoint;public double simulationSeconds;}
        static readonly Color[] Colors={
            new Color(.28f,.45f,.95f),new Color(.15f,.72f,.95f),new Color(.10f,.85f,.72f),
            new Color(.32f,.83f,.31f),new Color(.75f,.87f,.18f),new Color(1,.70f,.13f),
            new Color(1,.43f,.12f),new Color(1,.23f,.27f),new Color(.96f,.27f,.68f)};
        void Start()
        {
            try {
                runId=Environment.GetEnvironmentVariable("STAGE17_INTERACTIVE_RUN")??("manual-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss",Inv));
                foreach(char c in runId)if(!char.IsLetterOrDigit(c) && c!='-' && c!='_')throw new Exception("Invalid run ID");
                output=Path.Combine(EvidenceRoot,runId);Directory.CreateDirectory(output);
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)throw new Exception("Direct3D11 required");
                ComputeShader Load(string n){var s=Resources.Load<ComputeShader>(n);if(!s)throw new Exception("Missing "+n);return s;}
                manager=new StageC4DynamicCapacity(Load("StageC4DynamicHierarchy"),Load("StageC4DynamicNeighbors"),
                    Load("StageC4DynamicLeaves"),Load("StageC4DynamicStats"),Load("StageC4DynamicValidation"),
                    1048576,1048576,0,5L<<30);
                view=Load("Stage17InteractiveView");selectKernel=view.FindKernel("SelectLeaves");finishKernel=view.FindKernel("Finish");
                selected=new ComputeBuffer(SelectionCapacity,4);
                args=new ComputeBuffer(4,4,ComputeBufferType.Raw|ComputeBufferType.IndirectArguments);
                counters=new ComputeBuffer(20,4);packet=new ComputeBuffer(60,4);
                radiiBuffer=new ComputeBuffer(8,4);
                var radii=new float[8];for(int i=0;i<8;i++)radii[i]=policy.RadiusForLevel(i+6);
                radiiBuffer.SetData(radii);
                var shader=Shader.Find("Stage17/InteractiveCells");
                if(!shader || !shader.isSupported)throw new Exception("Diagnostic cell shader unavailable");
                solid=new Material(shader);wire=new Material(shader);wire.SetFloat("_Wire",1);wire.SetFloat("_DepthWrite",0);
                CreateView();
                submitted=publishedPosition=new Vector3(0,0,-520);
                player.position=Application.isBatchMode?startPosition:submitted;AimAtOrigin();
                File.WriteAllText(Path.Combine(output,"session.txt"),"Unity Play Mode\n"+Application.unityVersion+"\n"+
                    SystemInfo.graphicsDeviceName+"\n"+SystemInfo.graphicsDeviceType+"\n"+DateTime.UtcNow.ToString("O",Inv));
            }catch(Exception e){Fail(e.Message);}
        }
        GameObject Sphere(string name,float scale,Color color,int layer=0)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Sphere);o.name=name;o.layer=layer;
            o.transform.localScale=Vector3.one*scale;
            var collider=o.GetComponent<Collider>();if(collider)Destroy(collider);
            var mat=new Material(Shader.Find("Standard"));mat.color=color;o.GetComponent<Renderer>().sharedMaterial=mat;
            return o;
        }
        void CreateView()
        {
            reference=Sphere("Nominal 500 m reference sphere — diagnostic only",1000,new Color(.13f,.20f,.27f));
            var light=new GameObject("Diagnostic light").AddComponent<Light>();light.type=LightType.Directional;
            light.transform.rotation=Quaternion.Euler(35,-35,0);light.intensity=1.2f;
            var rig=new GameObject("C4 camera and LOD input");player=rig.transform;
            eye=rig.AddComponent<Camera>();eye.nearClipPlane=.1f;eye.farClipPlane=12000;eye.renderingPath=RenderingPath.Forward;
            eye.clearFlags=CameraClearFlags.SolidColor;eye.backgroundColor=new Color(.025f,.035f,.055f);
            eye.cullingMask=~(1<<MarkerLayer);
            if(Application.isBatchMode){
                backgroundTarget=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32);
                backgroundTarget.Create();eye.targetTexture=backgroundTarget;eye.enabled=false;
                diagnosticDraw=new CommandBuffer{name="Stage 17 published GPU leaves"};
                eye.AddCommandBuffer(CameraEvent.AfterEverything,diagnosticDraw);
            }
            marker=Sphere("Camera position marker",3,Color.white,MarkerLayer);
            var overviewObject=new GameObject("Diagnostic overview");overview=overviewObject.AddComponent<Camera>();
            overview.clearFlags=CameraClearFlags.SolidColor;overview.backgroundColor=eye.backgroundColor;
            overview.nearClipPlane=1;overview.farClipPlane=12000;overview.depth=-10;overview.renderingPath=RenderingPath.Forward;
            inset=new RenderTexture(Application.isBatchMode?1280:320,Application.isBatchMode?720:220,16);
            inset.Create();overview.targetTexture=inset;
            if(Application.isBatchMode)overview.AddCommandBuffer(CameraEvent.AfterEverything,diagnosticDraw);
            detail=new GameObject("50 m detail radius");
            rootGrid=new GameObject("L5 root boundaries");
            var vertices=new List<Vector3>();var indices=new List<int>();
            for(int axis=0;axis<3;axis++)for(int a=0;a<=8;a++)for(int b=0;b<=8;b++){
                Vector3 p=Vector3.zero,q=Vector3.zero;
                p[axis]=-512;q[axis]=512;p[(axis+1)%3]=q[(axis+1)%3]=-512+128*a;
                p[(axis+2)%3]=q[(axis+2)%3]=-512+128*b;
                indices.Add(vertices.Count);vertices.Add(p);indices.Add(vertices.Count);vertices.Add(q);
            }
            var mesh=new Mesh{name="L5 diagnostic root grid"};mesh.SetVertices(vertices);mesh.SetIndices(indices,MeshTopology.Lines,0);
            rootGrid.AddComponent<MeshFilter>().sharedMesh=mesh;
            var rootRenderer=rootGrid.AddComponent<MeshRenderer>();
            var rootMaterial=new Material(Shader.Find("Unlit/Color"));rootMaterial.color=new Color(.27f,.43f,.65f);
            rootRenderer.sharedMaterial=rootMaterial;
            if(Application.isBatchMode){showRoots=false;rootGrid.SetActive(false);}
            for(int axis=0;axis<3;axis++){
                var ring=new GameObject("Radius guide "+axis);ring.transform.SetParent(detail.transform,false);
                var line=ring.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=96;
                line.startWidth=line.endWidth=.10f;line.material=new Material(Shader.Find("Sprites/Default"));
                line.startColor=line.endColor=new Color(1,.9f,.4f,.55f);
                for(int i=0;i<96;i++){
                    float a=2*Mathf.PI*i/96,c=50*Mathf.Cos(a),s=50*Mathf.Sin(a);
                    line.SetPosition(i,axis==0?new Vector3(0,c,s):axis==1?new Vector3(c,0,s):new Vector3(c,s,0));
                }
            }
        }
        void AimAtOrigin()
        {
            var d=-player.position;if(d.sqrMagnitude<.01f)d=Vector3.forward;
            player.rotation=Quaternion.LookRotation(d.normalized,Vector3.up);
            var e=player.eulerAngles;yaw=e.y;pitch=Mathf.DeltaAngle(0,e.x);
        }
        void Fail(string message)
        {
            failed=true;error=message;automatic=false;mode=Mode.Idle;
            if(output!=null)File.AppendAllText(Path.Combine(output,"failure.txt"),DateTime.UtcNow.ToString("O",Inv)+" "+message+" camera="+(player?player.position.ToString("F4"):"unavailable")+"\n");
            Debug.LogError("Stage17 interactive: "+message);
        }
        bool Submit(Vector3 p)
        {
            submitted=p;waiting=true;lastSubmit=Time.realtimeSinceStartupAsDouble;
            if(!manager.Begin(p,policy)) {waiting=false;if(manager.State==StageC4DynamicCapacity.UpdateState.Rejected)Fail(manager.Metrics.Error);return false;}
            return true;
        }
        void Collect()
        {
            view.SetInt("_Capacity",manager.PublishedLeafCapacity);view.SetInt("_SelectionCapacity",SelectionCapacity);
            view.SetVector("_Camera",new Vector4(submitted.x,submitted.y,submitted.z,0));
            var forward=player.forward;view.SetVector("_Forward",new Vector4(forward.x,forward.y,forward.z,0));
            counters.SetData(new uint[20]);
            view.SetBuffer(selectKernel,"_Radii",radiiBuffer);
            view.SetBuffer(selectKernel,"_Nodes",manager.PublishedNodes);view.SetBuffer(selectKernel,"_Leaves",manager.PublishedLeaves);
            view.SetBuffer(selectKernel,"_LeafState",manager.PublishedLeafState);view.SetBuffer(selectKernel,"_TreeState",manager.PublishedState);
            view.SetBuffer(selectKernel,"_Selected",selected);view.SetBuffer(selectKernel,"_Counters",counters);
            long groups=((long)manager.PublishedLeafCapacity+255)/256;
            for(long g=0;g<groups;g+=4096){
                view.SetInt("_Base",checked((int)(g*256)));view.Dispatch(selectKernel,(int)Math.Min(4096,groups-g),1,1);
            }
            view.SetBuffer(finishKernel,"_Args",args);view.SetBuffer(finishKernel,"_Counters",counters);
            view.SetBuffer(finishKernel,"_Stats",manager.PublishedStats);view.SetBuffer(finishKernel,"_Validation",manager.PublishedValidation);
            // Read-only diagnostic adapter. The validated manager remains unchanged.
            var bank=typeof(StageC4DynamicCapacity).GetField("published",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(manager);
            var balance=(ComputeBuffer)bank.GetType().GetField("BalanceStats",BindingFlags.Instance|BindingFlags.Public).GetValue(bank);
            view.SetBuffer(finishKernel,"_BalanceStats",balance);
            view.SetBuffer(finishKernel,"_TreeState",manager.PublishedState);view.SetBuffer(finishKernel,"_LeafState",manager.PublishedLeafState);
            view.SetBuffer(finishKernel,"_Packet",packet);view.Dispatch(finishKernel,1,1,1);
            readback=AsyncGPUReadback.Request(packet);reading=true;
            solid.SetBuffer("_Nodes",manager.PublishedNodes);solid.SetBuffer("_Selected",selected);
            wire.SetBuffer("_Nodes",manager.PublishedNodes);wire.SetBuffer("_Selected",selected);
        }
        void Record()
        {
            uint[] levels=new uint[9];Array.Copy(values,levels,9);
            var q=manager.Metrics;
            int iterations=0;for(int i=40;i<48;i++)if(values[i]!=0)iterations++;
            var sample=new Sample{test=automatic && target!=null?target.test:"manual",utc=DateTime.UtcNow.ToString("O",Inv),run=runId,
                source="Unity Play Mode GPU readback",index=sequence++,camera=player.position,published=publishedPosition,
                phase=mode.ToString(),waypoint=waypoint,balanceIterations=iterations,
                neighborProbes=new[]{values[57],values[58],values[59]},
                levels=levels,nodes=values[20],leaves=values[36],refined=values[12],coarsened=values[13],
                validationErrors=values[16],treeErrors=values[21],selectionErrors=values[29],selected=values[28],
                nodeCapacity=manager.PublishedNodeCapacity,leafCapacity=manager.PublishedLeafCapacity,growths=q.Growths,
                allocatedBytes=q.AllocatedBytes,peakBytes=q.PeakBytes,usedBytes=q.UsedBytes,
                dispatchMs=q.DispatchMs,readbackMs=q.ReadbackMs,allocationMs=q.AllocationMs,transactionMs=q.TotalMs,
                cameraUpdateMs=moveMs,gpu=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),
                hash=values[30].ToString("x8")+values[31].ToString("x8"),
                flags="tree="+values[21]+",validation="+values[16]+",selection="+values[29]+",balanced="+values[25]+",lod="+values[32]};
            File.AppendAllText(Path.Combine(output,"samples.jsonl"),JsonUtility.ToJson(sample)+"\n");
            string audit=Stage17BackgroundAudit.Check(values,player.position,publishedPosition);
            if(audit!=null){Fail(audit+" camera="+player.position+" submitted="+publishedPosition);return;}
            if(values[21]!=0 || values[16]!=0 || values[25]!=1 || values[29]!=0 || values[32]!=0 ||
               values[39]!=0 || Sum(levels)!=values[36])
                Fail("GPU validation or diagnostic selection failed: "+sample.flags+" position="+publishedPosition+
                    " offendingLevel="+(values[33]-1)+" distanceBits="+values[34]+" radiusBits="+values[35]);
            if(Application.isBatchMode && automatic && backgroundIssued){
                if(player.position!=submitted){Fail("Camera moved during GPU validation");return;}
                backgroundIssued=false;backgroundAck=true;
            }
            if(automatic && (mode==Mode.Awaiting || Application.isBatchMode) && target!=null && submitted==target.position){
                if(target.test=="A" || target.test=="I"){
                    if(stationarySeen && stationaryTest==target.test && (stationaryHash0!=values[30] || stationaryHash1!=values[31]))
                        Fail("Stationary hierarchy changed");
                    stationarySeen=true;stationaryTest=target.test;stationaryHash0=values[30];stationaryHash1=values[31];
                }
                if(target.test=="H"){
                    if(waypoint>=path.Count-6 && repeatPeak!=0 && q.PeakBytes>repeatPeak)
                        Fail("Repeated route increased allocation high-water mark");
                    repeatPeak=Math.Max(repeatPeak,q.PeakBytes);
                }
                observedRefine|=values[12]>0;observedCoarsen|=values[13]>0;ack=true;
            }
            lastPublish=Time.realtimeSinceStartupAsDouble;
        }
        static uint Sum(uint[] a){uint s=0;foreach(uint x in a)s+=x;return s;}
        void Update()
        {
            if(failed || manager==null || !player)return;
            if(Input.GetKeyDown(KeyCode.F1) && !automatic)StartSuite();
            if(Input.GetKeyDown(KeyCode.F2)){automatic=false;mode=Mode.Idle;}
            if(Input.GetKeyDown(KeyCode.F3))showWire=!showWire;
            if(Input.GetKeyDown(KeyCode.F4))showCells=!showCells;
            if(Input.GetKeyDown(KeyCode.F5))showInset=!showInset;
            if(Input.GetKeyDown(KeyCode.F6)){showRoots=!showRoots;if(rootGrid)rootGrid.SetActive(showRoots);}
            var sw=Stopwatch.StartNew();
            if(automatic){if(Application.isBatchMode)MoveBackground();else MoveSuite();}
            else if(!Application.isBatchMode)ManualMove();
            sw.Stop();moveMs=(float)sw.Elapsed.TotalMilliseconds;
            marker.transform.position=player.position;detail.transform.position=player.position;
            var offset=player.position.sqrMagnitude>1?player.position.normalized:Vector3.up;
            overview.transform.position=offset*1500+Vector3.up*300;
            overview.transform.LookAt(Vector3.zero);overview.enabled=showInset && !Application.isBatchMode;
            if(automatic && !Application.isBatchMode && Time.realtimeSinceStartupAsDouble>=nextPathSample){
                nextPathSample=Time.realtimeSinceStartupAsDouble+.1;
                pathLog.WriteLine(JsonUtility.ToJson(new PathSample{utc=DateTime.UtcNow.ToString("O",Inv),
                    test=target.test,phase=mode.ToString(),camera=player.position,published=publishedPosition,waypoint=waypoint}));
            }
            if(waiting){
                manager.Tick();
                if(manager.State==StageC4DynamicCapacity.UpdateState.Rejected){waiting=false;Fail(manager.Metrics.Error);return;}
                if(manager.State==StageC4DynamicCapacity.UpdateState.Published){
                    waiting=false;publishedPosition=submitted;hasPublished=true;Collect();
                }
            }
            if(reading && readback.done){
                reading=false;if(readback.hasError){Fail("Diagnostic readback failed");return;}
                var d=readback.GetData<uint>();for(int i=0;i<60;i++)values[i]=d[i];Record();
            }
            bool need=!hasPublished || (player.position-publishedPosition).sqrMagnitude>.0025f;
            if(!Application.isBatchMode && !waiting && !reading && !failed && (!automatic || mode==Mode.Awaiting || mode==Mode.Moving) &&
                (need || forceSubmit) && Time.realtimeSinceStartupAsDouble-lastSubmit>.1){
                forceSubmit=false;Submit(player.position);
            }
            if(Application.isBatchMode && forceSubmit && !waiting && !reading && !failed){
                forceSubmit=false;backgroundIssued=true;
                if(!Submit(player.position) && !failed){backgroundIssued=false;forceSubmit=true;}
            }
            if(hasPublished && showCells && !reading){
                if(Application.isBatchMode){
                    diagnosticDraw.Clear();
                    int count=checked((int)values[28]);
                    diagnosticDraw.DrawProcedural(Matrix4x4.identity,solid,0,MeshTopology.Triangles,36,count);
                    if(showWire)diagnosticDraw.DrawProcedural(Matrix4x4.identity,wire,0,MeshTopology.Lines,36,count);
                }else{
                    var bounds=new Bounds(Vector3.zero,Vector3.one*2048);
                    Graphics.DrawProceduralIndirect(solid,bounds,MeshTopology.Triangles,args,0,eye,null,ShadowCastingMode.Off,false);
                    if(showWire)Graphics.DrawProceduralIndirect(wire,bounds,MeshTopology.Lines,args,0,eye,null,ShadowCastingMode.Off,false);
                }
            }
        }
        void ManualMove()
        {
            if(Input.GetMouseButton(0) && !new Rect(0,0,390,Screen.height).Contains(new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y))){
                yaw+=Input.GetAxisRaw("Mouse X")*3;pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*3,-89,89);
                player.rotation=Quaternion.Euler(pitch,yaw,0);
            }
            speed=Mathf.Clamp(speed*Mathf.Exp(Input.mouseScrollDelta.y*.15f),1,3000);
            float s=speed*(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)?5:1)*Time.unscaledDeltaTime;
            float x=(Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0);
            float z=(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0);
            float y=(Input.GetKey(KeyCode.Space)?1:0)-(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)?1:0);
            player.position+=player.rotation*new Vector3(x,0,z)*s+Vector3.up*y*s;
        }
        public void BeginBackgroundTests()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Background mode required");
            StartSuite();
        }
        void StartSuite()
        {
            if(failed || automatic)return;
            path.Clear();stationarySeen=false;observedRefine=false;observedCoarsen=false;repeatPeak=0;
            Vector3 home=startPosition;
            if(routeDirection.sqrMagnitude<.0001f || routeDurationSeconds<=0 || travelSpeed<=0){
                Fail("Invalid route direction, duration or speed");return;
            }
            Vector3 route=routeDirection.normalized*(travelSpeed*routeDurationSeconds/6);
            void Add(string t,Vector3 p,bool capture=false){path.Add(new Step(t,p,capture));}
            Add("A",home,true);Add("A",home);Add("A",home);
            // Cross each configured radius relative to the reference surface point.
            Vector3 anchor=new Vector3(0,0,-500);
            for(int level=13;level>=6;level--){
                float r=policy.RadiusForLevel(level);
                Add("B",anchor+Vector3.right*(r-2),level==13);
                Add("B",anchor+Vector3.right*(r+2));
            }
            Add("C",new Vector3(450,0,-100));Add("C",new Vector3(-450,0,100));
            Add("C",new Vector3(0,0,-520),true);
            var reverse=new List<Vector3>{home,home+route*2,home+route*4,home+route*6};
            for(int i=0;i<reverse.Count;i++)Add("D",reverse[i],i==2);
            for(int i=reverse.Count-2;i>=0;i--)Add("D",reverse[i],i==0);
            foreach(float x in new[]{-257f,-255f,-129f,-127f,127f,129f,255f,257f})
                Add("E",new Vector3(x,0,-500));
            for(int i=0;i<=8;i++){
                float a=i*Mathf.PI/4;Add("F",new Vector3(520*Mathf.Sin(a),0,-520*Mathf.Cos(a)),i==4);
            }
            Add("G",new Vector3(0,0,-520),true);
            Add("G",new Vector3(0,0,-480),true);Add("G",Vector3.zero,true);Add("G",home);
            for(int r=0;r<3;r++)foreach(float x in new[]{0f,1f,2f,1f,0f})
                Add("H",home+route*x,r==2 && x==0);
            Add("I",home,true);Add("I",home);Add("I",home);
            automatic=true;waypoint=0;ack=false;forceSubmit=false;mode=Mode.Moving;target=path[0];
            travel=0;previous=null;
            pathLog?.Dispose();pathLog=new StreamWriter(Path.Combine(output,"camera-path.jsonl"),false){AutoFlush=true};
            File.AppendAllText(Path.Combine(output,"events.txt"),"START "+DateTime.UtcNow.ToString("O",Inv)+" points="+path.Count+"\n");
        }
        void MoveBackground()
        {
            if(mode==Mode.Moving){
                if(!segmentReady){
                    segmentStart=player.position;float distance=Vector3.Distance(segmentStart,target.position);
                    float velocity=target.test=="C"?fastTravelSpeed:target.test=="B"?thresholdTravelSpeed:travelSpeed;
                    if(velocity<=0 || simulationStepSeconds<=0 || maxSegmentSteps<1)throw new ArgumentException("Invalid camera path configuration");
                    segmentDuration=distance/velocity;
                    segmentSteps=Mathf.Clamp(Mathf.CeilToInt((float)(segmentDuration/simulationStepSeconds)),1,maxSegmentSteps);
                    segmentStep=0;segmentReady=true;
                }
                if(backgroundAck){
                    backgroundAck=false;
                    if(segmentStep==segmentSteps){mode=Mode.Capture;captureAt=0;return;}
                }
                if(!backgroundIssued && !waiting && !reading && !forceSubmit){
                    segmentStep++;
                    player.position=Vector3.Lerp(segmentStart,target.position,(float)segmentStep/segmentSteps);
                    simulationTime+=segmentDuration/segmentSteps;
                    AimAtOrigin();forceSubmit=true;
                    pathLog.WriteLine(JsonUtility.ToJson(new PathSample{utc=DateTime.UtcNow.ToString("O",Inv),
                        test=target.test,phase="fixed-step",camera=player.position,published=publishedPosition,
                        waypoint=waypoint,simulationSeconds=simulationTime}));
                }
            }else if(mode==Mode.Capture && !captureQueued){
                if(target.capture){
                    captureQueued=true;captureTest=target.test;captureIndex=waypoint;return;
                }
                AdvanceBackground();
            }
        }
        void AdvanceBackground()
        {
            previous=target;waypoint++;segmentReady=false;simulationTime+=Math.Max(0,waypointWaitSeconds);
            if(waypoint<path.Count){target=path[waypoint];mode=Mode.Moving;return;}
            automatic=false;mode=Mode.Idle;pathLog?.Dispose();pathLog=null;
            if(!observedRefine || !observedCoarsen){Fail("Movement did not refine and coarsen");return;}
            File.WriteAllText(Path.Combine(output,"result.json"),JsonUtility.ToJson(new SuiteResult{
                passed=true,points=path.Count,samples=sequence,refinementObserved=observedRefine,
                coarseningObserved=observedCoarsen,gpu=SystemInfo.graphicsDeviceName,
                api=SystemInfo.graphicsDeviceType.ToString(),utc=DateTime.UtcNow.ToString("O",Inv)},true));
            File.AppendAllText(Path.Combine(output,"events.txt"),"PASS "+DateTime.UtcNow.ToString("O",Inv)+"\n");
            BackgroundDone=true;
        }
        void LateUpdate()
        {
            if(!Application.isBatchMode || !captureQueued || failed)return;
            try{
                // Render the actual camera and its published GPU buffers into an offscreen target.
                SaveRender(eye,backgroundTarget,"camera");
                SaveRender(overview,inset,"overview");
                if(captureTest=="A"){
                    diagnosticDraw.Clear();
                    diagnosticDraw.DrawProcedural(Matrix4x4.identity,solid,0,MeshTopology.Triangles,36,checked((int)values[28]));
                    SaveRender(eye,backgroundTarget,"shaded");
                    if(showWire)diagnosticDraw.DrawProcedural(Matrix4x4.identity,wire,0,MeshTopology.Lines,36,checked((int)values[28]));
                }
                if(captureTest=="A" || captureTest=="D" || captureTest=="H"){
                    // Fixed vantage makes old and new detail regions comparable
                    // across captures while the actual player camera moves.
                    Vector3 pos=overview.transform.position;Quaternion rot=overview.transform.rotation;
                    Vector3 focus=startPosition+new Vector3(80,0,20);
                    overview.transform.position=focus+new Vector3(0,100,-300);
                    overview.transform.LookAt(focus);
                    try{SaveRender(overview,inset,"fixed-route");}
                    finally{overview.transform.SetPositionAndRotation(pos,rot);}
                }
                captureQueued=false;AdvanceBackground();
            }catch(Exception e){captureQueued=false;Fail("Render capture: "+e.Message);}
        }
        void SaveRender(Camera cam,RenderTexture destination,string kind)
        {
            cam.Render();
            var old=RenderTexture.active;RenderTexture.active=destination;
            var image=new Texture2D(destination.width,destination.height,TextureFormat.RGB24,false);
            try{
                image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);image.Apply();
                string stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff",Inv);
                string name="render-"+captureTest+"-"+captureIndex.ToString("D3",Inv)+"-"+kind+"-"+stamp;
                File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());
                uint[] levels=new uint[9];Array.Copy(values,levels,9);
                var info=new CaptureInfo{test=captureTest,index=captureIndex,utc=stamp,view=kind,wire=kind!="shaded" && showWire,
                    source="Unity background Camera.Render RenderTexture",camera=player.position,
                    published=publishedPosition,levels=levels,phase="Capture",
                    hash=values[30].ToString("x8")+values[31].ToString("x8")};
                File.WriteAllText(Path.Combine(output,name+".json"),JsonUtility.ToJson(info,true));
            }finally{Destroy(image);RenderTexture.active=old;}
        }
        void MoveSuite()
        {
            if(target==null)return;
            if(mode==Mode.Moving){
                Vector3 from=previous==null?player.position:previous.position;
                float distance=Vector3.Distance(from,target.position);
                // Fast traversal C uses a higher speed. Every step moves the actual camera.
                float metresPerSecond=target.test=="C"?2500:target.test=="B"?600:120;
                float duration=Mathf.Clamp(distance/metresPerSecond,.18f,4f);
                travel+=Time.unscaledDeltaTime/duration;
                player.position=Vector3.Lerp(from,target.position,Mathf.Clamp01(travel));
                AimAtOrigin();
                if(travel>=1){player.position=target.position;mode=Mode.Awaiting;ack=false;forceSubmit=true;}
            }else if(mode==Mode.Awaiting && ack && !waiting && !reading){
                ack=false;mode=Mode.Capture;captureAt=Time.realtimeSinceStartupAsDouble+.7;
            }else if(mode==Mode.Capture && Time.realtimeSinceStartupAsDouble>=captureAt){
                if(target.capture)StartCoroutine(Capture(target.test,waypoint));
                previous=target;waypoint++;
                if(waypoint>=path.Count){
                    automatic=false;mode=Mode.Idle;
                    pathLog?.Dispose();pathLog=null;
                    if(!observedRefine || !observedCoarsen){Fail("Movement did not demonstrate both refinement and coarsening");return;}
                    File.WriteAllText(Path.Combine(output,"result.json"),JsonUtility.ToJson(new SuiteResult{
                        passed=true,points=path.Count,samples=sequence,refinementObserved=observedRefine,
                        coarseningObserved=observedCoarsen,gpu=SystemInfo.graphicsDeviceName,
                        api=SystemInfo.graphicsDeviceType.ToString(),utc=DateTime.UtcNow.ToString("O",Inv)},true));
                    File.AppendAllText(Path.Combine(output,"events.txt"),"PASS "+DateTime.UtcNow.ToString("O",Inv)+"\n");
                }else{target=path[waypoint];travel=0;mode=Mode.Moving;}
            }
        }
        [Serializable] sealed class SuiteResult
        {public bool passed,refinementObserved,coarseningObserved;public int points,samples;public string gpu,api,utc;}
        System.Collections.IEnumerator Capture(string test,int index)
        {
            Vector3 camera=player.position,pub=publishedPosition;
            uint[] levels=new uint[9];Array.Copy(values,levels,9);
            string stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff",Inv);
            string name="runtime-"+test+"-"+index.ToString("D3",Inv)+"-"+stamp;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            var metadata=new CaptureInfo{test=test,index=index,utc=stamp,source="Unity Play Mode Game view",camera=camera,
                published=pub,levels=levels,phase="Capture",hash=values[30].ToString("x8")+values[31].ToString("x8")};
            File.WriteAllText(Path.Combine(output,name+".json"),JsonUtility.ToJson(metadata,true));
        }
        void OnGUI()
        {
            if(!Application.isPlaying)return;
            GUILayout.BeginArea(new Rect(8,8,370,Mathf.Min(Screen.height-16,520)),GUI.skin.box);
            GUILayout.Label("STAGE 17  |  C4 GPU hierarchy");
            GUILayout.Label("Diagnostic sphere · sampled GPU leaf boxes");
            GUILayout.Label("WASD move  Space/Ctrl vertical  Shift fast");
            GUILayout.Label("Left drag rotate  Wheel speed");
            GUILayout.Label("F1 suite  F2 stop  F3 wire  F4 cells  F5 inset  F6 roots");
            if(GUILayout.Button(automatic?"Stop camera test":"Run camera tests A–H")){
                if(automatic){automatic=false;mode=Mode.Idle;}else StartSuite();
            }
            if(player){
                GUILayout.Label("Camera  "+player.position.ToString("F1"));
                GUILayout.Label("GPU LOD  "+publishedPosition.ToString("F1")+
                    (waiting||reading?"  • updating":""));
            }
            GUILayout.Label(automatic?"Test "+target.test+"   "+(waypoint+1)+"/"+path.Count+"   "+mode:"Manual camera");
            GUILayout.Label("Balance  "+(hasPublished && values[25]==1 && values[16]==0?"2:1 valid":"pending"));
            int iterations=0;for(int i=40;i<48;i++)if(values[i]!=0)iterations++;
            GUILayout.Label("Balance refinement rounds "+iterations);
            GUILayout.Label("Nodes "+values[20].ToString("N0",Inv)+"   Leaves "+values[36].ToString("N0",Inv));
            GUILayout.Label("Refine "+values[12].ToString("N0",Inv)+"   Coarsen "+values[13].ToString("N0",Inv));
            if(manager!=null){
                var q=manager.Metrics;
                GUILayout.Label("GPU buffers "+(q.AllocatedBytes/1073741824.0).ToString("F2",Inv)+" GiB  peak "+
                    (q.PeakBytes/1073741824.0).ToString("F2",Inv));
                GUILayout.Label("Node cap "+manager.PublishedNodeCapacity.ToString("N0",Inv)+"  growth "+q.Growths);
            }
            GUILayout.Label("Leaves by level");
            for(int i=0;i<9;i++){
                var r=GUILayoutUtility.GetRect(340,17);
                var old=GUI.color;GUI.color=Colors[i];GUI.DrawTexture(new Rect(r.x,r.y+3,11,11),Texture2D.whiteTexture);
                GUI.color=old;GUI.Label(new Rect(r.x+18,r.y-2,300,19),"L"+(i+5)+"   "+values[i].ToString("N0",Inv));
            }
            GUILayout.Label(failed?"ERROR "+error:"Errors "+values[21]+"/"+values[16]+"/"+values[32]);
            GUILayout.EndArea();
            if(showInset && inset){
                var r=new Rect(Screen.width-228,10,218,150);
                GUI.DrawTexture(r,inset);GUI.Label(new Rect(r.x,r.yMax,220,22),"Overview · white = camera");
            }
        }
        void OnDestroy()
        {
            if(reading)readback.WaitForCompletion();
            pathLog?.Dispose();
            manager?.Dispose();selected?.Dispose();args?.Dispose();counters?.Dispose();packet?.Dispose();radiiBuffer?.Dispose();
            if(solid)Destroy(solid);if(wire)Destroy(wire);
            if(inset){inset.Release();Destroy(inset);}
            if(eye && diagnosticDraw!=null)eye.RemoveCommandBuffer(CameraEvent.AfterEverything,diagnosticDraw);
            if(overview && diagnosticDraw!=null)overview.RemoveCommandBuffer(CameraEvent.AfterEverything,diagnosticDraw);
            diagnosticDraw?.Dispose();if(backgroundTarget){backgroundTarget.Release();Destroy(backgroundTarget);}
            if(player)Destroy(player.gameObject);if(overview)Destroy(overview.gameObject);
            if(marker)Destroy(marker);if(reference)Destroy(reference);if(detail)Destroy(detail);
            if(rootGrid){Destroy(rootGrid.GetComponent<MeshFilter>().sharedMesh);Destroy(rootGrid.GetComponent<Renderer>().sharedMaterial);Destroy(rootGrid);}
        }
    }
}
