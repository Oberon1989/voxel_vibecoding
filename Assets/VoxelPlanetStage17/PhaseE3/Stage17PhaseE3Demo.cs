using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
        bool diagnosticSmoothing,qefDiagnostics,continueOnFailure,approachB,approachD,approachE,cellDiagnostics;
        SpatialLodPolicyMode spatialPolicy=SpatialLodPolicyMode.Radial;
        CubeLodPolicy defaultCubePolicy,activeCubePolicy;
        int cubeHysteresis=1,cubeCells=32;
        bool cubeCpuValidate;
        Stage17CubeLodGpuDiagnostics cubeDiag;
        static readonly string CubeDiagFile="cube-lod-diagnostics.jsonl";
        int qefSubdivision=2,diagnosticRejections,cellDiagnosticsMax=24;
        int step,processId;
        bool done,failed,ready;
        string error;
        public bool Done=>done;
        public bool Failed=>failed;
        public string Error=>error;
        public bool Ready=>ready;
        Vector3 lodPosition;
        DensityFieldSpec activeFieldSpec;
        bool densityRouteMetrics;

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
            public uint refineCandidates,refinedCells,refineRejectedCoarser,refineRejectedMaxLevel,refineChildren,refineBalanceSplits;
            public bool localRefinement,refineCapacityRejected;
            public int localRefinePasses,refineRestoreCount;
            public bool outputGloballyUniform;
            public CubeLodDiagnostics cubeLod;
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
            public CubeLodDiagnostics cubeLod;
        }
        [Serializable] sealed class DensityCaseResult
        {
            public string id,mode,description,classification,classificationReason,error;
            public int level;
            public float h,sampleSpacing,minLambdaOverH,maxAmplitudeOverH;
            public double maxPossibleRadiusWorld;
            public bool possibleWorldDomainOverflow;
            public DensityFieldSpec field;
            public Stage17E3Validator.Result validation;
            public DensityAccuracy accuracy;
            public string geometryHash;
            public uint vertices,triangles;
            public uint[] leaves;
            public int growths,nodeCapacity,leafCapacity,nodeHighWater,leafHighWater;
            public long hierarchyBytes,peakHierarchyBytes,meshBytes,meshPeakBytes,budgetBytes;
            public uint nearestActiveFallbackTotal,nearestActiveFallbackInternal,nearestActiveFallbackFine,nearestActiveFallbackFaceRep,nearestActiveFallbackNoActive;
            public uint refineCandidates,refinedCells,refineRejectedCoarser,refineRejectedMaxLevel,refineChildren,refineBalanceSplits;
            public bool localRefinement,refineCapacityRejected;
            public int localRefinePasses,refineRestoreCount;
            public bool validatorPassed,accuracyWithinTolerance,gpuError,capacityRejected;
            public string theoreticalClass;
            public int cellDiagnosticsCount;
            public string cellDiagnosticsFile;
            public CubeLodDiagnostics cubeLod;
        }
        [Serializable] sealed class DensityRouteRecord
        {
            public string test,utc,geometryHash;
            public int step,processId,regularTriangles,transitionTriangles,distinctOutputLevels;
            public uint vertices,triangles;
            public DensityFieldSpec field;
            public Stage17E3Validator.Result validation;
            public DensityAccuracy accuracy;
        }
        [Serializable] sealed class DensityRouteFieldFile
        {
            public string source="environment parameters copied verbatim into shader globals";
            public DensityFieldSpec field;
        }
        [Serializable] sealed class ResolutionLevelRow
        {
            public int level;
            public int latticeWidth;
            public double worldCellSize;
            public double qefSampleSpacing;
            public double nyquistMinWavelength;
            public double practicalTargetWavelength;
            public double maxTestedFrequencyForLevel;
            public double maxTestedAmplitudeWorld;
            public double maxTestedAmplitudeOverH;
            public string expectedResolvabilityAtTestedRatios;
        }
        [Serializable] sealed class ResolutionModelFile
        {
            public string description="Derived from Stage17SphereMeshE3E Width(l)=1<<(13-l), world=(lattice-1024)*0.5, QEF subdiv=2 (hLattice=max(1,width/2))";
            public double latticeUnitWorld=0.5, worldMinimum=-512.0, sphereRadiusWorld=500.0, sphereRadiusLattice=1000.0;
            public string densityFormula="D_w(pw)=length(pw)-500-sum_i A_i*sin(dot(k_i,pw)+phase_i); inside when D_w<0; wavelength=2*PI/length(k)";
            public string[] samplingLocations={
                "SurfaceBox: interval bound over leaf box for sphere and each sinusoidal component",
                "ClassifyCells: SurfaceBoxKey + HasQefSamples (crossing on axis-aligned QEF sample lines)",
                "QEF: for each cell axis, lines on grid face tiers (b==0 or b==divs, c==0 or c==divs), a=0..divs-1",
                "QEF sample spacing: hLattice=max(1,Width(l)/_QefSubdiv) lattice units = 0.5*hLattice world units (L13 uses 1 lattice=0.5 world)",
                "No spatial filtering or anti-aliasing is applied; SurfaceBox interval is conservative only for culling, not field smoothing"
            };
            public ResolutionLevelRow[] levels;
            public double[] wavelengthRatios={8,6,4,3,2,1.5};
            public double[] amplitudeRatios={0.05,0.2,0.5};
            public string tolerance="RESOLVED/withinTolerance requires validator pass, no missed/multiple rays, max radial vertex error <= 0.25*h, RMS <= 0.125*h, mean normal error <= 15 deg, max normal <= 45 deg";
        }
        [Serializable] sealed class DensityConfigList
        {
            public string note="Deterministic sweep: direction vectors are fixed, phases 0.37/1.13/2.71 rad; wavelength and amplitude are multiples of level world cell size h";
            public DensityFieldSpec[] fields;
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
            public CubeLodPolicy cube;
            public readonly List<Shot> shots=new List<Shot>();
            public Point(string t,Vector3 p,PlayerLodPolicy l,float s,bool a=false,CubeLodPolicy c=null){test=t;position=p;policy=l;speed=s;arc=a;cube=c;}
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
                if(runMode!="route" && runMode!="uniform" && runMode!="historical" && runMode!="density" && runMode!="cell" && runMode!="cube")throw new Exception("Unknown run mode "+runMode);
                diagnosticSmoothing=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_SMOOTH")=="1";
                qefDiagnostics=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_QEFDIAG")!="0";
                cellDiagnostics=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CELL_DIAG")=="1";
                int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CELL_DIAG_MAX")??"24",out cellDiagnosticsMax);
                cellDiagnosticsMax=Math.Max(1,Math.Min(256,cellDiagnosticsMax));
                continueOnFailure=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CONTINUE")=="1";
                int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_QEFDIV")??"2",out qefSubdivision);
                var approachName=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_APPROACH")??"baseline";
                approachB=approachName=="B";approachD=approachName=="D";approachE=approachName=="E";
                qefSubdivision=Math.Max(2,qefSubdivision);
                string spatialEnv=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_SPATIAL_POLICY")??"radial";
                if(spatialEnv!="radial" && spatialEnv!="cubic")throw new Exception("Unknown spatial policy "+spatialEnv);
                spatialPolicy=spatialEnv=="cubic"?SpatialLodPolicyMode.Cubic:SpatialLodPolicyMode.Radial;
                int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CUBE_HYSTERESIS")??"1",out cubeHysteresis);
                int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CUBE_CELLS")??"32",out cubeCells);
                cubeCpuValidate=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CUBE_CPU_VALIDATE")=="1";
                if(spatialPolicy==SpatialLodPolicyMode.Cubic){
                    if(cubeCells<1 || cubeCells>256)throw new Exception("CUBE_CELLS out of range");
                    var table=new int[14];table[6]=32768;
                    for(int l=7;l<=13;l++)table[l]=cubeCells*checked((int)(1u<<(13-l)));
                    defaultCubePolicy=CubeLodPolicy.FromLatticeExtents(table,cubeHysteresis);
                }
                ParseEnvDensityField();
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
                if(spatialPolicy==SpatialLodPolicyMode.Cubic){
                    // Optional override table for capacity experiments.
                    var table=new int[14];table[6]=32768;
                    for(int l=7;l<=13;l++)table[l]=cubeCells*checked((int)(1u<<(13-l)));
                    defaultCubePolicy=CubeLodPolicy.FromLatticeExtents(table,cubeHysteresis);
                    cubeDiag=new Stage17CubeLodGpuDiagnostics(Load("ApproachE/Stage17CubeLodDiagnostics"));
                }
                string passDefault=runMode=="route"?"5":"3";int refinePassEnv=runMode=="route"?5:3;int.TryParse(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_REFINE_PASSES")??passDefault,out refinePassEnv);
                string refineEnv=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_REFINE");
                bool refineEnabled=refineEnv=="1" || (refineEnv!="0" && runMode!="route");
                mesh.SetLocalRefinement(refineEnabled,refinePassEnv);
                if(activeFieldSpec!=null && activeFieldSpec.components!=null && activeFieldSpec.components.Length>0)
                    mesh.SetDensityField(ToGeneratorComponents(activeFieldSpec));
                densityRouteMetrics=(runMode=="route" && activeFieldSpec!=null && activeFieldSpec.components!=null && activeFieldSpec.components.Length>0);
                if(activeFieldSpec!=null && runMode=="route")
                    File.WriteAllText(Path.Combine(output,"density-field.json"),JsonUtility.ToJson(new DensityRouteFieldFile{field=activeFieldSpec},true));
                File.WriteAllText(Path.Combine(output,"mode.json"),"{\"mode\":\""+(diagnosticSmoothing?"QEF_WITH_DIAGNOSTIC_SMOOTHING":"PURE_QEF")+"\",\"approach\":\""+(approachE?"E":approachD?"D":approachB?"B":"baseline")+"\",\"diagnosticSmoothing\":"+(diagnosticSmoothing?"true":"false")+",\"qefDiagnostics\":"+(qefDiagnostics?"true":"false")+",\"qefSubdivision\":"+qefSubdivision+",\"continueOnFailure\":"+(continueOnFailure?"true":"false")+",\"spatialPolicy\":\""+(spatialPolicy==SpatialLodPolicyMode.Cubic?"cubic":"radial")+"\",\"cubeCells\":"+cubeCells+",\"cubeHysteresis\":"+cubeHysteresis+",\"cubeCpuValidate\":"+(cubeCpuValidate?"true":"false")+"}\n");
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
        void DrawBuffersWire(ComputeBuffer vertices,ComputeBuffer indices,ComputeBuffer args,float wire)
        {
            material.SetBuffer("_Vertices",vertices);material.SetBuffer("_Indices",indices);
            material.SetFloat("_Wire",wire);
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
            StartCoroutine(runMode=="uniform"?RunUniform():runMode=="historical"?RunHistorical():runMode=="density"?RunDensity():runMode=="cube"?RunCubeMovement():runMode=="cell"?RunCellDiagnostics():RunRoute());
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
        static float EnvFloat(string name,float def)
        {
            string raw=Environment.GetEnvironmentVariable(name);
            if(string.IsNullOrEmpty(raw))return def;
            if(!float.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out float v))
                throw new Exception("Invalid float "+name+"="+raw);
            return v;
        }
        static Vector3 EnvVector(string name,Vector3 def)
        {
            string raw=Environment.GetEnvironmentVariable(name);
            if(string.IsNullOrEmpty(raw))return def;
            var p=raw.Split(',');
            if(p.Length!=3)throw new Exception("Invalid vector "+name+"="+raw);
            return new Vector3(
                float.Parse(p[0],CultureInfo.InvariantCulture),
                float.Parse(p[1],CultureInfo.InvariantCulture),
                float.Parse(p[2],CultureInfo.InvariantCulture));
        }
        static float DensityH(int level) { return Mathf.Pow(2f,12-level); }
        static float DensityQefSampleSpacing(int level)
        {
            float w=Mathf.Pow(2f,13-level);
            return Mathf.Max(1f,w/2f)*0.5f;
        }
        void ParseEnvDensityField()
        {
            string mode=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_FIELD_MODE");
            if(string.IsNullOrEmpty(mode) || mode=="sphere")return;
            if(mode!="noise")throw new Exception("Unknown field mode "+mode);
            int count=Mathf.RoundToInt(EnvFloat("STAGE17_PHASE_E3_NOISE_COUNT",1f));
            if(count<1 || count>3)throw new Exception("Noise count must be 1..3");
            var list=new List<DensityComponentSpec>();
            float hRef=0.5f;
            for(int i=0;i<count;i++){
                float amp=EnvFloat("STAGE17_PHASE_E3_NOISE_AMP"+i,0f);
                Vector3 k=EnvVector("STAGE17_PHASE_E3_NOISE_K"+i,new Vector3(1f,0f,0f));
                float phase=EnvFloat("STAGE17_PHASE_E3_NOISE_PHASE"+i,0f);
                if(amp==0f)continue;
                float kmag=k.magnitude;
                if(kmag<1e-9f)throw new Exception("Noise K"+i+" has zero magnitude");
                float lambda=2f*Mathf.PI/kmag;
                list.Add(new DensityComponentSpec{amplitude=amp,wavelength=lambda,
                    lambdaOverH=lambda/hRef,amplitudeOverH=amp/hRef,phase=phase,
                    direction=k/kmag,k=k});
            }
            activeFieldSpec=new DensityFieldSpec{id="env-noise",mode="ENV",
                description="Deterministic sinusoidal components supplied by STAGE17_PHASE_E3_NOISE_* environment variables; lambdaOverH and amplitudeOverH use L13 h=0.5 world reference",
                level=13,h=hRef,sampleSpacing=hRef,components=list.ToArray()};
        }
        static Stage17E3Generator.DensityComponent[] ToGeneratorComponents(DensityFieldSpec spec)
        {
            var src=spec.components??new DensityComponentSpec[0];
            var dst=new Stage17E3Generator.DensityComponent[src.Length];
            for(int i=0;i<src.Length;i++){
                dst[i].amplitude=src[i].amplitude;
                dst[i].k=src[i].k;
                dst[i].phase=src[i].phase;
            }
            return dst;
        }
        static Vector3 SweepDir(int which)
        {
            if(which==0)return new Vector3(1f,0.6180339f,-0.4142136f).normalized;
            if(which==1)return new Vector3(-0.527f,1f,0.713f).normalized;
            return new Vector3(0.31f,-0.47f,1f).normalized;
        }
        static DensityComponentSpec MakeComp(float levelH,float lambdaRatio,float ampRatio,int dirIndex,float phase)
        {
            float wavelength=lambdaRatio*levelH;
            float amplitude=ampRatio*levelH;
            Vector3 dir=SweepDir(dirIndex);
            Vector3 k=dir*(2f*Mathf.PI/wavelength);
            return new DensityComponentSpec{amplitude=amplitude,wavelength=wavelength,
                lambdaOverH=lambdaRatio,amplitudeOverH=ampRatio,phase=phase,direction=dir,k=k};
        }
        static DensityFieldSpec MakeField(int level,string id,string mode,string description,DensityComponentSpec[] comps)
        {
            return new DensityFieldSpec{id=id,mode=mode,description=description,level=level,
                h=DensityH(level),sampleSpacing=DensityQefSampleSpacing(level),
                components=comps??new DensityComponentSpec[0]};
        }
        static string NumTag(float x){return x.ToString("0.###",CultureInfo.InvariantCulture).Replace('.','p');}
        List<DensityFieldSpec> BuildDensityCases(int level)
        {
            float h=DensityH(level);
            var list=new List<DensityFieldSpec>();
            list.Add(MakeField(level,"mode-A-L"+level,"A","A smooth baseline sphere",new DensityComponentSpec[0]));
            float[] ratios={8f,6f,4f,3f,2f,1.5f};
            float[] amps={0.05f,0.2f,0.5f};
            string[] ampNames={"small","moderate","large"};
            for(int ri=0;ri<ratios.Length;ri++)
                for(int ai=0;ai<amps.Length;ai++){
                    var c=MakeComp(h,ratios[ri],amps[ai],0,0.37f);
                    list.Add(MakeField(level,"sweep-L"+level+"-r"+NumTag(ratios[ri])+"-a"+NumTag(amps[ai]),
                        "SWEEP_"+ampNames[ai].ToUpperInvariant(),
                        "Single sinusoidal component lambda/h="+ratios[ri].ToString(CultureInfo.InvariantCulture)+
                        " A/h="+amps[ai].ToString(CultureInfo.InvariantCulture)+" ("+ampNames[ai]+")",
                        new[]{c}));
                }
            if(level==8){
                list.Add(MakeField(level,"mode-B-L8","B","One low-frequency component (lambda/h=8, A/h=0.1)",
                    new[]{MakeComp(h,8f,0.1f,0,0.37f)}));
                list.Add(MakeField(level,"mode-C-L8","C","One medium-frequency component (lambda/h=4, A/h=0.1)",
                    new[]{MakeComp(h,4f,0.1f,0,0.37f)}));
                list.Add(MakeField(level,"mode-D-L8","D","One high-frequency component (lambda/h=1.5, A/h=0.05)",
                    new[]{MakeComp(h,1.5f,0.05f,0,0.37f)}));
                list.Add(MakeField(level,"mode-E-L8","E","Three components with similar amplitudes (lambda/h=8,4,1.5; A/h=0.1 each)",
                    new[]{MakeComp(h,8f,0.1f,0,0.37f),MakeComp(h,4f,0.1f,1,1.13f),MakeComp(h,1.5f,0.1f,2,2.71f)}));
                list.Add(MakeField(level,"mode-F-L8","F","Three components with strongly different amplitudes (lambda/h=8,4,1.5; A/h=0.2,0.07,0.02)",
                    new[]{MakeComp(h,8f,0.2f,0,0.37f),MakeComp(h,4f,0.07f,1,1.13f),MakeComp(h,1.5f,0.02f,2,2.71f)}));
                list.Add(MakeField(level,"mode-G-L8","G","Near theoretical Nyquist limit (lambda/h=2, A/h=0.1)",
                    new[]{MakeComp(h,2f,0.1f,0,0.37f)}));
                list.Add(MakeField(level,"mode-H-L8","H","Between Nyquist 2h and practical 4h target (lambda/h=3, A/h=0.1)",
                    new[]{MakeComp(h,3f,0.1f,0,0.37f)}));
                list.Add(MakeField(level,"mode-I-L8","I","Frequency above practical 4h wavelength target (lambda/h=1.5, A/h=0.1)",
                    new[]{MakeComp(h,1.5f,0.1f,0,0.37f)}));
            }
            return list;
        }
        ResolutionModelFile MakeResolutionModel()
        {
            var rows=new List<ResolutionLevelRow>();
            for(int level=5;level<=13;level++){
                uint w=1u<<(13-level);
                double h=w*0.5;
                double sample=Math.Max(1.0,(double)w/Math.Max(2,qefSubdivision))*0.5;
                rows.Add(new ResolutionLevelRow{level=level,latticeWidth=(int)w,worldCellSize=h,
                    qefSampleSpacing=sample,nyquistMinWavelength=2.0*h,practicalTargetWavelength=4.0*h,
                    maxTestedFrequencyForLevel=1.0/(1.5*h),maxTestedAmplitudeWorld=0.5*h,maxTestedAmplitudeOverH=0.5,
                    expectedResolvabilityAtTestedRatios="lambda/h=8,6,4 -> expected RESOLVED (at least 4h); lambda/h=3,2 -> expected MARGINALLY_RESOLVED (2h..4h); lambda/h=1.5 -> expected UNDERSAMPLED (<2h); measured classification also depends on amplitude, tangent-plane grid alignment, domain bounds and validator topology"});
            }
            return new ResolutionModelFile{levels=rows.ToArray()};
        }
        static float FieldMinRatio(DensityFieldSpec spec)
        {
            if(spec.components==null || spec.components.Length==0)return 0f;
            float m=float.MaxValue;
            foreach(var c in spec.components)m=Mathf.Min(m,c.lambdaOverH);
            return m;
        }
        static float FieldMaxAmpRatio(DensityFieldSpec spec)
        {
            if(spec.components==null || spec.components.Length==0)return 0f;
            float m=0f;
            foreach(var c in spec.components)m=Mathf.Max(m,c.amplitudeOverH);
            return m;
        }
        static string TheoreticalClass(float minRatio)
        {
            if(minRatio<=0f)return "BASELINE_SPHERE";
            if(minRatio<2f)return "BELOW_NYQUIST_2H";
            if(minRatio<4f)return "TRANSITION_2H_TO_4H";
            return "AT_OR_ABOVE_PRACTICAL_4H";
        }
        static string ClassifyDensity(DensityFieldSpec spec,Stage17E3Validator.Result val,DensityAccuracy acc,
            bool gpuError,string error,out string reason)
        {
            if(gpuError){
                double sumAmp=0.0;if(spec.components!=null)foreach(var c in spec.components)sumAmp+=Math.Abs(c.amplitude);
                double maxR=500.0+sumAmp;
                string extra=maxR>512.0?" [possible Phase B world-domain overflow: 500+sum|A|="+maxR.ToString("G5",CultureInfo.InvariantCulture)+" world > 512 world lattice half-extent]":"";
                reason="GPU mesh error: "+(error??"unknown")+extra;return "REJECTED";
            }
            if(spec.components==null || spec.components.Length==0){
                if(val!=null && val.passed && acc!=null && acc.withinTolerance){reason="Baseline sphere passes independent topology and accuracy tolerance";return "RESOLVED";}
                reason="Baseline sphere failed topology or accuracy tolerance";
                return "REJECTED";
            }
            if(val==null || !val.passed){reason="Independent topology validator failed";return "REJECTED";}
            if(val.missingRaySamples>0 || val.rayMultipleHits>0){reason="Independent radial ray coverage/multiple-hit check failed";return "REJECTED";}
            if(acc==null || !acc.computed){reason="Accuracy diagnostics unavailable";return "REJECTED";}
            float minRatio=FieldMinRatio(spec),maxA=FieldMaxAmpRatio(spec);
            bool strict=acc.withinTolerance;
            bool loose=acc.usedVertices>0 && acc.maxRadialError<=0.5*spec.h && acc.rmsRadialError<=0.25*spec.h &&
                acc.meanNormalErrorDeg<=30.0 && acc.maxNormalErrorDeg<=60.0;
            if(minRatio<2f){
                reason="Wavelength below theoretical Nyquist 2h; topology="+ val.passed+
                    " maxRadial="+acc.maxRadialError.ToString("G4",CultureInfo.InvariantCulture)+" RMS="+acc.rmsRadialError.ToString("G4",CultureInfo.InvariantCulture);
                return "UNDERSAMPLED";
            }
            if(minRatio<4f){
                if(strict){reason="In 2h..4h transition; passes accuracy tolerance but remains sampling/config sensitive";return "MARGINALLY_RESOLVED";}
                if(maxA>=0.1f){reason="In 2h..4h transition; significant amplitude exceeds strict tolerance; finer local cells needed";return "REQUIRES_LOCAL_REFINEMENT";}
                reason="In 2h..4h transition; small amplitude outside strict tolerance";return "UNDERSAMPLED";
            }
            if(strict){reason="At or above practical 4h target and within strict accuracy tolerance";return "RESOLVED";}
            if(loose){reason="At or above 4h but only within loose tolerance";return "MARGINALLY_RESOLVED";}
            if(maxA>=0.1f){reason="At or above 4h but geometry exceeds tolerance due to high amplitude/slope; finer local cells needed";return "REQUIRES_LOCAL_REFINEMENT";}
            reason="At or above 4h but geometry exceeds tolerance";return "UNDERSAMPLED";
        }
        void CaptureDensityShots(DensityCaseResult res,Stage17E3Validator.Result val,uint[] leaves,ref int shotNumber)
        {
            var rec=new Record{test=res.id,utc=DateTime.UtcNow.ToString("O"),step=step,processId=processId,
                camera=new Vector3(0,0,-1800),lodPosition=new Vector3(0,0,-1800),
                vertices=res.vertices,triangles=res.triangles,geometryHash=res.geometryHash,
                leaves=leaves,validation=val,growths=res.growths,nodeCapacity=res.nodeCapacity,
                leafCapacity=res.leafCapacity,nodeHighWater=res.nodeHighWater,leafHighWater=res.leafHighWater,
                surfaceCapacity=1048576,indexCapacity=16777216,budgetBytes=res.budgetBytes,
                hierarchyBytes=res.hierarchyBytes,meshBytes=res.meshBytes,rootCell="0,0,0",focusPoint="0,0,-500"};
            mesh.Publish();
            var shots=new List<Shot>{
                new Shot{id=res.id+"-full-shaded",title="Full planet shaded",narrative="Full planet view of density case "+res.id,mode="shaded",lookAt=Vector3.zero,fov=55f},
                new Shot{id=res.id+"-medium-shaded",title="Medium distance shaded",narrative="Medium distance shaded view of density case "+res.id,mode="shaded",lookAt=new Vector3(0,0,-500),fov=55f},
                new Shot{id=res.id+"-closeup-shaded",title="Close-up shaded",narrative="Close-up shaded view of density case "+res.id,mode="shaded",lookAt=new Vector3(0,0,-500),fov=50f},
                new Shot{id=res.id+"-closeup-wire",title="Close-up triangle wireframe",narrative="Actual emitted triangle-edge wireframe of density case "+res.id,mode="shaded+wire",lookAt=new Vector3(0,0,-500),fov=50f}
            };
            float closeDist=res.level==10?560f:760f;
            float mediumDist=res.level==10?700f:1200f;
            Vector3[] camPos={new Vector3(0,0,-2000),new Vector3(0,0,-mediumDist),new Vector3(0,0,-closeDist),new Vector3(0,0,-closeDist)};
            for(int i=0;i<shots.Count;i++){
                shotNumber++;
                shots[i].number=shotNumber;
                bool wire=i==3;
                DrawBuffersWire(mesh.Vertices,mesh.Indices,mesh.Args,wire?1f:0f);
                CaptureShot(shots[i],rec,camPos[i],false);
            }
            DrawBuffersWire(mesh.Vertices,mesh.Indices,mesh.Args,1f);
        }
        static readonly Regex CellKeyRegex=new Regex(@"\((\d+),(\d+),(\d+),L(\d+)\)",RegexOptions.Compiled);
        static List<KeyValuePair<Stage17E3Validator.Box,List<string>>> ParseFailureCells(string path,int maxCells)
        {
            var order=new List<Stage17E3Validator.Box>();
            var refs=new Dictionary<string,List<string>>();
            if(string.IsNullOrEmpty(path)||!File.Exists(path))return new List<KeyValuePair<Stage17E3Validator.Box,List<string>>>();
            foreach(var line in File.ReadLines(path)){
                var m=CellKeyRegex.Match(line);
                if(!m.Success)continue;
                var k=new Stage17E3Validator.Box{x=uint.Parse(m.Groups[1].Value),y=uint.Parse(m.Groups[2].Value),z=uint.Parse(m.Groups[3].Value),level=uint.Parse(m.Groups[4].Value)};
                if(k.level<5||k.level>13)continue;
                string id=k.x+","+k.y+","+k.z+","+k.level;
                if(!refs.ContainsKey(id)){refs[id]=new List<string>();order.Add(k);}
                if(refs[id].Count<6)refs[id].Add(line.Length>500?line.Substring(0,500):line);
            }
            var result=new List<KeyValuePair<Stage17E3Validator.Box,List<string>>>();
            foreach(var k in order){
                if(result.Count>=maxCells)break;
                result.Add(new KeyValuePair<Stage17E3Validator.Box,List<string>>(k,refs[k.x+","+k.y+","+k.z+","+k.level]));
            }
            return result;
        }
        static bool ParseCellKeyString(string raw,out Stage17E3Validator.Box key)
        {
            key=new Stage17E3Validator.Box{level=255};
            var p=raw.Split(new[]{',',';',' '},StringSplitOptions.RemoveEmptyEntries);
            if(p.Length<4)return false;
            if(uint.TryParse(p[0],out uint x)&&uint.TryParse(p[1],out uint y)&&uint.TryParse(p[2],out uint z)&&uint.TryParse(p[3],out uint lv)&&lv>=5&&lv<=13)
            {key=new Stage17E3Validator.Box{x=x,y=y,z=z,level=lv};return true;}
            return false;
        }
        IEnumerator RunCellDiagnostics()
        {
            string raw=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_CELL_KEYS")??"";
            var keys=new List<Stage17E3Validator.Box>();
            foreach(var part in raw.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries))
                if(ParseCellKeyString(part,out var k))keys.Add(k);
            if(keys.Count==0){Fail("Run cell requires STAGE17_PHASE_E3_CELL_KEYS=x,y,z,level;...");yield break;}
            var spec=activeFieldSpec??new DensityFieldSpec{id="sphere",mode="SPHERE",description="Pure sphere analytic field",level=13,h=0.5f,sampleSpacing=0.5f,components=new DensityComponentSpec[0]};
            var results=new List<CellDiagnosticsResult>();
            foreach(var k in keys){var r=Stage17E3CellDiagnostics.Diagnose(spec,k,null,null,null,null,spec.id);r.routeTest="standalone-cell";results.Add(r);}
            var file=new CellDiagnosticFile{field=spec,cells=results.ToArray()};
            File.WriteAllText(Path.Combine(output,"cell-diagnostics.json"),JsonUtility.ToJson(file,true));
            Mark("standalone cell diagnostics count="+results.Count);
            done=true;
        }
        IEnumerator RunDensity()
        {
                File.WriteAllText(Path.Combine(output,"resolution-model.json"),JsonUtility.ToJson(MakeResolutionModel(),true));
                var allCases=new List<DensityFieldSpec>();
                int[] levels={6,8,10};
                string levelEnv=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_DENSITY_LEVEL");
                if(!string.IsNullOrEmpty(levelEnv) && int.TryParse(levelEnv,out int singleLevel) && singleLevel>=5 && singleLevel<=10)
                    levels=new[]{singleLevel};
                string onlyCase=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_DENSITY_ONLY");
                foreach(int l in levels)allCases.AddRange(BuildDensityCases(l));
                File.WriteAllText(Path.Combine(output,"density-configs.json"),JsonUtility.ToJson(new DensityConfigList{fields=allCases.ToArray()},true));
                string resultsPath=Path.Combine(output,"density-results.jsonl");
                int shotNumber=0;
                int total=allCases.Count;int doneCases=0;
                foreach(int level in levels){
                    if(failed)yield break;
                    step++;Mark("density tree begin L"+level);
                    eye.transform.position=new Vector3(10000,0,0);lodPosition=eye.transform.position;
                    SetTreeSpatialPolicy(CubeLodPolicy.Uniform(level));
                    bool submitted=false;
                    for(int guard=0;guard<600 && !submitted;guard++){
                        submitted=tree.Begin(lodPosition,Uniform(level));
                        if(!submitted && !string.IsNullOrEmpty(tree.Metrics.Error))break;
                        if(!submitted)yield return null;
                    }
                    if(!submitted){Fail("Density L"+level+" hierarchy submit failed: "+tree.Metrics.Error);yield break;}
                    while(tree.State==StageC4DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
                    if(tree.State!=StageC4DynamicCapacity.UpdateState.Published){Fail("Density L"+level+" hierarchy failed: "+tree.Metrics.Error);yield break;}
                    uint[] leaves=null;int publishedNodes=0,treeRefined=0,treeCoarsened=0;
                    var stats=AsyncGPUReadback.Request(tree.PublishedStats);
                    while(!stats.done)yield return null;
                    if(!stats.hasError){var d=stats.GetData<uint>();leaves=new uint[9];for(int i=0;i<9;i++)leaves[i]=d[i];
                        if(d.Length>13){treeRefined=checked((int)d[12]);treeCoarsened=checked((int)d[13]);}
                        if(d.Length>14)publishedNodes=checked((int)d[14]);}
                    var tm=tree.Metrics;
                    var cases=BuildDensityCases(level);
                    if(!string.IsNullOrEmpty(onlyCase))cases=cases.FindAll(c=>c.id==onlyCase);
                    foreach(var spec in cases){
                        if(failed)yield break;
                        step++;doneCases++;
                        mesh.SetDensityField(spec.components.Length>0?ToGeneratorComponents(spec):null);
                        Mark("density case "+doneCases+"/"+total+" "+spec.id);
                        yield return mesh.Build(tree);
                        double sumAmplitude=0.0;foreach(var c in spec.components)sumAmplitude+=Math.Abs(c.amplitude);
                        var res=new DensityCaseResult{id=spec.id,mode=spec.mode,description=spec.description,
                            level=level,h=spec.h,sampleSpacing=spec.sampleSpacing,field=spec,
                            minLambdaOverH=FieldMinRatio(spec),maxAmplitudeOverH=FieldMaxAmpRatio(spec),
                            maxPossibleRadiusWorld=500.0+sumAmplitude,
                            possibleWorldDomainOverflow=500.0+sumAmplitude>512.0,
                            theoreticalClass=TheoreticalClass(FieldMinRatio(spec)),
                            leaves=leaves,growths=tm.Growths,nodeCapacity=tm.NodeCapacity,leafCapacity=tm.LeafCapacity,
                            nodeHighWater=tm.NodeHighWater,leafHighWater=tm.LeafHighWater,
                            hierarchyBytes=tm.AllocatedBytes,peakHierarchyBytes=tm.PeakBytes,
                            meshBytes=mesh.AllocatedBytes,meshPeakBytes=mesh.PeakBytes,budgetBytes=tm.BudgetBytes,
                            nearestActiveFallbackTotal=mesh.FallbackTotal,nearestActiveFallbackInternal=mesh.FallbackInternal,
                            nearestActiveFallbackFine=mesh.FallbackFine,nearestActiveFallbackFaceRep=mesh.FallbackFaceRep,
                            nearestActiveFallbackNoActive=mesh.FallbackNoActive,
                            refineCandidates=mesh.RefineCandidates,refinedCells=mesh.RefinedCells,
                            refineRejectedCoarser=mesh.RefineRejectedCoarser,refineRejectedMaxLevel=mesh.RefineRejectedMaxLevel,
                            refineChildren=mesh.RefineChildren,refineBalanceSplits=mesh.RefineBalanceSplits,localRefinement=mesh.LocalRefinement,localRefinePasses=mesh.LocalRefinePasses,refineCapacityRejected=mesh.RefineCapacityRejected,refineRestoreCount=mesh.RefineRestoreCount};
                        if(mesh.Error!=null){
                            if(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_DUMP_CELLS")=="1" && mesh.WorkCellKeys!=null && mesh.CellKeyCount>0){
                                var ckr=AsyncGPUReadback.Request(mesh.WorkCellKeys,checked((int)Math.Min(mesh.CellKeyCount,1048576u)*16),0);
                                while(!ckr.done)yield return null;
                                if(!ckr.hasError){var cu=ckr.GetData<uint>().ToArray();using(var bw=new BinaryWriter(new FileStream(Path.Combine(output,"cellkeys-error-"+spec.id+".bin"),FileMode.Create))){foreach(var x in cu)bw.Write(x);}}
                            }
                            res.gpuError=true;res.error=mesh.Error+" faults=["+string.Join(" | ",mesh.FaultRecords)+"]";res.validatorPassed=false;res.accuracyWithinTolerance=false;
                            res.classification=ClassifyDensity(spec,null,null,true,mesh.Error,out string reason);
                            res.classificationReason=reason;
                            CubeLodDiagnostics clde=null;
                            yield return CollectCubeDiagnostics(spec.id,step,publishedNodes,treeRefined,treeCoarsened,null,
                                new Vector4[0],new uint[0],new Stage17E3Validator.Box[0],x=>{clde=x;});
                            res.cubeLod=clde;
                            File.AppendAllText(resultsPath,JsonUtility.ToJson(res)+"\n");
                            Mark("density case "+spec.id+" GPU_REJECTED "+mesh.Error);
                            continue;
                        }
                        uint V=mesh.SurfaceCount,T=mesh.TriangleCount;
                        var vr=AsyncGPUReadback.Request(mesh.WorkVertices,checked((int)V*16),0);while(!vr.done)yield return null;
                        if(vr.hasError){Fail("Density vertex readback "+spec.id);yield break;}
                        var v=vr.GetData<Vector4>().ToArray();yield return null;
                        if(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_DUMP_CELLS")=="1" && mesh.WorkCellKeys!=null && mesh.CellKeyCount>0){
                            var ckr=AsyncGPUReadback.Request(mesh.WorkCellKeys,checked((int)Math.Min(mesh.CellKeyCount,1048576u)*16),0);
                            while(!ckr.done)yield return null;
                            if(!ckr.hasError){var cu=ckr.GetData<uint>().ToArray();using(var bw=new BinaryWriter(new FileStream(Path.Combine(output,"cellkeys-mesh-"+spec.id+".bin"),FileMode.Create))){foreach(var x in cu)bw.Write(x);}}
                        }
                        var kr=AsyncGPUReadback.Request(mesh.WorkKeys,checked((int)V*16),0);while(!kr.done)yield return null;
                        if(kr.hasError){Fail("Density key readback "+spec.id);yield break;}
                        var k=kr.GetData<Stage17E3Validator.Box>().ToArray();yield return null;
                        var ir=AsyncGPUReadback.Request(mesh.WorkIndices,checked((int)T*12),0);while(!ir.done)yield return null;
                        if(ir.hasError){Fail("Density index readback "+spec.id);yield break;}
                        var ix=ir.GetData<uint>().ToArray();
                        var val=Stage17E3Validator.Validate(v,ix,k,Path.Combine(output,"rejections-density-"+spec.id+".txt"));
                        var acc=Stage17E3DensityMetrics.Compute(v,ix,k,spec,val,spec.h);
                        res.vertices=V;res.triangles=T;res.validation=val;res.accuracy=acc;
                        res.geometryHash=val.geometrySHA256;res.validatorPassed=val.passed;
                        res.accuracyWithinTolerance=acc.withinTolerance;
                        res.classification=ClassifyDensity(spec,val,acc,false,null,out string reason2);
                        res.classificationReason=reason2;
                        CubeLodDiagnostics cldn=null;
                        yield return CollectCubeDiagnostics(spec.id,step,publishedNodes,treeRefined,treeCoarsened,val,v,ix,k,x=>{cldn=x;});
                        res.cubeLod=cldn;
                        if(cellDiagnostics){
                            var failRefs=ParseFailureCells(Path.Combine(output,"rejections-density-"+spec.id+".txt"),cellDiagnosticsMax);
                            if(failRefs.Count>0){
                                string cellFile="cell-diagnostics.jsonl";int written=0;
                                foreach(var pair in failRefs){
                                    var cd=Stage17E3CellDiagnostics.Diagnose(spec,pair.Key,v,ix,k,pair.Value.ToArray(),spec.id);
                                    cd.routeTest="density";
                                    File.AppendAllText(Path.Combine(output,cellFile),JsonUtility.ToJson(cd)+"\n");
                                    written++;
                                }
                                res.cellDiagnosticsCount=written;res.cellDiagnosticsFile=cellFile;
                            }
                        }
                        File.AppendAllText(resultsPath,JsonUtility.ToJson(res)+"\n");
                        Mark("density case "+spec.id+" "+res.classification+" V="+V+" T="+T+
                            " maxErr="+acc.maxRadialError.ToString("G4",CultureInfo.InvariantCulture)+
                            " rmsErr="+acc.rmsRadialError.ToString("G4",CultureInfo.InvariantCulture)+
                            " topo="+val.passed);
                        bool capture=(level==8 && (spec.id=="sweep-L8-r8-a0p2" || spec.id=="sweep-L8-r6-a0p2" ||
                            spec.id=="sweep-L8-r4-a0p05" || spec.id=="sweep-L8-r4-a0p2" ||
                            spec.id=="sweep-L8-r3-a0p05" || spec.id=="sweep-L8-r2-a0p05" ||
                            spec.id=="sweep-L8-r1p5-a0p2" || spec.id=="mode-F-L8" || spec.id=="mode-E-L8")) ||
                            (level==10 && (spec.id=="sweep-L10-r8-a0p2" || spec.id=="sweep-L10-r4-a0p05" ||
                            spec.id=="sweep-L10-r8-a0p05"));
                        if(capture){
                            CaptureDensityShots(res,val,leaves,ref shotNumber);
                        }
                    }
                }
                WriteImageManifest();
                if(!failed){step=0;done=true;}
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
            var arc60=new Point("D-surface",SurfaceArc(60,15),p,60,true);
            route.Add(arc60);
            // F: keep moving along the surface across multiple L5 root boundaries.
            var root75=new Point("F-roots",SurfaceArc(75,15),p,120,true);
            var root90=new Point("F-roots",SurfaceArc(90,15),p,120,true);
            var root105=new Point("F-roots",SurfaceArc(105,15),p,120,true);
            var root120=new Point("F-roots",SurfaceArc(120,15),p,120,true);
            route.Add(root75);route.Add(root90);route.Add(root105);route.Add(root120);
            // G: slow radial retreat allowing coarsening.
            Vector3 dir120=new Vector3(Mathf.Sin(120f*Mathf.Deg2Rad),0,-Mathf.Cos(120f*Mathf.Deg2Rad));
            var retreat900=new Point("G-retreat",dir120*900f,p,300);
            route.Add(retreat900);
            if(Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_TRANSITION_SHOTS")=="1"){
                int n=14;
                foreach(var pair in new[]{Tuple.Create(arc60,60f),Tuple.Create(root75,75f),Tuple.Create(root90,90f),Tuple.Create(root105,105f),Tuple.Create(root120,120f),Tuple.Create(retreat900,120f)}){
                    var pt=pair.Item1;float a=pair.Item2*Mathf.Deg2Rad;
                    Vector3 pos=pt.position;Vector3 outward=pos.normalized;
                    Vector3 tangent=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    Vector3 forward=(Mathf.Cos(35f*Mathf.Deg2Rad)*tangent+Mathf.Sin(35f*Mathf.Deg2Rad)*(-outward)).normalized;
                    string tag=pt.test+"-"+Mathf.RoundToInt(pair.Item2)+"deg";
                    bool highAltitude=pt==retreat900;
                    Vector3 look=highAltitude?Vector3.zero:pos+forward*100f;bool tangentUp=!highAltitude;
                    AddShot(pt,n++,tag+"-shaded","Transition position "+tag,"Shaded geometry at transition route position "+tag+".",look,45f,false,tangentUp,"shaded");
                    AddShot(pt,n++,tag+"-wire","Transition position "+tag,"Actual emitted triangle wireframe at transition route position "+tag+".",look,45f,false,tangentUp,"shaded+wire");
                }
            }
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
        void SetTreeSpatialPolicy(CubeLodPolicy cube)
        {
            activeCubePolicy=null;
            if(spatialPolicy==SpatialLodPolicyMode.Cubic){
                activeCubePolicy=cube??defaultCubePolicy;
                tree.SetCubeLodPolicy(activeCubePolicy);
            } else tree.SetCubeLodPolicy(null);
        }
        static CubeSurfaceStats ComputeCubeSurface(Stage17E3Validator.Box[] keys,uint[] ix)
        {
            ComputeLodStats(keys,ix,out int[] vertexLevels,out int[] minLevels,out int[] maxLevels,
                out int[] sigKeys,out int[] sigCounts,out int regular,out int transition,out int distinct);
            var s=new CubeSurfaceStats{vertexCountPerLod=vertexLevels,triangleMinLevelCounts=minLevels,
                triangleMaxLevelCounts=maxLevels,regularTriangles=regular,transitionTriangles=transition,
                distinctOutputLevels=distinct,transitionSignatureKeys=sigKeys,transitionSignatureCounts=sigCounts,
                vertices=keys.Length,triangles=ix.Length/3,minOutputLod=255,maxOutputLod=0};
            for(int i=0;i<9;i++)if(vertexLevels[i]>0){if(i+5<s.minOutputLod)s.minOutputLod=i+5;if(i+5>s.maxOutputLod)s.maxOutputLod=i+5;}
            if(s.maxOutputLod==0)s.minOutputLod=0;
            return s;
        }
        IEnumerator CollectCubeDiagnostics(string test,int diagStep,int nodeCount,int refined,int coarsened,
            Stage17E3Validator.Result val,Vector4[] verts,uint[] ix,Stage17E3Validator.Box[] keys,Action<CubeLodDiagnostics> done)
        {
            if(spatialPolicy!=SpatialLodPolicyMode.Cubic || cubeDiag==null || activeCubePolicy==null ||
               nodeCount<=0 || tree.PublishedNodes==null){done(null);yield break;}
            uint[] words=null;bool finished=false;
            yield return cubeDiag.Run(tree.PublishedNodes,tree.PublishedState,tree.PublishedNodeCapacity,nodeCount,
                spatialPolicy,activeCubePolicy,lodPosition,w=>{words=w;finished=true;});
            if(!finished || words==null){done(null);yield break;}
            var tm=tree.Metrics;
            var d=new CubeLodDiagnostics{test=test,runMode=runMode,step=diagStep,processId=processId,
                spatialPolicy="cubic",playerPosition=lodPosition,uniformControl=activeCubePolicy.UniformControl,
                cubicHysteresisCells=activeCubePolicy.HysteresisCells,refinementCount=refined,coarseningCount=coarsened,
                zones=Stage17CubeLodDiagnostics.BuildZones(activeCubePolicy,lodPosition,words),
                surface=ComputeCubeSurface(keys,ix),validation=val};
            Stage17CubeLodDiagnostics.ApplyGpuWords(d,words,nodeCount);
            int balanceSplits=0;
            try{var bs=tree.ReadPublishedBalanceStats();for(int i=0;i<bs.Length;i++)balanceSplits+=checked((int)bs[i]);}catch{}
            d.balancePropagationCount=balanceSplits;
            if(val!=null){d.inwardFacingTriangles=val.flippedTriangles;d.degenerateTriangles=val.degenerateTriangles;
                d.duplicateTriangles=val.duplicateTriangles;d.invalidVertexIndices=val.invalidVertexIndices;}
            Stage17CubeLodDiagnostics.FillCapacity(d,tm.NodeCapacity,tm.LeafCapacity,1048576,16777216,
                nodeCount,tm.NodeHighWater,tm.LeafHighWater,(uint)verts.Length,(uint)(ix.Length/3),
                tm.AllocatedBytes,tm.PeakBytes,mesh.AllocatedBytes,mesh.PeakBytes,tm.BudgetBytes,tm.Growths,
                mesh.RefineCapacityRejected,mesh.RefineRestoreCount);
            if(cubeCpuValidate || (runMode=="cube" && diagStep%4==0)){
                var nr=AsyncGPUReadback.Request(tree.PublishedNodes,checked(nodeCount*32),0);
                while(!nr.done)yield return null;
                if(!nr.hasError){var nodes=nr.GetData<StageCNode>().ToArray();
                    Stage17CubeLodDiagnostics.CpuValidate(d,nodes,nodeCount,tree.PublishedNodeCapacity);}
            }
            File.AppendAllText(Path.Combine(output,CubeDiagFile),JsonUtility.ToJson(d)+"\n");
            done(d);
        }
        IEnumerator ReadLeafHash(int leafCount,int nodeCount,Action<string> done)
        {
            if(leafCount<=0 || tree.PublishedLeaves==null){done(null);yield break;}
            var request=AsyncGPUReadback.Request(tree.PublishedLeaves,checked(leafCount*4),0);
            while(!request.done)yield return null;
            if(request.hasError){done(null);yield break;}
            var data=request.GetData<uint>();
            byte[] raw=new byte[8+data.Length*4];
            Buffer.BlockCopy(BitConverter.GetBytes(nodeCount),0,raw,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes(data.Length),0,raw,4,4);
            for(int i=0;i<data.Length;i++){uint x=data[i];int o=8+i*4;
                raw[o]=(byte)(x&255);raw[o+1]=(byte)((x>>8)&255);raw[o+2]=(byte)((x>>16)&255);raw[o+3]=(byte)((x>>24)&255);}
            string hash;using(var sha=SHA256.Create()){
                var h=sha.ComputeHash(raw);var sb=new System.Text.StringBuilder(h.Length*2);
                foreach(byte b in h)sb.Append(b.ToString("x2"));hash=sb.ToString();}
            done(hash);
        }
        IEnumerator WaitPublished(Point point,double cameraMs,Stopwatch totalWatch,Vector3 previousPos)
        {
            Mark($"tree-begin camera={lodPosition}");
            bool submitted=false;
            double waitSubmit=0;
            var sw=Stopwatch.StartNew();
            SetTreeSpatialPolicy(point.cube);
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
            if(cellDiagnostics && !validation.passed && activeFieldSpec!=null){
                var failRefs=ParseFailureCells(Path.Combine(output,$"rejections-{step:D3}.txt"),cellDiagnosticsMax);
                int written=0;
                foreach(var pair in failRefs){
                    var cd=Stage17E3CellDiagnostics.Diagnose(activeFieldSpec,pair.Key,v,ix,k,pair.Value.ToArray(),"route-step-"+step);
                    cd.routeTest=point.test;cd.routeStep=step;cd.cameraPosition=eye.transform.position;cd.lodPosition=lodPosition;
                    cd.distanceToSurface=lodPosition.magnitude-500f;
                    File.AppendAllText(Path.Combine(output,"cell-diagnostics-route.jsonl"),JsonUtility.ToJson(cd)+"\n");written++;
                }
                Mark("route cell diagnostics step="+step+" count="+written);
            }
            if(densityRouteMetrics && activeFieldSpec!=null){
                var acc=Stage17E3DensityMetrics.Compute(v,ix,k,activeFieldSpec,validation,activeFieldSpec.h);
                var rr=new DensityRouteRecord{test=point.test,utc=DateTime.UtcNow.ToString("O"),
                    geometryHash=validation.geometrySHA256,step=step,processId=processId,
                    regularTriangles=regularTriangles,transitionTriangles=transitionTriangles,
                    distinctOutputLevels=distinctOutputLevels,vertices=mesh.SurfaceCount,triangles=mesh.TriangleCount,
                    field=activeFieldSpec,validation=validation,accuracy=acc};
                File.AppendAllText(Path.Combine(output,"density-route-metrics.jsonl"),JsonUtility.ToJson(rr)+"\n");
                Mark($"density-route step={step} {point.test} maxErr={acc.maxRadialError:F4} rms={acc.rmsRadialError:F4} transMax={acc.transitionMaxRadialError:F4} topo={validation.passed}");
            }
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
                refineCandidates=mesh.RefineCandidates,refinedCells=mesh.RefinedCells,
                refineRejectedCoarser=mesh.RefineRejectedCoarser,refineRejectedMaxLevel=mesh.RefineRejectedMaxLevel,
                refineChildren=mesh.RefineChildren,refineBalanceSplits=mesh.RefineBalanceSplits,localRefinement=mesh.LocalRefinement,localRefinePasses=mesh.LocalRefinePasses,refineCapacityRejected=mesh.RefineCapacityRejected,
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
            rec.refineRestoreCount=mesh.RefineRestoreCount;
            yield return ReadHierarchyStats(rec);
            if(spatialPolicy==SpatialLodPolicyMode.Cubic || Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_HASH_HIERARCHY")=="1"){
                int leafTotal=0;if(rec.leaves!=null)for(int li=0;li<rec.leaves.Length;li++)leafTotal=checked(leafTotal+(int)rec.leaves[li]);
                string lh=null;yield return ReadLeafHash(leafTotal,rec.publishedNodeCount,h=>{lh=h;});
                if(lh!=null)rec.hierarchySHA256=lh;
            }
            CubeLodDiagnostics cld=null;
            yield return CollectCubeDiagnostics(point.test,step,rec.publishedNodeCount,(int)rec.refined,(int)rec.coarsened,
                validation,v,ix,k,d=>{cld=d;});
            rec.cubeLod=cld;
            if(m.GrowthEvents.Count>0){
                foreach(var g in m.GrowthEvents)try{File.AppendAllText(Path.Combine(output,"growth-events.jsonl"),
                    JsonUtility.ToJson(new GrowthRecord{step=step,test=point.test,oldNodes=g.OldNodes,oldLeaves=g.OldLeaves,
                        nodes=g.Nodes,leaves=g.Leaves,requiredNodes=g.RequiredNodes,requiredLeaves=g.RequiredLeaves})+ "\n");}catch{}
            }
            Mark("stats-read");
            if(point.test=="H-stationary-refined" && point.shots.Count>0) yield return HashPublishedLeaves(rec);
            if(!validation.passed){
                string dumpTrans=Environment.GetEnvironmentVariable("STAGE17_PHASE_E3_DUMP_TRANS");
                if(!string.IsNullOrEmpty(dumpTrans) && mesh.ApproachE && (dumpTrans=="1" || dumpTrans=="all" || dumpTrans==step.ToString())){
                    string dumpPath=Path.Combine(output,$"work-state-{step:D3}.bin");
                    yield return mesh.DumpWorkState(dumpPath);
                    Mark("work-state-dumped step="+step+" path="+dumpPath);
                }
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
                new Point("uniform-L5",new Vector3(10000,0,0),Uniform(5),0,false,CubeLodPolicy.Uniform(5)),
                new Point("uniform-L6",new Vector3(10000,0,0),Uniform(6),0,false,CubeLodPolicy.Uniform(6)),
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
                SetTreeSpatialPolicy(CubeLodPolicy.Uniform(level));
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
                var m=tree.Metrics;uint[] leaves=null;int publishedNodes=0,refined=0,coarsened=0;
                var stats=AsyncGPUReadback.Request(tree.PublishedStats);while(!stats.done)yield return null;
                if(!stats.hasError){var d=stats.GetData<uint>();leaves=new uint[9];for(int i=0;i<9;i++)leaves[i]=d[i];
                    if(d.Length>13){refined=checked((int)d[12]);coarsened=checked((int)d[13]);}
                    if(d.Length>14)publishedNodes=checked((int)d[14]);}
                probe.status=val.passed?"VALIDATED":"VALIDATION_FAILED";
                probe.error=val.passed?null:"independent validation";
                probe.validation=val;probe.geometryHash=val.geometrySHA256;probe.activeLevels=ActiveLevels(leaves);
                probe.vertices=mesh.SurfaceCount;probe.triangles=mesh.TriangleCount;probe.leaves=leaves;
                probe.growths=m.Growths;probe.nodeCapacity=m.NodeCapacity;probe.leafCapacity=m.LeafCapacity;
                probe.nodeHighWater=m.NodeHighWater;probe.leafHighWater=m.LeafHighWater;
                probe.hierarchyBytes=m.AllocatedBytes;probe.peakHierarchyBytes=m.PeakBytes;
                probe.meshBytes=mesh.AllocatedBytes;probe.meshPeakBytes=mesh.PeakBytes;probe.budgetBytes=m.BudgetBytes;
                CubeLodDiagnostics cldu=null;
                yield return CollectCubeDiagnostics(point.test,step,publishedNodes,refined,coarsened,val,v,ix,k,x=>{cldu=x;});
                probe.cubeLod=cldu;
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
                SetTreeSpatialPolicy(CubeLodPolicy.Uniform(level));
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
        [Serializable] sealed class MovementRecord
        {
            public string test,phase,spatialPolicy,utc,error,geometryHash,hierarchySHA256;
            public int step,index,repeat,processId,refined,coarsened,growths;
            public Vector3 position,previousPosition;
            public float moveDistance;
            public uint vertices,triangles;
            public uint[] leaves;
            public bool meshValidationPassed;
            public int inwardFacingTriangles,boundaryEdges,nonManifoldEdges,windingConflicts,degenerateTriangles,
                duplicateTriangles,invalidVertexIndices,components,euler;
            public Stage17E3Validator.Result validation;
            public CubeLodDiagnostics cubeLod;
            public int nodeCapacity,leafCapacity,nodeHighWater,leafHighWater;
            public long hierarchyBytes,meshBytes;
        }
        sealed class MovePoint
        {
            public string test,phase;
            public Vector3 position;
            public int repeat,repeatCount;
        }
        IEnumerator RunCubeMovement()
        {
            var moves=new List<MovePoint>();
            var bottom=new Vector3(0,0,-515);
            float[] alts={15,17,31,33,63,65,127,129,255,257,511,513,1023,1025,2047,2049};
            for(int i=0;i<alts.Length;i++)moves.Add(new MovePoint{test="radial-negative-Z-alt"+alts[i].ToString("0",CultureInfo.InvariantCulture),phase="radial-out",position=new Vector3(0,0,-(500+alts[i]))});
            for(int i=alts.Length-1;i>=0;i--)moves.Add(new MovePoint{test="radial-negative-Z-alt"+alts[i].ToString("0",CultureInfo.InvariantCulture),phase="radial-in-reverse",position=new Vector3(0,0,-(500+alts[i]))});
            float[] xo={-33,-32,-17,-16,-8,0,8,16,17,32,33};
            for(int i=0;i<xo.Length;i++)moves.Add(new MovePoint{test="lateral-X-offset"+xo[i].ToString("0",CultureInfo.InvariantCulture),phase="lateral-X",position=bottom+new Vector3(xo[i],0,0)});
            float[] yo={-33,-16,0,16,33};
            for(int i=0;i<yo.Length;i++)moves.Add(new MovePoint{test="lateral-Y-offset"+yo[i].ToString("0",CultureInfo.InvariantCulture),phase="lateral-Y",position=bottom+new Vector3(0,yo[i],0)});
            float[] eo={0,22,23,24,44,45,46};
            Vector3 edgeDir=new Vector3(1,1,0).normalized;
            for(int i=0;i<eo.Length;i++)moves.Add(new MovePoint{test="edge-XY-offset"+eo[i].ToString("0",CultureInfo.InvariantCulture),phase="edge-XY",position=bottom+edgeDir*eo[i]});
            float[] co={0,27,28,29,54,55,56};
            Vector3 cornerDir=new Vector3(1,1,-1).normalized;
            for(int i=0;i<co.Length;i++)moves.Add(new MovePoint{test="corner-XYZ-offset"+co[i].ToString("0",CultureInfo.InvariantCulture),phase="corner-XYZ",position=bottom+cornerDir*co[i]});
            // Repeated updates at identical positions.
            Vector3[] repeatPos={bottom,new Vector3(0,0,-517),new Vector3(17,0,-515)};
            for(int r=0;r<repeatPos.Length;r++)
                for(int k=0;k<3;k++)moves.Add(new MovePoint{test="repeated-position-"+r,phase="repeated",position=repeatPos[r],repeat=k,repeatCount=3});
            var defaultPolicy=PlayerLodPolicy.Default();
            var records=new List<MovementRecord>();
            Vector3 previous=moves[0].position;
            int index=0;
            foreach(var mp in moves){
                yield return null;
                step++;index++;
                var totalWatch=Stopwatch.StartNew();
                eye.transform.position=mp.position;lodPosition=mp.position;
                SetTreeSpatialPolicy(null);
                bool submitted=false;
                while(!submitted){
                    submitted=tree.Begin(lodPosition,defaultPolicy);
                    if(!submitted){if(!string.IsNullOrEmpty(tree.Metrics.Error))break;yield return null;}
                }
                var rec=new MovementRecord{test=mp.test,phase=mp.phase,index=index,step=step,repeat=mp.repeat,processId=processId,
                    spatialPolicy=spatialPolicy==SpatialLodPolicyMode.Cubic?"cubic":"radial",utc=DateTime.UtcNow.ToString("O"),
                    position=mp.position,previousPosition=previous,moveDistance=Vector3.Distance(previous,mp.position)};
                previous=mp.position;
                if(!submitted){
                    rec.error="hierarchy submit rejected: "+tree.Metrics.Error;
                } else {
                    while(tree.State==StageC4DynamicCapacity.UpdateState.Running){tree.Tick();yield return null;}
                    if(tree.State!=StageC4DynamicCapacity.UpdateState.Published){
                        rec.error="hierarchy rejected: "+tree.Metrics.Error;
                    } else {
                        var tm=tree.Metrics;
                        rec.growths=tm.Growths;rec.nodeCapacity=tm.NodeCapacity;rec.leafCapacity=tm.LeafCapacity;
                        rec.nodeHighWater=tm.NodeHighWater;rec.leafHighWater=tm.LeafHighWater;
                        rec.hierarchyBytes=tm.AllocatedBytes;rec.meshBytes=mesh.AllocatedBytes;
                        yield return mesh.Build(tree);
                        if(mesh.Error!=null){
                            rec.error="mesh rejected: "+mesh.Error;
                        } else {
                            uint V=mesh.SurfaceCount,T=mesh.TriangleCount;
                            // This device requires one readback per frame with a frame gap.
                            yield return null;
                            var vr=AsyncGPUReadback.Request(mesh.WorkVertices,checked((int)V*16),0);while(!vr.done)yield return null;
                            bool evr=vr.hasError;var v=evr?new Vector4[0]:vr.GetData<Vector4>().ToArray();
                            yield return null;
                            var kr=AsyncGPUReadback.Request(mesh.WorkKeys,checked((int)V*16),0);while(!kr.done)yield return null;
                            bool ekr=kr.hasError;var kk=ekr?new Stage17E3Validator.Box[0]:kr.GetData<Stage17E3Validator.Box>().ToArray();
                            yield return null;
                            var ir=AsyncGPUReadback.Request(mesh.WorkIndices,checked((int)T*12),0);while(!ir.done)yield return null;
                            bool eir=ir.hasError;var ix=eir?new uint[0]:ir.GetData<uint>().ToArray();
                            if(evr || ekr || eir){
                                rec.error="diagnostic readback failed v="+evr+" k="+ekr+" i="+eir+" V="+V+" T="+T;
                            } else {
                                var val=Stage17E3Validator.Validate(v,ix,kk,Path.Combine(output,$"rejections-cube-move-{index:D3}.txt"));
                                rec.vertices=V;rec.triangles=T;rec.geometryHash=val.geometrySHA256;
                                rec.meshValidationPassed=val.passed;rec.validation=val;
                                rec.inwardFacingTriangles=val.flippedTriangles;rec.boundaryEdges=val.boundaryEdges;
                                rec.nonManifoldEdges=val.nonManifoldEdges;rec.windingConflicts=val.windingConflicts;
                                rec.degenerateTriangles=val.degenerateTriangles;rec.duplicateTriangles=val.duplicateTriangles;
                                rec.invalidVertexIndices=val.invalidVertexIndices;rec.components=val.components;rec.euler=val.euler;
                                int pubNodes=0;
                                yield return null;
                                var stats=AsyncGPUReadback.Request(tree.PublishedStats);while(!stats.done)yield return null;
                                if(!stats.hasError){var dd=stats.GetData<uint>();rec.leaves=new uint[9];for(int i=0;i<9;i++)rec.leaves[i]=dd[i];
                                    if(dd.Length>13){rec.refined=checked((int)dd[12]);rec.coarsened=checked((int)dd[13]);}
                                    if(dd.Length>14)pubNodes=checked((int)dd[14]);}
                                int leafTotal=0;if(rec.leaves!=null)for(int li=0;li<rec.leaves.Length;li++)leafTotal=checked(leafTotal+(int)rec.leaves[li]);
                                string lh=null;yield return null;yield return ReadLeafHash(leafTotal,pubNodes,h=>{lh=h;});
                                rec.hierarchySHA256=lh;
                                CubeLodDiagnostics cdm=null;yield return null;
                                yield return CollectCubeDiagnostics(mp.test+"#"+mp.repeat,step,pubNodes,rec.refined,rec.coarsened,
                                    val,v,ix,kk,x=>{cdm=x;});
                                rec.cubeLod=cdm;
                                mesh.Publish();
                            }
                        }
                    }
                }
                records.Add(rec);
                File.AppendAllText(Path.Combine(output,"cube-movement.jsonl"),JsonUtility.ToJson(rec)+"\n");
                Mark($"cube-move {index}/{moves.Count} {mp.test} {mp.phase} pass={rec.meshValidationPassed} err={rec.error}");
            }
            if(records.Count>0){
                int passed=0,failedV=0,errors=0;foreach(var r in records){if(r.error!=null)errors++;else if(r.meshValidationPassed)passed++;else failedV++;}
                File.WriteAllText(Path.Combine(output,"cube-movement-summary.json"),"{\"samples\":"+records.Count+",\"meshValidationPassed\":"+passed+",\"meshValidationFailed\":"+failedV+",\"errors\":"+errors+",\"spatialPolicy\":\""+records[0].spatialPolicy+"\"}\n");
            }
            done=true;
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
