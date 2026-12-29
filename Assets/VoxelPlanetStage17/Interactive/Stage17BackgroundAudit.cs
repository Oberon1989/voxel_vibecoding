using System;
using UnityEngine;

namespace VoxelPlanetStage17.Interactive
{
    // Independent compact validation of the GPU leaf audit. The GPU checks
    // geometric parent links, sorted uniqueness, bounds and fine-side neighbors.
    public static class Stage17BackgroundAudit
    {
        public static string Check(uint[] v,Vector3 camera,Vector3 submitted)
        {
            if(camera!=submitted)return "Camera changed before its hierarchy was checked";
            if(v[16]!=0 || v[21]!=0 || v[25]!=1 || v[29]!=0 || v[32]!=0 || v[39]!=0)
                return "GPU error tree="+v[21]+" validation="+v[16]+" balance="+v[25]+
                    " selection="+v[29]+" audit="+v[32]+" leaves="+v[39];
            ulong volume=0,leaves=0;
            for(int i=0;i<9;i++){
                if(v[i]!=v[48+i])return "Independent level count mismatch L"+(i+5);
                ulong w=1UL<<(8-i);
                leaves+=v[48+i];volume=checked(volume+checked((ulong)v[48+i]*w*w*w));
            }
            if(leaves!=v[36])return "Leaf count mismatch";
            if(volume!=2048UL*2048UL*2048UL)return "Coverage volume mismatch "+volume;
            if(v[19]*8UL+512UL!=v[20])return "Parent count mismatch";
            return null;
        }
    }
}
