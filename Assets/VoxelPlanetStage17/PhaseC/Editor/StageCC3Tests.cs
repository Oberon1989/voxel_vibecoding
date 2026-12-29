using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageCC3Tests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device,api,error;
            public int cases,assertions,expectedRejections;
            public long initialFaceViolations,initialEdgeViolations,initialCornerViolations;
            public uint[] splitRounds;
            public string[] digests;
        }
        static Result result;
        static void Check(bool ok,string why) { result.assertions++; if(!ok)throw new Exception(why); }
        static string Hash(StageCNode[] nodes)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))using(var h=SHA256.Create()) {
                foreach(var n in nodes) {
                    w.Write(n.X);w.Write(n.Y);w.Write(n.Z);w.Write(n.Level);w.Write(n.Child);w.Write(n.Parent);
                    w.Write(n.Flags);w.Write(n.Reserved);
                }
                w.Flush();return BitConverter.ToString(h.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        static string RunPath(StageCHierarchyGpu tree,StageCNeighborsGpu neighbors,int x,int y,int z,bool reverse)
        {
            tree.BuildPath(13,x,y,z,reverse);
            var before=tree.ReadNodes(); IndependentHierarchyValidator.Validate(before);
            var initial=IndependentBalanceValidator.Validate(before);
            Check(initial.Violations>0 && initial.maxLevelGap>1,"Unbalanced input missing");
            if(x==256 && y==256 && z==256) {
                result.initialFaceViolations=initial.faceViolations;
                result.initialEdgeViolations=initial.edgeViolations;
                result.initialCornerViolations=initial.cornerViolations;
                Check(initial.faceViolations>0 && initial.edgeViolations>0 && initial.cornerViolations>0,"Adjacency classes");
            }
            neighbors.Balance(reverse);
            var after=tree.ReadNodes(); IndependentHierarchyValidator.Validate(after);
            var balanced=IndependentBalanceValidator.Validate(after);
            Check(balanced.Violations==0,"Unresolved 2:1 violations");
            Check(after.Length>before.Length,"No coarse refinement");
            var rounds=tree.ReadBalanceStats(); uint sum=0; int active=0;
            foreach(uint n in rounds){sum+=n;if(n>0)active++;}
            Check(sum*8==after.Length-before.Length && active>1,"Cascade or split accounting");
            if(x==256 && y==256 && z==256)result.splitRounds=rounds;
            result.cases++;return Hash(after);
        }
        public static void Run()
        {
            result=new Result { device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString() };
            var hashes=new List<string>();
            try {
                var hierarchy=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCNeighbors.compute");
                Check(hierarchy!=null && shader!=null,"Missing shaders");
                using(var tree=new StageCHierarchyGpu(hierarchy,65536))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,30000)) {
                    hashes.Add(RunPath(tree,neighbors,256,256,256,false));
                    Check(hashes[0]==RunPath(tree,neighbors,256,256,256,true),"Reverse cascade");
                    hashes.Add(RunPath(tree,neighbors,1023,1024,1025,false));
                    Check(hashes[1]==RunPath(tree,neighbors,1023,1024,1025,true),"Reverse deep path");
                    tree.BuildUniform(5); neighbors.Balance();
                    var n=tree.ReadNodes(); IndependentHierarchyValidator.Validate(n);
                    Check(n.Length==512 && IndependentBalanceValidator.Validate(n).Violations==0,"Balanced no-op");
                    result.cases++;
                }
                using(var tree=new StageCHierarchyGpu(hierarchy,600))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,10000)) {
                    tree.BuildPath(13,256,256,256); neighbors.Balance();
                    Check(tree.ReadState()[1]==1,"Expected balance capacity error");
                    bool rejected=false;try{tree.ReadNodes();}catch(InvalidOperationException){rejected=true;}
                    Check(rejected,"Partial balanced hierarchy exported");result.expectedRejections++;result.cases++;
                }
                result.passed=true;
            } catch(Exception e) { result.error=e.ToString(); }
            result.digests=hashes.ToArray();
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_PHASEC_C3 "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
