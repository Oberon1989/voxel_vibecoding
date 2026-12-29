using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    // Independent integer-box oracle. It does not use GPU keys, lookup, or balancing code.
    public static class StageCC4MovementTests
    {
        [Serializable] public sealed class Result
        {
            public bool passed,target;
            public string device,api,error,digest;
            public int frames,assertions,expectedRejections,peakNodes,peakLeaves,peakContacts,balanceRounds,skipped;
            public long allocatedBytes,balanceProbes;
            public double wallMilliseconds,updateWallMilliseconds;
            public List<Frame> samples=new List<Frame>();
        }
        [Serializable] public sealed class Frame
        {
            public float x,y,z;
            public uint[] leaves;
            public uint refined,coarsened,contacts;
            public string hash;
        }
        struct Box : IEquatable<Box>
        {
            public int x,y,z,l;
            public Box(int x,int y,int z,int l){this.x=x;this.y=y;this.z=z;this.l=l;}
            public int W { get { return 1<<(13-l); } }
            public bool Equals(Box b){return x==b.x && y==b.y && z==b.z && l==b.l;}
            public override bool Equals(object b){return b is Box && Equals((Box)b);}
            public override int GetHashCode(){unchecked{return (((x*397)^y)*397^z)*397^l;}}
            public Box Child(int c){int h=W/2;return new Box(x+(c%2)*h,y+((c/2)%2)*h,z+(c/4)*h,l+1);}
        }
        static Result result;
        static void Check(bool ok,string why){result.assertions++;if(!ok)throw new InvalidOperationException(why);}
        static void Reject(Action action,string why)
        {
            bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}
            Check(rejected,why);result.expectedRejections++;
        }
        static double Distance(Box b,Vector3 p)
        {
            double w=b.W*.5,dx=Gap(b.x*.5-512,w,p.x),dy=Gap(b.y*.5-512,w,p.y),dz=Gap(b.z*.5-512,w,p.z);
            return Math.Sqrt(dx*dx+dy*dy+dz*dz);
        }
        static double Gap(double lo,double w,double p){return Math.Max(0,Math.Max(lo-p,p-lo-w));}
        static void Select(Box b,Vector3 p,PlayerLodPolicy policy,HashSet<Box> old,
            HashSet<Box> split,Dictionary<Box,int> leaves)
        {
            double d=Distance(b,p);
            bool refine=b.l<13 && (d<=policy.RadiusForLevel(b.l+1)+.001 ||
                (old.Contains(b) && d<=policy.RadiusForLevel(b.l+1)+policy.Hysteresis+.001));
            if(!refine){leaves.Add(b,-1);return;}
            split.Add(b);
            for(int c=0;c<8;c++)Select(b.Child(c),p,policy,old,split,leaves);
        }
        // Query a point in doubled lattice coordinates, using only the reference leaf map.
        static bool Locate(Dictionary<Box,int> leaves,int x,int y,int z,out Box b)
        {
            b=default(Box);if(x<0 || y<0 || z<0 || x>=4096 || y>=4096 || z>=4096)return false;
            for(int l=5;l<=13;l++){
                int w=1<<(13-l),s=2*w;
                b=new Box(x/s*w,y/s*w,z/s*w,l);
                if(leaves.ContainsKey(b))return true;
            }
            throw new InvalidOperationException("Reference coverage gap");
        }
        static void Balance(HashSet<Box> split,Dictionary<Box,int> leaves)
        {
            for(int round=0;round<9;round++){
                var refine=new HashSet<Box>();
                foreach(var item in leaves){
                    Box a=item.Key;if(a.l<7)continue;int w=a.W;
                    for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++){
                        if(dx==0 && dy==0 && dz==0)continue;
                        Box b;
                        if(Locate(leaves,Probe(a.x,w,dx),Probe(a.y,w,dy),Probe(a.z,w,dz),out b) && b.l+1<a.l)refine.Add(b);
                    }
                }
                if(refine.Count==0)return;
                // Mutate only after the discovery pass.
                foreach(Box b in refine){leaves.Remove(b);split.Add(b);for(int c=0;c<8;c++)leaves.Add(b.Child(c),-1);}
            }
            throw new InvalidOperationException("Reference balance failed to converge");
        }
        static int Probe(int lo,int w,int dir){return dir<0?2*lo-1:dir>0?2*(lo+w)+1:2*lo+w;}
        static Box From(StageCNode n){return new Box((int)n.X,(int)n.Y,(int)n.Z,(int)n.Level);}
        static ulong Pair(int a,int b){return ((ulong)(uint)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);}
        static string Hash(StageCNode[] nodes,uint[] stats,StageCContact[] contacts)
        {
            using(var h=SHA256.Create())using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){
                foreach(var n in nodes){w.Write(n.X);w.Write(n.Y);w.Write(n.Z);w.Write(n.Level);w.Write(n.Child);w.Write(n.Parent);}
                foreach(uint v in stats)w.Write(v);
                foreach(var c in contacts){w.Write(c.First);w.Write(c.Second);w.Write(c.FixedAxes);w.Write(c.OwnerIndex);}
                w.Flush();return BitConverter.ToString(h.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        // Independent geometric balance check. Probe from the finer box only when a
        // boundary plane can meet a box at least four times wider.
        static void ValidateLargeBalance(StageCNode[] nodes)
        {
            for(int i=0;i<nodes.Length;i++){
                var a=nodes[i];if(a.Child!=uint.MaxValue || a.Level<7)continue;
                int w=1<<(13-(int)a.Level),x=(int)a.X,y=(int)a.Y,z=(int)a.Z;
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++){
                    if(dx==0 && dy==0 && dz==0)continue;
                    int span=4*w;
                    if((dx!=0 && (x+(dx>0?w:0))%span!=0) ||
                       (dy!=0 && (y+(dy>0?w:0))%span!=0) ||
                       (dz!=0 && (z+(dz>0?w:0))%span!=0))continue;
                    int qx=Probe(x,w,dx),qy=Probe(y,w,dy),qz=Probe(z,w,dz);
                    if(qx<0 || qy<0 || qz<0 || qx>=4096 || qy>=4096 || qz>=4096)continue;
                    int j=(qx/512)*64+(qy/512)*8+qz/512;
                    for(int depth=0;depth<=8;depth++){
                        if(j<0 || j>=nodes.Length)throw new InvalidOperationException("Balance reference range");
                        var b=nodes[j];
                        if(b.Child==uint.MaxValue){
                            result.balanceProbes++;
                            if(b.Level+1<a.Level)throw new InvalidOperationException("Target 2:1 imbalance");
                            break;
                        }
                        int bw=1<<(13-(int)b.Level);
                        int oct=(qx>=2*b.X+bw?1:0)|(qy>=2*b.Y+bw?2:0)|(qz>=2*b.Z+bw?4:0);
                        j=checked((int)b.Child+oct);
                        if(depth==8)throw new InvalidOperationException("Balance reference depth");
                    }
                }
            }
        }
        static HashSet<Box> Validate(StageCNode[] nodes,Vector3 p,PlayerLodPolicy policy,
            HashSet<Box> old,uint[] stats,uint[] indices,StageCContact[] contacts)
        {
            IndependentHierarchyValidator.Validate(nodes);
            var split=new HashSet<Box>();var leaves=new Dictionary<Box,int>();
            for(int i=0;i<512;i++)Select(new Box((i/64)*256,((i/8)%8)*256,(i%8)*256,5),p,policy,old,split,leaves);
            Balance(split,leaves);
            var actual=new HashSet<Box>();var actualLeaves=new Dictionary<Box,int>();var counts=new uint[9];
            foreach(var n in nodes){Box b=From(n);if(n.Child==uint.MaxValue){actualLeaves.Add(b,actualLeaves.Count);counts[b.l-5]++;}else actual.Add(b);}
            Check(actual.SetEquals(split),"GPU split set differs from independent policy and balance");
            Check(actualLeaves.Count==leaves.Count,"Leaf count");
            foreach(var b in actualLeaves.Keys)Check(leaves.ContainsKey(b),"Unexpected leaf");
            for(int i=0;i<9;i++)Check(stats[i]==counts[i],"LOD count");
            uint added=0,removed=0;foreach(var b in actual)if(!old.Contains(b))added++;
            foreach(var b in old)if(!actual.Contains(b))removed++;
            Check(stats[12]==added && stats[13]==removed && stats[14]==nodes.Length && stats[15]==0,"Change accounting");
            Check(indices.Length==actualLeaves.Count,"Compacted leaf count");
            int previous=-1;foreach(uint i in indices){Check(i<nodes.Length && i>previous && nodes[i].Child==uint.MaxValue,"Leaf index");previous=(int)i;}
            var byIndex=new Dictionary<Box,int>();for(int i=0;i<nodes.Length;i++)if(nodes[i].Child==uint.MaxValue)byIndex.Add(From(nodes[i]),i);
            var expected=new HashSet<ulong>();
            foreach(var item in byIndex){Box a=item.Key;int w=a.W;
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++){
                    if(dx==0 && dy==0 && dz==0)continue;Box b;
                    if(!Locate(byIndex,Probe(a.x,w,dx),Probe(a.y,w,dy),Probe(a.z,w,dz),out b) || a.Equals(b))continue;
                    Check(Math.Abs(a.l-b.l)<=1,"Unbalanced leaf pair");expected.Add(Pair(item.Value,byIndex[b]));
                }
            }
            Check(expected.Count==contacts.Length,"Neighbor count");
            foreach(var c in contacts){Check(c.First<nodes.Length && c.Second<nodes.Length && expected.Remove(Pair((int)c.First,(int)c.Second)),"Duplicate or missing neighbor");}
            Check(expected.Count==0,"Missing neighbor");return actual;
        }
        static List<Vector3> Path()
        {
            var p=new List<Vector3>();
            foreach(float x in new[]{2f,2.9f,2.9f,6f,2f,2.9f,6f})p.Add(new Vector3(x,.5f,.5f));
            for(int i=0;i<8;i++){double a=i*Math.PI/4;p.Add(new Vector3((float)(500*Math.Cos(a)),0,(float)(500*Math.Sin(a))));}
            p.AddRange(new[]{new Vector3(0,500,0),new Vector3(0,-500,0),new Vector3(-384.1f,0,0),
                new Vector3(-383.9f,0,0),new Vector3(0,0,0),new Vector3(250,0,0),new Vector3(520,0,0),
                new Vector3(511.5f,511.5f,511.5f),new Vector3(2,.5f,.5f)});
            return p;
        }
        static string Sequence(ComputeShader h,ComputeShader n,ComputeShader s,ComputeShader l,bool reverse,bool record)
        {
            var policy=new PlayerLodPolicy(new float[]{200,100,50,24,12,6,3,1.5f},2);
            var old=new HashSet<Box>();var hashes=new List<string>();var path=Path();
            using(var tree=new StageCHierarchyGpu(h,262144))using(var neighbors=new StageCNeighborsGpu(n,tree,262144))
            using(var stats=new StageCStatsGpu(s,tree))using(var lod=new StageC4PlayerLod(l,tree,neighbors,stats,262144)){
                result.allocatedBytes=Math.Max(result.allocatedBytes,tree.AllocatedBytes+lod.AllocatedBytes);
                foreach(Vector3 p in path){
                    lod.Update(p,policy,reverse,forceRebuild:true);var nodes=tree.ReadNodes();var st=stats.Read();var indices=lod.ReadLeafIndices();
                    neighbors.Build(reverse);var contacts=neighbors.ReadContacts();
                    old=Validate(nodes,p,policy,old,st,indices,contacts);
                    string hash=Hash(nodes,st,contacts);hashes.Add(hash);
                    if(record){result.frames++;result.peakNodes=Math.Max(result.peakNodes,nodes.Length);
                        result.peakLeaves=Math.Max(result.peakLeaves,indices.Length);result.peakContacts=Math.Max(result.peakContacts,contacts.Length);
                        uint rounds=0;foreach(uint v in tree.ReadBalanceStats())if(v!=0)rounds++;
                        result.balanceRounds=Math.Max(result.balanceRounds,(int)rounds);
                        result.samples.Add(new Frame{x=p.x,y=p.y,z=p.z,leaves=new[]{st[0],st[1],st[2],st[3],st[4],st[5],st[6],st[7],st[8]},
                            refined=st[12],coarsened=st[13],contacts=(uint)contacts.Length,hash=hash});}
                }
            }
            return string.Join("|",hashes);
        }
        static void Execute(bool target,Vector3 targetPosition)
        {
            result=new Result{target=target,device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString()};
            var timer=System.Diagnostics.Stopwatch.StartNew();
            try{
                const string dir="Assets/VoxelPlanetStage17/PhaseC/Resources/";
                var h=AssetDatabase.LoadAssetAtPath<ComputeShader>(dir+"StageCHierarchy.compute");
                var n=AssetDatabase.LoadAssetAtPath<ComputeShader>(dir+"StageCNeighbors.compute");
                var s=AssetDatabase.LoadAssetAtPath<ComputeShader>(dir+"StageCStats.compute");
                var l=AssetDatabase.LoadAssetAtPath<ComputeShader>(dir+"StageC4Leaves.compute");
                Check(h!=null && n!=null && s!=null && l!=null,"Missing shaders");
                for(int level=5;level<=13;level++)Check(PlayerLodPolicy.CellMetres(level)==128.0/Math.Pow(2,level-5),"Lattice scale");
                Check(PlayerLodPolicy.LatticeToWorld(0)==-512 && PlayerLodPolicy.LatticeToWorld(2048)==512,"World bounds");
                string text;
                if(!target){text=Sequence(h,n,s,l,false,true);Check(text==Sequence(h,n,s,l,true,false),"Reverse dispatch history");
                    bool added=false,removed=false;foreach(var f in result.samples){added|=f.refined>0;removed|=f.coarsened>0;}
                    Check(added && removed,"Movement must refine and coarsen");
                    using(var tree=new StageCHierarchyGpu(h,65536))using(var neighbors=new StageCNeighborsGpu(n,tree,1))
                    using(var stats=new StageCStatsGpu(s,tree))using(var lod=new StageC4PlayerLod(l,tree,neighbors,stats,65536)){
                        var policy=new PlayerLodPolicy(new float[]{200,100,50,24,12,6,3,1.5f},2);
                        lod.Update(Vector3.zero,policy);lod.Update(Vector3.zero,policy);Check(!lod.LastUpdateScheduled,"Stationary scheduling");
                        var st=stats.Read();Check(st[12]==0 && st[13]==0,"Stationary changes");result.skipped++;
                        lod.Update(Vector3.zero,policy,forceRebuild:true);Check(lod.LastUpdateScheduled,"Forced stationary rebuild");
                        st=stats.Read();Check(st[12]==0 && st[13]==0,"Stationary rebuild instability");
                    }
                    using(var tree=new StageCHierarchyGpu(h,65536))using(var neighbors=new StageCNeighborsGpu(n,tree,1))
                    using(var lod=new StageC4PlayerLod(l,tree,neighbors,null,1)){
                        lod.Update(Vector3.zero,new PlayerLodPolicy(new float[]{200,100,50,24,12,6,3,1.5f},2));
                        Check(tree.ReadState()[1]!=0,"Leaf capacity flag");Reject(()=>lod.ReadLeafIndices(),"Partial leaves exported");
                        Reject(()=>tree.ReadNodes(),"Partial tree exported");
                    }
                }else{
                    const int cap=65535*256;
                    var policy=PlayerLodPolicy.Default();
                    using(var tree=new StageCHierarchyGpu(h,cap))using(var neighbors=new StageCNeighborsGpu(n,tree,1))
                    using(var stats=new StageCStatsGpu(s,tree))using(var lod=new StageC4PlayerLod(l,tree,neighbors,stats,cap)){
                        var update=System.Diagnostics.Stopwatch.StartNew();
                        lod.Update(targetPosition,policy);var state=tree.ReadState();update.Stop();result.updateWallMilliseconds=update.Elapsed.TotalMilliseconds;
                        Check(state[1]==0 && state[5]==1,"50 m target rejected, error="+state[1]);
                        var st=stats.Read();Check(st[8]>0 && st[15]==0,"50 m L13 coverage");
                        var nodes=tree.ReadNodes();IndependentHierarchyValidator.Validate(nodes);
                        foreach(var node in nodes)if(node.Child==uint.MaxValue && node.Level<13)
                            Check(Distance(From(node),targetPosition)>policy.RadiusForLevel((int)node.Level+1),"Target band coverage");
                        ValidateLargeBalance(nodes);
                        Check(lod.ReadLeafIndices().Length==nodes.Length-(nodes.Length-512)/8,"Target leaf count");
                        result.peakNodes=nodes.Length;result.peakLeaves=(int)(nodes.Length-(nodes.Length-512)/8);
                        result.allocatedBytes=tree.AllocatedBytes+lod.AllocatedBytes+8L*cap+4L*((cap+255)/256)+16+64;
                        result.samples.Add(new Frame{x=targetPosition.x,y=targetPosition.y,z=targetPosition.z,
                            leaves=new[]{st[0],st[1],st[2],st[3],st[4],st[5],st[6],st[7],st[8]},refined=st[12],coarsened=st[13]});
                        result.frames=1;text=Hash(nodes,st,new StageCContact[0]);
                    }
                }
                using(var sha=SHA256.Create())result.digest=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
                result.passed=true;
            }catch(Exception e){result.error=e.ToString();}
            timer.Stop();result.wallMilliseconds=timer.Elapsed.TotalMilliseconds;
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_C4_MOVEMENT "+JsonUtility.ToJson(result));EditorApplication.Exit(result.passed?0:2);
        }
        public static void Run(){Execute(false,Vector3.zero);}
        public static void RunTarget(){Execute(true,new Vector3(500,0,0));}
        public static void RunTargetInterior(){Execute(true,Vector3.zero);}
        public static void RunTargetDiagonal(){Execute(true,new Vector3(288.675f,288.675f,288.675f));}
    }
}
