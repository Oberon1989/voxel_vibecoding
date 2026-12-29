using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageC3RecoveryTests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device,api,error;
            public int cases,assertions,expectedRejections;
            public long peakNodes,peakChildReferences,peakAllocatedBytes;
            public string hierarchyHash,childRangeHash,balanceHash;
        }
        static Result result;
        static void Check(bool ok,string why) { result.assertions++; if(!ok)throw new InvalidOperationException(why); }
        static void Reject(Action action,string why) {
            bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}
            Check(rejected,why);result.expectedRejections++;
        }
        static string Hash(Action<BinaryWriter> write)
        {
            using(var h=SHA256.Create())using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)) {
                write(w);w.Flush();return BitConverter.ToString(h.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        static uint[] Audit(ComputeShader shader,StageCHierarchyGpu tree)
        {
            int cap=tree.Capacity,groups=(cap+255)/256;
            using(var claims=new ComputeBuffer(cap,4))using(var audit=new ComputeBuffer(8,4)) {
                int reset=shader.FindKernel("AuditReset"),clear=shader.FindKernel("AuditClear");
                int children=shader.FindKernel("AuditChildren"),finish=shader.FindKernel("AuditClaims");
                shader.SetInt("_Capacity",cap);
                shader.SetBuffer(reset,"_TreeState",tree.State);shader.SetBuffer(reset,"_Audit",audit);
                shader.SetBuffer(clear,"_Claims",claims);
                shader.SetBuffer(children,"_NodesRead",tree.Nodes);shader.SetBuffer(children,"_TreeState",tree.State);
                shader.SetBuffer(children,"_Claims",claims);shader.SetBuffer(children,"_Audit",audit);
                shader.SetBuffer(finish,"_TreeState",tree.State);shader.SetBuffer(finish,"_Claims",claims);
                shader.SetBuffer(finish,"_Audit",audit);
                shader.Dispatch(reset,1,1,1);shader.Dispatch(clear,groups,1,1);
                shader.Dispatch(children,groups,1,1);shader.Dispatch(finish,groups,1,1);
                var data=new uint[8];audit.GetData(data);return data;
            }
        }
        static StageCNode[] Inspect(ComputeShader audit,StageCHierarchyGpu tree,int expectedNodes,int expectedLeaves)
        {
            var nodes=tree.ReadNodes();var s=IndependentHierarchyValidator.Validate(nodes);
            Check(s.nodes==expectedNodes && s.leaves==expectedLeaves,"Hierarchy count");
            var a=Audit(audit,tree);
            Check(a[0]==0 && a[1]==nodes.Length && a[2]==nodes.Length-512 &&
                  a[3]+a[4]==nodes.Length && a[4]==s.leaves,"GPU child audit");
            result.peakNodes=Math.Max(result.peakNodes,nodes.Length);
            result.peakChildReferences=Math.Max(result.peakChildReferences,a[2]);
            result.peakAllocatedBytes=Math.Max(result.peakAllocatedBytes,tree.AllocatedBytes+4L*tree.Capacity+32);
            result.cases++;return nodes;
        }
        static void Mutate(ComputeShader audit,StageCHierarchyGpu tree,StageCNode[] original)
        {
            var parents=new List<int>();
            for(int i=0;i<original.Length;i++)if(original[i].Child!=uint.MaxValue)parents.Add(i);
            Check(parents.Count>=2,"Need multiple parents");
            int p=parents[0],q=parents[1],child=(int)original[p].Child;
            for(int mutation=0;mutation<9;mutation++) {
                var bad=(StageCNode[])original.Clone();
                switch(mutation) {
                    case 0: bad[p].Child=uint.MaxValue-1;break;
                    case 1: bad[p].Child=(uint)bad.Length-7;break;
                    case 2: bad[p].Child=511;break;
                    case 3: bad[q].Child=bad[p].Child;break;
                    case 4: bad[p].Child=uint.MaxValue;break;
                    case 5: bad[child].Parent=uint.MaxValue;break;
                    case 6: bad[child].Level=5;break;
                    case 7: bad[child].X++;break;
                    case 8: bad[bad.Length-1].Parent=uint.MaxValue;break;
                }
                tree.Nodes.SetData(bad,0,0,bad.Length);
                Check(Audit(audit,tree)[0]!=0,"GPU mutation not rejected "+mutation);
                Reject(()=>IndependentHierarchyValidator.Validate(bad),"CPU mutation not rejected "+mutation);
            }
            tree.Nodes.SetData(original,0,0,original.Length);
            Check(Audit(audit,tree)[0]==0,"Restored diagnostic copy");
        }
        static void EmitGuard(ComputeShader shader)
        {
            const int cap=520;
            using(var nodes=new ComputeBuffer(cap,32))using(var state=new ComputeBuffer(8,4))
            using(var marks=new ComputeBuffer(cap,4))using(var offsets=new ComputeBuffer(cap,4))
            using(var groups=new ComputeBuffer(3,4)) {
                int emit=shader.FindKernel("Emit");shader.SetInt("_Capacity",cap);shader.SetInt("_GroupCount",3);
                shader.SetInt("_Balancing",0);shader.SetInt("_Reverse",0);
                shader.SetBuffer(emit,"_Nodes",nodes);shader.SetBuffer(emit,"_State",state);
                shader.SetBuffer(emit,"_Marks",marks);shader.SetBuffer(emit,"_Offsets",offsets);shader.SetBuffer(emit,"_Groups",groups);
                for(int test=0;test<6;test++) {
                    var data=new StageCNode[cap];
                    for(int i=0;i<cap;i++){data[i].X=uint.MaxValue;data[i].Child=uint.MaxValue;}
                    data[0].X=0;data[0].Y=0;data[0].Z=0;data[0].Level=5;
                    if(test==3)data[0].Level=13;
                    if(test==4)data[0].Child=512;
                    var st=new uint[8];st[0]=520;st[2]=1;st[3]=512;
                    if(test==2)st[0]=519;
                    if(test==5)st[2]=0;
                    var m=new uint[cap];m[0]=1;
                    var o=new uint[cap];var g=new uint[3];
                    if(test==0)o[0]=uint.MaxValue;
                    if(test==1)g[0]=uint.MaxValue;
                    nodes.SetData(data);state.SetData(st);marks.SetData(m);offsets.SetData(o);groups.SetData(g);
                    shader.Dispatch(emit,3,1,1);state.GetData(st);nodes.GetData(data);
                    Check((st[1]&4)!=0,"Emit guard "+test);
                    Check(data[512].X==uint.MaxValue && data[519].X==uint.MaxValue,"Invalid child write "+test);
                    result.expectedRejections++;result.cases++;
                }
            }
        }
        static void ReserveGuard(ComputeShader shader)
        {
            using(var state=new ComputeBuffer(8,4)) {
                int kernel=shader.FindKernel("Reserve");shader.SetInt("_Capacity",520);
                shader.SetBuffer(kernel,"_State",state);
                for(int test=0;test<4;test++) {
                    var data=new uint[8];data[0]=512;data[2]=1;data[3]=512;
                    if(test==1)data[3]=511;
                    if(test==2)data[2]=uint.MaxValue;
                    if(test==3)data[0]=521;
                    state.SetData(data);shader.Dispatch(kernel,1,1,1);state.GetData(data);
                    if(test==0)Check(data[0]==520 && data[1]==0,"Exact reserve");
                    else {
                        Check(data[1]==(test==2?1u:4u),"Invalid reserve "+test);
                        Check(data[0]==(test==3?521u:512u),"Rejected reserve changed count");
                        result.expectedRejections++;
                    }
                    result.cases++;
                }
            }
        }
        public static void Run()
        {
            result=new Result {device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString()};
            try {
                var h=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                var n=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCNeighbors.compute");
                var a=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageC3ChildAudit.compute");
                Check(h!=null && n!=null && a!=null,"Missing shaders");
                using(var tree=new StageCHierarchyGpu(h,37376)) {
                    tree.BuildUniform(7);Inspect(a,tree,37376,32768);
                }
                using(var tree=new StageCHierarchyGpu(h,37375)) {
                    tree.BuildUniform(7);Check(tree.ReadState()[1]==1,"Near-capacity flag");
                    Reject(()=>tree.ReadNodes(),"Near-capacity export");Check(Audit(a,tree)[0]==32,"Invalid state audit");
                }
                using(var tree=new StageCHierarchyGpu(h,65536))
                using(var neighbors=new StageCNeighborsGpu(n,tree,1)) {
                    tree.BuildUniform(5);Inspect(a,tree,512,512);
                    tree.BuildUniform(6);Inspect(a,tree,4608,4096);
                    tree.BuildPath(13,2047,2047,2047);Inspect(a,tree,576,568);
                    string[] hashes=new string[2];
                    for(int order=0;order<2;order++) {
                        tree.BuildPath(13,256,256,256,order!=0);neighbors.Balance(order!=0);
                        var nodes=tree.ReadNodes();var summary=IndependentHierarchyValidator.Validate(nodes);
                        var balance=IndependentBalanceValidator.Validate(nodes);var rounds=tree.ReadBalanceStats();
                        Check(balance.Violations==0,"Balance violation");
                        Inspect(a,tree,summary.nodes,summary.leaves);
                        hashes[order]=Hash(w=>{foreach(var x in nodes) {
                            w.Write(x.X);w.Write(x.Y);w.Write(x.Z);w.Write(x.Level);w.Write(x.Child);w.Write(x.Parent);
                            w.Write(x.Flags);w.Write(x.Reserved);
                        }});
                        string children=Hash(w=>{for(int i=0;i<nodes.Length;i++){
                            w.Write((uint)i);w.Write(nodes[i].Child);w.Write(nodes[i].Parent);w.Write(nodes[i].Level);
                        }});
                        string balanced=Hash(w=>{foreach(uint r in rounds)w.Write(r);
                            w.Write(balance.faceViolations);w.Write(balance.edgeViolations);w.Write(balance.cornerViolations);});
                        if(order==0) {result.hierarchyHash=hashes[order];result.childRangeHash=children;result.balanceHash=balanced;
                            bool inverted=false;uint last=0;
                            foreach(var x in nodes)if(x.Child!=uint.MaxValue) {
                                if(last>x.Child)inverted=true;last=x.Child;
                            }
                            Check(inverted,"Nonconsecutive parent allocations not exercised");
                            Mutate(a,tree,nodes);}
                        else Check(children==result.childRangeHash && balanced==result.balanceHash,"Range/balance order");
                    }
                    Check(hashes[0]==hashes[1],"Hierarchy order");
                }
                using(var tree=new StageCHierarchyGpu(h,600))
                using(var neighbors=new StageCNeighborsGpu(n,tree,1)) {
                    tree.BuildPath(7,256,256,256);neighbors.Balance();
                    var nodes=tree.ReadNodes();IndependentHierarchyValidator.Validate(nodes);
                    Check(IndependentBalanceValidator.Validate(nodes).Violations==0 && Audit(a,tree)[0]==0,"One-level balance");
                    tree.BuildPath(13,256,256,256);neighbors.Balance();
                    Check(tree.ReadState()[1]==1,"Balance capacity flag");Reject(()=>tree.ReadNodes(),"Partial export");
                }
                EmitGuard(h);ReserveGuard(h);result.passed=true;
            } catch(Exception e) {result.error=e.ToString();}
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_C3_RECOVERY "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
