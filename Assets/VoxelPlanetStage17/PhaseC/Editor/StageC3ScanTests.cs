using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageC3ScanTests
    {
        [Serializable] public sealed class Result
        {
            public bool passed;
            public string device,api,error;
            public int cases;
            public long checkedWords;
        }
        static Result result;
        static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        static void Case(ComputeShader shader,int capacity,int pattern,bool idle)
        {
            int groupCount=(capacity+255)/256;
            var input=new uint[capacity]; var offsets=new uint[capacity]; var groups=new uint[groupCount];
            uint rng=0x75a3b19du;
            for(int i=0;i<capacity;i++) {
                unchecked { rng=1664525u*rng+1013904223u; }
                input[i]=pattern==0?0u:pattern==1?1u:(rng>>29)&1u;
            }
            var state=new uint[8];state[4]=idle?0u:1u;
            using(var m=new ComputeBuffer(capacity,4))using(var o=new ComputeBuffer(capacity,4))
            using(var g=new ComputeBuffer(groupCount,4))using(var s=new ComputeBuffer(8,4)) {
                m.SetData(input);s.SetData(state);
                int blocks=shader.FindKernel("ScanBlocks"), totals=shader.FindKernel("ScanGroups");
                shader.SetInt("_Capacity",capacity);shader.SetInt("_GroupCount",groupCount);
                shader.SetInt("_Balancing",idle?1:0);
                shader.SetBuffer(blocks,"_Marks",m);shader.SetBuffer(blocks,"_Offsets",o);
                shader.SetBuffer(blocks,"_Groups",g);shader.SetBuffer(blocks,"_State",s);
                shader.SetBuffer(totals,"_Groups",g);shader.SetBuffer(totals,"_State",s);
                shader.Dispatch(blocks,groupCount,1,1);shader.Dispatch(totals,1,1,1);
                o.GetData(offsets);g.GetData(groups);s.GetData(state);
            }
            uint prefix=0,blockStart=0;
            for(int i=0;i<capacity;i++) {
                if(i%256==0){blockStart=prefix;Check(groups[i/256]==prefix,"Group prefix "+i);}
                Check(offsets[i]==prefix-blockStart,"Lane prefix "+i);
                if(!idle)prefix+=input[i];
                result.checkedWords++;
            }
            Check(state[2]==prefix,"Total");result.cases++;
        }
        public static void Run()
        {
            result=new Result { device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString() };
            try {
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/VoxelPlanetStage17/PhaseC/Resources/StageCHierarchy.compute");
                Check(shader!=null,"Missing shader");
                foreach(int cap in new[]{512,513,519,520,65535,65536,65537,131073})
                    for(int pattern=0;pattern<3;pattern++) {
                        Case(shader,cap,pattern,false);Case(shader,cap,pattern,true);
                    }
                result.passed=true;
            } catch(Exception e) { result.error=e.ToString(); }
            string path=Environment.GetEnvironmentVariable("STAGE17_PHASEC_TEST_RESULT");
            if(!string.IsNullOrEmpty(path))using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))w.Write(JsonUtility.ToJson(result,true));
            Debug.Log("STAGE17_C3_SCAN_RECOVERY "+JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed?0:2);
        }
    }
}
