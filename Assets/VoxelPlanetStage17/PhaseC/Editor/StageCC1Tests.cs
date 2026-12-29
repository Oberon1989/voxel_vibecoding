using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.IO;
using UnityEditor;
using UnityEngine;
using VoxelPlanetStage17.PhaseB;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageCC1Tests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device, api, error;
            public int cases, assertions, expectedRejections, keyComparisons;
            public string[] hierarchyDigests;
        }
        [StructLayout(LayoutKind.Sequential)] struct Words4 { public uint X,Y,Z,W; }
        static Result result;
        static void Check(bool ok,string why) { result.assertions++; if(!ok)throw new Exception(why); }
        static string Hash(StageCNode[] nodes)
        {
            using(var stream=new MemoryStream()) using(var writer=new BinaryWriter(stream))
            using(var sha=SHA256.Create()) {
                foreach(var n in nodes) {
                    writer.Write(n.X); writer.Write(n.Y); writer.Write(n.Z); writer.Write(n.Level);
                    writer.Write(n.Child); writer.Write(n.Parent); writer.Write(n.Flags); writer.Write(n.Reserved);
                }
                writer.Flush(); return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        static string Inspect(StageCHierarchyGpu gpu,int expectedNodes,int expectedLeaves)
        {
            var nodes=gpu.ReadNodes();
            var s=IndependentHierarchyValidator.Validate(nodes);
            Check(s.nodes==expectedNodes && s.leaves==expectedLeaves,"Unexpected hierarchy counts");
            result.cases++; return Hash(nodes);
        }
        static void Rejected(StageCHierarchyGpu gpu)
        {
            Check(gpu.ReadState()[1]==1,"Expected capacity rejection");
            bool rejected=false;
            try { gpu.ReadNodes(); } catch(InvalidOperationException) { rejected=true; }
            Check(rejected,"Partial hierarchy was exported"); result.expectedRejections++; result.cases++;
        }
        static uint IndependentHash(CanonicalKey k)
        {
            uint[] words={k.Kind,k.X,k.Y,k.Z,k.A,k.Span,k.Ordinal,k.Reserved};
            uint h=2166136261u;
            unchecked { foreach(uint word in words)for(int j=0;j<4;j++)h=(h^(byte)(word>>(8*j)))*16777619u; }
            return h;
        }
        static bool Less(CanonicalKey a,CanonicalKey b)
        {
            uint[] x={a.Kind,a.X,a.Y,a.Z,a.A,a.Span,a.Ordinal,a.Reserved};
            uint[] y={b.Kind,b.X,b.Y,b.Z,b.A,b.Span,b.Ordinal,b.Reserved};
            for(int i=0;i<8;i++)if(x[i]!=y[i])return x[i]<y[i];
            return false;
        }
        static void Keys(ComputeShader shader)
        {
            var keys=new List<CanonicalKey>();
            for(uint l=5;l<=13;l++) {
                keys.Add(Identity.Node(0,0,0,l));
                uint w=1u<<(13-(int)l);
                keys.Add(Identity.Node(2048-w,2048-w,2048-w,l));
            }
            keys.Add(Identity.Vertex(2048,0,64));
            keys.Add(Identity.Face(0,0,0,2,256,true));
            keys.Add(Identity.Edge(0,0,0,1,1,true));
            keys.Add(Identity.Patch(Identity.Leaf(Identity.Node(0,0,0,13)),4096));
            var input=keys.ToArray(); var output=new Words4[input.Length];
            using(var a=new ComputeBuffer(input.Length,32)) using(var b=new ComputeBuffer(input.Length,16)) {
                a.SetData(input); int k=shader.FindKernel("IdentityProbe");
                shader.SetInt("_KeyCount",input.Length); shader.SetBuffer(k,"_Keys",a); shader.SetBuffer(k,"_KeyResults",b);
                shader.Dispatch(k,(input.Length+63)/64,1,1); b.GetData(output);
            }
            for(int i=0;i<input.Length;i++) {
                var a=input[i]; var b=input[input.Length-1-i];
                uint hash=IndependentHash(a), width=a.Kind==1?1u<<(13-(int)a.A):0;
                Check(output[i].X==hash && unchecked((uint)a.GetHashCode())==hash,"GPU hash");
                Check(output[i].Y==(Less(a,b)||Less(b,a)?0u:1u),"GPU equality");
                Check(output[i].Z==(Less(a,b)?1u:0u) && output[i].W==width,"GPU order or width");
                result.keyComparisons++;
            }
        }
        public static void Run()
        {
            result=new Result { device=SystemInfo.graphicsDeviceName, api=SystemInfo.graphicsDeviceType.ToString() };
            var digests=new List<string>();
            try {
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                if(shader==null)throw new Exception("Hierarchy shader missing");
                Check(Marshal.SizeOf<StageCNode>()==32 && Marshal.SizeOf<CanonicalKey>()==32,"Host layout");
                Keys(shader);
                using(var gpu=new StageCHierarchyGpu(shader,65536)) {
                    gpu.BuildUniform(5); digests.Add(Inspect(gpu,512,512));
                    gpu.BuildUniform(6); digests.Add(Inspect(gpu,4608,4096));
                    gpu.BuildUniform(6,true); Check(digests[1]==Inspect(gpu,4608,4096),"Reverse uniform");
                    gpu.BuildPath(13,2047,1024,0); digests.Add(Inspect(gpu,576,568));
                    gpu.BuildPath(13,2047,1024,0,true); Check(digests[2]==Inspect(gpu,576,568),"Reverse path");
                    gpu.BuildUniform(13); Rejected(gpu);
                }
                using(var gpu=new StageCHierarchyGpu(shader,519)) {
                    gpu.BuildPath(6,0,0,0); Rejected(gpu);
                }
                using(var gpu=new StageCHierarchyGpu(shader,520)) {
                    gpu.BuildPath(6,0,0,0); digests.Add(Inspect(gpu,520,519));
                }
                using(var gpu=new StageCHierarchyGpu(shader,512)) {
                    gpu.BuildUniform(5); Check(digests[0]==Inspect(gpu,512,512),"Minimum capacity");
                }
                result.passed=true;
            } catch(Exception e) { result.error=e.ToString(); }
            result.hierarchyDigests=digests.ToArray();
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_PHASEC_C1 "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
