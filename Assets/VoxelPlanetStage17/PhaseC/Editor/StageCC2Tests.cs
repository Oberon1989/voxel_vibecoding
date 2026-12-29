using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageCC2Tests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device,api,error;
            public int cases,assertions,expectedRejections,faceContacts,edgeContacts,cornerContacts;
            public string[] digests;
        }
        static Result result;
        static void Check(bool ok,string why) { result.assertions++; if(!ok)throw new Exception(why); }
        static void Reject(Action f,string why) {
            bool rejected=false;
            try { f(); } catch(InvalidOperationException) { rejected=true; }
            Check(rejected,why); result.expectedRejections++;
        }
        static string Hash(StageCContact[] contacts)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))using(var h=SHA256.Create()) {
                foreach(var c in contacts) {
                    w.Write(c.First);w.Write(c.Second);w.Write(c.FixedAxes);w.Write(c.OwnerIndex);
                    w.Write(c.Feature.Serialize());w.Write(c.Owner.Serialize());
                }
                w.Flush(); return BitConverter.ToString(h.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        static string Inspect(StageCHierarchyGpu tree,StageCNeighborsGpu neighbors,bool reverse)
        {
            neighbors.Build(reverse);
            var nodes=tree.ReadNodes(); IndependentHierarchyValidator.Validate(nodes);
            var pairs=neighbors.ReadContacts();
            int count=IndependentNeighborValidator.Validate(nodes,pairs);
            Check(count>0,"Empty contacts");
            foreach(var p in pairs) {
                if(p.FixedAxes==1)result.faceContacts++;
                else if(p.FixedAxes==2)result.edgeContacts++;
                else if(p.FixedAxes==3)result.cornerContacts++;
            }
            result.cases++; return Hash(pairs);
        }
        public static void Run()
        {
            result=new Result { device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString() };
            var hashes=new List<string>();
            try {
                var hierarchy=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCNeighbors.compute");
                Check(hierarchy!=null && shader!=null && Marshal.SizeOf<StageCContact>()==80,"Shader or layout");
                using(var tree=new StageCHierarchyGpu(hierarchy,65536))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,30000)) {
                    tree.BuildUniform(5); hashes.Add(Inspect(tree,neighbors,false));
                    Check(hashes[0]==Inspect(tree,neighbors,true),"Reverse L5");
                    tree.BuildPath(13,256,256,256); hashes.Add(Inspect(tree,neighbors,false));
                    Check(hashes[1]==Inspect(tree,neighbors,true),"Reverse corner path");
                    tree.BuildPath(13,1023,1024,1025); hashes.Add(Inspect(tree,neighbors,false));
                    Check(hashes[2]==Inspect(tree,neighbors,true),"Reverse deep path");
                    var nodes=tree.ReadNodes(); var pairs=neighbors.ReadContacts();
                    var wrong=(StageCContact[])pairs.Clone(); wrong[0].First=uint.MaxValue;
                    Reject(()=>IndependentNeighborValidator.Validate(nodes,wrong),"Invalid reference");
                    wrong=(StageCContact[])pairs.Clone(); wrong[0].Owner=default(VoxelPlanetStage17.PhaseB.CanonicalKey);
                    Reject(()=>IndependentNeighborValidator.Validate(nodes,wrong),"Invalid owner");
                    var missing=new StageCContact[pairs.Length-1]; Array.Copy(pairs,missing,missing.Length);
                    Reject(()=>IndependentNeighborValidator.Validate(nodes,missing),"Missing pair");
                    wrong=(StageCContact[])pairs.Clone(); wrong[1]=wrong[0];
                    Reject(()=>IndependentNeighborValidator.Validate(nodes,wrong),"Duplicate pair");
                }
                using(var tree=new StageCHierarchyGpu(hierarchy,512))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,1)) {
                    tree.BuildUniform(5); neighbors.Build();
                    Check(neighbors.ReadState()[1]==1,"Capacity flag");
                    Reject(()=>neighbors.ReadContacts(),"Partial contacts exported");
                }
                using(var tree=new StageCHierarchyGpu(hierarchy,519))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,10000)) {
                    tree.BuildPath(6,0,0,0); neighbors.Build();
                    Check(neighbors.ReadState()[1]==2,"Invalid tree flag");
                    Reject(()=>neighbors.ReadContacts(),"Rejected tree exported");
                }
                using(var tree=new StageCHierarchyGpu(hierarchy,512))
                using(var neighbors=new StageCNeighborsGpu(shader,tree,10000)) {
                    tree.BuildUniform(5); var n=tree.ReadNodes()[0]; n.Child=uint.MaxValue-1;
                    tree.Nodes.SetData(new[]{n},0,0,1); neighbors.Build();
                    Check(neighbors.ReadState()[1]==2,"Corrupt child flag");
                    Reject(()=>neighbors.ReadContacts(),"Corrupt tree exported");
                }
                Check(result.faceContacts>0 && result.edgeContacts>0 && result.cornerContacts>0,"Missing adjacency class");
                result.passed=true;
            } catch(Exception e) { result.error=e.ToString(); }
            result.digests=hashes.ToArray();
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_PHASEC_C2 "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
