using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageCC4Tests
    {
        [Serializable] public sealed class Result
        {
            public bool passed,target;
            public string device,api,error;
            public int cases,assertions;
            public long allocatedBytes;
            public double wallMilliseconds;
            public uint[] targetStats;
            public string digest;
        }
        static Result result;
        static void Check(bool ok,string why) { result.assertions++; if(!ok)throw new Exception(why); }
        static string Hash(StageCNode[] nodes)
        {
            using(var h=SHA256.Create())using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)) {
                foreach(var n in nodes) {
                    w.Write(n.X);w.Write(n.Y);w.Write(n.Z);w.Write(n.Level);w.Write(n.Child);w.Write(n.Parent);
                    w.Write(n.Flags);w.Write(n.Reserved);
                }
                w.Flush();return BitConverter.ToString(h.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        static string Sequence(ComputeShader hierarchy,ComputeShader neighbor,ComputeShader statsShader,bool reverse)
        {
            var policy=new PlayerLodPolicy(new float[]{200,100,50,24,12,6,3,1.5f},2);
            var positions=new[]{new Vector3(2,.5f,.5f),new Vector3(2.9f,.5f,.5f),new Vector3(6,.5f,.5f),
                new Vector3(0,500,0),new Vector3(0,-500,0),new Vector3(0,0,500),
                new Vector3(0,0,-500),new Vector3(500,0,0),new Vector3(-500,0,0),
                new Vector3(-384,0,0),new Vector3(-383,0,0),new Vector3(2,.5f,.5f)};
            using(var tree=new StageCHierarchyGpu(hierarchy,262144))
            using(var neighbors=new StageCNeighborsGpu(neighbor,tree,1))
            using(var stats=new StageCStatsGpu(statsShader,tree)) {
                var lod=new StageCAdaptiveLod(tree,neighbors,stats);
                StageCNode[] previous=null; var hashes=new List<string>(); bool retained=false,coarsened=false;
                for(int i=0;i<positions.Length;i++) {
                    lod.Update(positions[i],policy,reverse);
                    var state=tree.ReadState();Check(state[1]==0 && state[5]==1,"Player build rejected");
                    var nodes=tree.ReadNodes();
                    var expected=IndependentPlayerValidator.Validate(nodes,positions[i],policy);
                    var measured=stats.Read();Check(measured[15]==0 && measured[14]==nodes.Length,"Stats state");
                    for(int j=0;j<12;j++)Check(expected[j]==measured[j],"Leaf or sphere count");
                    var changes=IndependentPlayerValidator.Changes(previous??Array.Empty<StageCNode>(),nodes);
                    Check(changes[0]==measured[12] && changes[1]==measured[13],"Change count");
                    coarsened|=measured[13]>0;
                    if(i==0)Check(IndependentPlayerValidator.IsSplit(nodes,1024,1024,1024,12),"Entry");
                    if(i==1)retained=IndependentPlayerValidator.IsSplit(nodes,1024,1024,1024,12);
                    if(i==2)Check(!IndependentPlayerValidator.IsSplit(nodes,1024,1024,1024,12),"Exit");
                    hashes.Add(Hash(nodes)); previous=nodes;result.cases++;
                }
                Check(retained && coarsened,"Hysteresis or coarsening");
                return string.Join("\n",hashes);
            }
        }
        static void RunInternal(bool target)
        {
            result=new Result { target=target,device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString() };
            try {
                var h=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                var n=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCNeighbors.compute");
                var s=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCStats.compute");
                Check(h!=null && n!=null && s!=null,"Missing shaders");
                string text;
                if(!target) {
                    text=Sequence(h,n,s,false);Check(text==Sequence(h,n,s,true),"Reverse movement");
                } else {
                    var policy=PlayerLodPolicy.Default(); var player=new Vector3(500,0,0);
                    using(var tree=new StageCHierarchyGpu(h,16000000))
                    using(var neighbors=new StageCNeighborsGpu(n,tree,1))
                    using(var stats=new StageCStatsGpu(s,tree)) {
                        result.allocatedBytes=tree.AllocatedBytes+12L*tree.Capacity+4L*((tree.Capacity+255)/256)+84;
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        new StageCAdaptiveLod(tree,neighbors,stats).Update(player,policy);
                        var state=tree.ReadState();watch.Stop();result.wallMilliseconds=watch.Elapsed.TotalMilliseconds;
                        Check(state[1]==0 && state[5]==1,"Default 50 m target rejected");
                        var nodes=tree.ReadNodes();var counts=IndependentPlayerValidator.Validate(nodes,player,policy);
                        var measured=stats.Read();
                        for(int j=0;j<12;j++)Check(counts[j]==measured[j],"Target counts");
                        Check(counts[8]>0 && measured[15]==0,"Target L13");result.targetStats=measured;
                        text=Hash(nodes);result.cases++;
                    }
                }
                using(var sha=SHA256.Create())result.digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
                result.passed=true;
            } catch(Exception e) { result.error=e.ToString(); }
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_PHASEC_C4 "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
        public static void Run() { RunInternal(false); }
        public static void RunTarget() { RunInternal(true); }
    }
}
