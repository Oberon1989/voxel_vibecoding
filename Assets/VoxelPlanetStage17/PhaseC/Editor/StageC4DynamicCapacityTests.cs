using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

namespace VoxelPlanetStage17.PhaseC
{
    // Test-only readbacks are asynchronous. Production never traverses or reads back nodes.
    public static class StageC4DynamicCapacityTests
    {
        [Serializable] public sealed class Result
        {
            public bool passed,smoke;
            public string device,api,error,digest;
            public int frames,assertions,growths,multiGrowths,expectedFailures,reusedFrames;
            public int peakNodes,peakLeaves,peakPairs;
            public long peakBytes,budgetBytes,balanceProbes;
            public double wallMs,dispatchMs,readbackMs,allocationMs;
            public List<Sample> samples=new List<Sample>();
        }
        [Serializable] public sealed class Sample
        {
            public string name,hash;
            public int nodes,leaves,pairs,nodeCapacity,leafCapacity,pairCapacity,growths;
            public uint[] levels;
            public long allocated,used,peak,remaining;
            public double totalMs,dispatchMs,readbackMs,allocationMs;
        }
        static Result result;
        static readonly string Dir="Assets/VoxelPlanetStage17/PhaseC/Resources/";
        static ComputeShader Load(string name)
        {var s=AssetDatabase.LoadAssetAtPath<ComputeShader>(Dir+name+".compute");Check(s!=null,"Missing "+name);return s;}
        static void Check(bool ok,string why){result.assertions++;if(!ok)throw new InvalidOperationException(why);}
        sealed class Shaders
        {
            public ComputeShader h=Load("StageC4DynamicHierarchy"),n=Load("StageC4DynamicNeighbors"),
                l=Load("StageC4DynamicLeaves"),s=Load("StageC4DynamicStats"),v=Load("StageC4DynamicValidation");
            public StageC4DynamicCapacity Manager(int n0,int l0,int p0,long budget,Func<string,int,int,bool> fail=null)
            {return new StageC4DynamicCapacity(h,n,l,s,v,n0,l0,p0,budget,fail);}
        }
        static PlayerLodPolicy Small(){return new PlayerLodPolicy(new float[]{200,100,50,24,12,6,3,1.5f},2);}
        static IEnumerator Update(StageC4DynamicCapacity m,Vector3 p,PlayerLodPolicy policy,bool pairs,bool reverse=false,bool expectFailure=false)
        {
            var timer=Stopwatch.StartNew();
            while(!m.Begin(p,policy,pairs,reverse)){
                if(m.State==StageC4DynamicCapacity.UpdateState.Rejected)break;
                Check(timer.Elapsed.TotalMinutes<30,"Begin timeout");yield return null;
            }
            while(m.State==StageC4DynamicCapacity.UpdateState.Running){
                m.Tick();Check(timer.Elapsed.TotalMinutes<30,"GPU transaction timeout");yield return null;
            }
            Check(m.State==(expectFailure?StageC4DynamicCapacity.UpdateState.Rejected:StageC4DynamicCapacity.UpdateState.Published),
                "Unexpected transaction state: "+m.Metrics.Error);
        }
        static IEnumerator Read<T>(ComputeBuffer buffer,int bytes,Action<T[]> receive) where T:struct
        {
            var r=AsyncGPUReadback.Request(buffer,bytes,0);var timer=Stopwatch.StartNew();
            while(!r.done){Check(timer.Elapsed.TotalMinutes<30,"Readback timeout");yield return null;}
            Check(!r.hasError,"Test readback failed");receive(r.GetData<T>().ToArray());
        }
        static IEnumerator ReadWords(ComputeBuffer buffer,int count,Action<uint[]> receive)
        {return Read<uint>(buffer,checked(count*4),receive);}
        static int Probe(int lo,int width,int dir){return dir<0?2*lo-1:dir>0?2*(lo+width)+1:2*lo+width;}
        static int Locate(StageCNode[] nodes,int x,int y,int z)
        {
            if(x<0 || y<0 || z<0 || x>=4096 || y>=4096 || z>=4096)return -1;
            int i=(x/512)*64+(y/512)*8+z/512;
            for(int depth=0;depth<=8;depth++){
                if(i<0 || i>=nodes.Length)throw new InvalidOperationException("Independent lookup range");
                var b=nodes[i];if(b.Child==uint.MaxValue)return i;
                int w=1<<(13-(int)b.Level);
                int c=(x>=2*b.X+w?1:0)|(y>=2*b.Y+w?2:0)|(z>=2*b.Z+w?4:0);
                i=checked((int)b.Child+c);
            }
            throw new InvalidOperationException("Independent lookup depth");
        }
        static ulong Pair(int a,int b){return ((ulong)(uint)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);}
        static double Gap(double lo,double w,double p){return Math.Max(0,Math.Max(lo-p,p-lo-w));}
        static void Validate(StageCNode[] nodes,uint[] leafIndices,StageCContact[] contacts,uint[] stats,uint[] audit,
            Vector3 p,PlayerLodPolicy policy,bool pairs)
        {
            var h=IndependentHierarchyValidator.Validate(nodes);
            Check(audit[0]==0 && audit[1]==nodes.Length && audit[2]==h.leaves,"GPU validation counters");
            Check(leafIndices.Length==h.leaves,"Leaf count");
            for(int i=0,prev=-1;i<leafIndices.Length;i++){
                uint index=leafIndices[i];Check(index<nodes.Length && index>prev && nodes[index].Child==uint.MaxValue,"Leaf index");prev=(int)index;
            }
            var expected=pairs?new HashSet<ulong>():null;
            foreach(var index in leafIndices){
                var a=nodes[index];int w=1<<(13-(int)a.Level),x=(int)a.X,y=(int)a.Y,z=(int)a.Z;
                if(a.Level<13){
                    double dx=Gap(x*.5-512,w*.5,p.x),dy=Gap(y*.5-512,w*.5,p.y),dz=Gap(z*.5-512,w*.5,p.z);
                    if(Math.Sqrt(dx*dx+dy*dy+dz*dz)<=policy.RadiusForLevel((int)a.Level+1))
                        throw new InvalidOperationException("Required finer leaf missing");
                }
                // A coarser neighbor two or more levels away must share a plane
                // aligned to 4*w. The fine-side probe detects every such contact.
                if(!pairs && a.Level<7)continue;
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++){
                    if(dx==0 && dy==0 && dz==0)continue;
                    if(!pairs){int span=4*w;
                        if((dx!=0 && (x+(dx>0?w:0))%span!=0) || (dy!=0 && (y+(dy>0?w:0))%span!=0) ||
                           (dz!=0 && (z+(dz>0?w:0))%span!=0))continue;}
                    int j=Locate(nodes,Probe(x,w,dx),Probe(y,w,dy),Probe(z,w,dz));if(j<0 || j==index)continue;
                    var b=nodes[j];if(Math.Abs((int)a.Level-(int)b.Level)>1)throw new InvalidOperationException("Independent 2:1 balance");
                    result.balanceProbes++;if(pairs)expected.Add(Pair((int)index,j));
                }
            }
            for(int i=0;i<9;i++)Check(stats[i]==h.leavesByLevel[i],"LOD distribution");
            Check(stats[14]==nodes.Length && stats[15]==0,"Stats validation");
            if(pairs){Check(expected.Count==contacts.Length,"Neighbor count");
                foreach(var c in contacts){
                    Check(c.First<nodes.Length && c.Second<nodes.Length && expected.Remove(Pair((int)c.First,(int)c.Second)),"Duplicate or missing contact");
                    var a=nodes[c.First];var b=nodes[c.Second];int wa=1<<(13-(int)a.Level),wb=1<<(13-(int)b.Level);
                    int fixedAxes=0;
                    foreach(var v in new[]{Tuple.Create((int)a.X,(int)b.X),Tuple.Create((int)a.Y,(int)b.Y),Tuple.Create((int)a.Z,(int)b.Z)}){
                        int lo=Math.Max(v.Item1,v.Item2),hi=Math.Min(v.Item1+wa,v.Item2+wb);
                        Check(hi>=lo,"Non-touching contact");if(hi==lo)fixedAxes++;
                    }
                    Check(c.FixedAxes==fixedAxes,"Contact dimension");
                }
                Check(expected.Count==0,"Missing contact");
            }
        }
        static string Hash(StageCNode[] nodes,uint[] indices,StageCContact[] contacts,uint[] stats)
        {
            using(var sha=SHA256.Create()){
                void Append<T>(T[] data) where T:struct {
                    int size=Marshal.SizeOf<T>(),step=Math.Max(1,1048576/size);
                    for(int i=0;i<data.Length;i+=step){int n=Math.Min(step,data.Length-i);
                        var bytes=new ReadOnlySpan<T>(data,i,n);var raw=System.Runtime.InteropServices.MemoryMarshal.AsBytes(bytes).ToArray();
                        sha.TransformBlock(raw,0,raw.Length,raw,0);}
                }
                Append(nodes);Append(indices);Append(contacts);Append(stats);
                sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
                return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
            }
        }
        static IEnumerator Snapshot(StageC4DynamicCapacity m,string name,Vector3 p,PlayerLodPolicy policy,bool pairs,Action<string> done)
        {
            uint[] state=null,leaf=null,stats=null,audit=null,ps=null;StageCNode[] nodes=null;uint[] indices=null;StageCContact[] contacts=null;
            yield return ReadWords(m.PublishedState,8,x=>state=x);yield return ReadWords(m.PublishedLeafState,4,x=>leaf=x);
            yield return ReadWords(m.PublishedStats,16,x=>stats=x);yield return ReadWords(m.PublishedValidation,4,x=>audit=x);
            yield return Read<StageCNode>(m.PublishedNodes,checked((int)state[0]*32),x=>nodes=x);
            yield return Read<uint>(m.PublishedLeaves,checked((int)leaf[0]*4),x=>indices=x);
            if(pairs){yield return ReadWords(m.PublishedPairState,4,x=>ps=x);
                yield return Read<StageCContact>(m.PublishedPairs,checked((int)ps[0]*80),x=>contacts=x);}
            else contacts=Array.Empty<StageCContact>();
            Validate(nodes,indices,contacts,stats,audit,p,policy,pairs);
            string hash=Hash(nodes,indices,contacts,stats);done(hash);
            var q=m.Metrics;var sample=new Sample{name=name,hash=hash,nodes=nodes.Length,leaves=indices.Length,pairs=contacts.Length,
                nodeCapacity=m.PublishedNodeCapacity,leafCapacity=m.PublishedLeafCapacity,pairCapacity=m.PublishedPairCapacity,
                growths=q.Growths,levels=new[]{stats[0],stats[1],stats[2],stats[3],stats[4],stats[5],stats[6],stats[7],stats[8]},
                allocated=q.AllocatedBytes,used=q.UsedBytes,peak=q.PeakBytes,remaining=q.RemainingBytes,
                totalMs=q.TotalMs,dispatchMs=q.DispatchMs,readbackMs=q.ReadbackMs,allocationMs=q.AllocationMs};
            result.samples.Add(sample);result.frames++;result.growths+=q.Growths;
            foreach(var g in q.GrowthEvents)if(g.Nodes>g.OldNodes && (g.Leaves>g.OldLeaves || g.Pairs>g.OldPairs) ||
                g.Leaves>g.OldLeaves && g.Pairs>g.OldPairs)result.multiGrowths++;
            result.peakNodes=Math.Max(result.peakNodes,nodes.Length);result.peakLeaves=Math.Max(result.peakLeaves,indices.Length);
            result.peakPairs=Math.Max(result.peakPairs,contacts.Length);result.peakBytes=Math.Max(result.peakBytes,q.PeakBytes);
            result.dispatchMs+=q.DispatchMs;result.readbackMs+=q.ReadbackMs;result.allocationMs+=q.AllocationMs;
        }
        static IEnumerator Growth(Shaders s)
        {
            using(var m=s.Manager(512,64,1,512L<<20)){
                var policy=Small();yield return Update(m,new Vector3(2,.5f,.5f),policy,true);
                Check(m.Metrics.Growths>=2,"Expected repeated growth");
                yield return Snapshot(m,"growth",new Vector3(2,.5f,.5f),policy,true,x=>{});
                Check(result.multiGrowths>0,"Expected simultaneous leaf and pair growth");
            }
        }
        static List<Vector3> Path()
        {
            var p=new List<Vector3>();foreach(float x in new[]{2f,2.9f,2.9f,6f,2f})p.Add(new Vector3(x,.5f,.5f));
            for(int i=0;i<8;i++){double a=i*Math.PI/4;p.Add(new Vector3((float)(500*Math.Cos(a)),0,(float)(500*Math.Sin(a))));}
            p.AddRange(new[]{new Vector3(0,500,0),new Vector3(0,-500,0),new Vector3(-384.1f,0,0),new Vector3(-383.9f,0,0),
                Vector3.zero,new Vector3(520,0,0),new Vector3(511.5f,511.5f,511.5f),new Vector3(2,.5f,.5f)});return p;
        }
        static IEnumerator Movement(Shaders s)
        {
            string reference=null;
            for(int direction=0;direction<2;direction++){
                var hashes=new StringBuilder();using(var m=s.Manager(512,64,1,512L<<20)){
                    var policy=Small();var path=Path();
                    for(int repeat=0;repeat<3;repeat++)foreach(var p in path){
                        yield return Update(m,p,policy,true,direction!=0);
                        string hash=null;yield return Snapshot(m,"movement",p,policy,true,x=>hash=x);
                        if(repeat==0)hashes.Append(hash);
                        if(repeat==2){Check(m.Metrics.Growths==0,"Repeated route grew buffers");result.reusedFrames++;}
                    }
                }
                string text=hashes.ToString();if(direction==0)reference=text;else Check(text==reference,"Reverse dispatch determinism");
            }
        }
        static IEnumerator Failures(Shaders s)
        {
            bool inject=false;var policy=Small();var far=new Vector3(100000,0,0);
            using(var m=s.Manager(512,512,0,64L<<20,(name,n,stride)=>inject && name=="Nodes")){
                yield return Update(m,far,policy,false);var old=m.PublishedNodes;string before=null,after=null;
                yield return Snapshot(m,"before-failure",far,policy,false,x=>before=x);
                inject=true;yield return Update(m,Vector3.zero,policy,false,expectFailure:true);
                Check(m.PublishedNodes==old && m.Metrics.Error.Contains("Nodes"),"Injected failure lost publication");
                yield return Snapshot(m,"after-failure",far,policy,false,x=>after=x);
                Check(before==after,"Injected failure changed published data");result.expectedFailures++;
            }
            using(var m=s.Manager(512,512,0,23000)){
                yield return Update(m,far,policy,false);var old=m.PublishedNodes;
                yield return Update(m,Vector3.zero,policy,false,expectFailure:true);
                Check(m.PublishedNodes==old && m.Metrics.Error.Contains("Budget"),"Budget failure lost publication");result.expectedFailures++;
            }
            bool invalid=false;try{using(var m=s.Manager(int.MaxValue,1,0,long.MaxValue)){} }catch(ArgumentOutOfRangeException){invalid=true;}
            Check(invalid,"Integer overflow capacity accepted");result.expectedFailures++;
        }
        static IEnumerator Target(Shaders s)
        {
            const long budget=5L<<30;const int oldLimit=65535*256;var policy=PlayerLodPolicy.Default();
            result.budgetBytes=budget;
            using(var m=s.Manager(oldLimit,oldLimit,0,budget)){
                foreach(var p in new[]{Vector3.zero,new Vector3(500,0,0),new Vector3(288.675f,288.675f,288.675f),Vector3.zero}){
                    yield return Update(m,p,policy,false);
                    Check(m.PublishedNodeCapacity>oldLimit,"50 m target did not grow beyond old limit");
                    yield return Snapshot(m,"target50m",p,policy,false,x=>{});
                }
            }
        }
        static IEnumerator Matrix(bool smoke)
        {
            var s=new Shaders();yield return Growth(s);
            if(!smoke){yield return Failures(s);yield return Movement(s);yield return Target(s);}
            var text=new StringBuilder();foreach(var x in result.samples)text.Append(x.hash);
            using(var sha=SHA256.Create())result.digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
        }
        static readonly Stack<IEnumerator> stack=new Stack<IEnumerator>();
        static Stopwatch timer;
        static void Start(bool smoke)
        {
            result=new Result{smoke=smoke,device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString()};
            timer=Stopwatch.StartNew();stack.Clear();stack.Push(Matrix(smoke));EditorApplication.update+=Pump;
        }
        static void Pump()
        {
            try {
                for(int i=0;i<64;i++){
                    if(stack.Count==0){Finish(true);return;}
                    var e=stack.Peek();if(!e.MoveNext()){(e as IDisposable)?.Dispose();stack.Pop();continue;}
                    if(e.Current is IEnumerator nested){stack.Push(nested);continue;}return;
                }
            }catch(Exception e){result.error=e.ToString();Finish(false);}
        }
        static void Finish(bool pass)
        {
            EditorApplication.update-=Pump;result.passed=pass;timer.Stop();result.wallMs=timer.Elapsed.TotalMilliseconds;
            while(stack.Count>0){try{(stack.Pop() as IDisposable)?.Dispose();}catch{}}
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_C4_DYNAMIC "+JsonUtility.ToJson(result));EditorApplication.Exit(pass?0:2);
        }
        public static void RunSmoke(){Start(true);}
        public static void RunMatrix(){Start(false);}
    }
}
