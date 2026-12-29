using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageC3RecoveryLimitsTests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device,api,error;
            public int cases,maxUniformLevel,maxDispatchGroups;
            public long peakNodes,peakBufferBytes;
        }
        static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        static void MaxScan(ComputeShader shader,Result result)
        {
            const int groups=65535,capacity=groups*256;
            using(var marks=new ComputeBuffer(capacity,4))using(var offsets=new ComputeBuffer(capacity,4))
            using(var totals=new ComputeBuffer(groups,4))using(var state=new ComputeBuffer(8,4)) {
                var input=new uint[capacity];for(int i=0;i<capacity;i++)input[i]=1;
                marks.SetData(input);state.SetData(new uint[8]);
                int blocks=shader.FindKernel("ScanBlocks"),reduce=shader.FindKernel("ScanGroups");
                shader.SetInt("_Capacity",capacity);shader.SetInt("_GroupCount",groups);shader.SetInt("_Balancing",0);
                shader.SetBuffer(blocks,"_Marks",marks);shader.SetBuffer(blocks,"_Offsets",offsets);
                shader.SetBuffer(blocks,"_Groups",totals);shader.SetBuffer(blocks,"_State",state);
                shader.SetBuffer(reduce,"_Groups",totals);shader.SetBuffer(reduce,"_State",state);
                shader.Dispatch(blocks,groups,1,1);shader.Dispatch(reduce,1,1,1);
                var s=new uint[8];state.GetData(s);Check(s[2]==capacity,"Maximum scan total");
                var g=new uint[groups];totals.GetData(g);
                for(int i=0;i<groups;i++)Check(g[i]==(uint)i*256,"Maximum block prefix");
                var lane=new uint[256];
                foreach(int block in new[]{0,groups/2,groups-1}) {
                    offsets.GetData(lane,0,block*256,256);
                    for(int i=0;i<256;i++)Check(lane[i]==i,"Maximum lane prefix");
                }
                result.maxDispatchGroups=groups;result.peakBufferBytes=Math.Max(result.peakBufferBytes,8L*capacity+4L*groups+32);
                result.cases++;
            }
        }
        public static void Run()
        {
            var result=new Result {device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString()};
            try {
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                Check(shader!=null,"Missing shader");
                const int maxUniformNodes=2396672;
                using(var tree=new StageCHierarchyGpu(shader,maxUniformNodes)) {
                    tree.BuildUniform(9);
                    var nodes=tree.ReadNodes();var s=IndependentHierarchyValidator.Validate(nodes);
                    Check(s.nodes==maxUniformNodes && s.leaves==2097152 && s.leavesByLevel[4]==s.leaves,
                        "Maximum uniform hierarchy");
                    result.maxUniformLevel=9;result.peakNodes=nodes.Length;
                    result.peakBufferBytes=tree.AllocatedBytes;result.cases++;
                    tree.BuildUniform(10);
                    Check(tree.ReadState()[1]==1,"Next uniform level should exceed capacity");
                    bool rejected=false;try{tree.ReadNodes();}catch(InvalidOperationException){rejected=true;}
                    Check(rejected,"Partial uniform hierarchy exported");result.cases++;
                }
                MaxScan(shader,result);result.passed=true;
            } catch(Exception e){result.error=e.ToString();}
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_C3_LIMITS "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
