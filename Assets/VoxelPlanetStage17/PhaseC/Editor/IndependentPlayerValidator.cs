using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class IndependentPlayerValidator
    {
        static void Check(bool ok,string why) { if(!ok)throw new InvalidOperationException(why); }
        static double Distance(StageCNode n,Vector3 p)
        {
            double w=128.0/Math.Pow(2,n.Level-5),sum=0;
            double[] lo={n.X*0.5-512,n.Y*0.5-512,n.Z*0.5-512};
            for(int d=0;d<3;d++) {
                double gap=Math.Max(0,Math.Max(lo[d]-p[d],p[d]-(lo[d]+w)));
                sum+=gap*gap;
            }
            return Math.Sqrt(sum);
        }
        // Recursive box-pair traversal, independent of GPU point probes.
        static void Pair(StageCNode[] nodes,int a,int b)
        {
            var x=nodes[a]; var y=nodes[b];
            uint wx=1u<<(13-(int)x.Level),wy=1u<<(13-(int)y.Level);
            if(x.X+wx<y.X || y.X+wy<x.X || x.Y+wx<y.Y || y.Y+wy<x.Y || x.Z+wx<y.Z || y.Z+wy<x.Z)return;
            bool xl=x.Child==uint.MaxValue,yl=y.Child==uint.MaxValue;
            if(xl && yl) { Check(Math.Abs((int)x.Level-(int)y.Level)<=1,"2:1 box-pair violation"); return; }
            if(!xl && (yl || wx>=wy))for(int i=0;i<8;i++)Pair(nodes,(int)x.Child+i,b);
            else for(int i=0;i<8;i++)Pair(nodes,a,(int)y.Child+i);
        }
        static void Self(StageCNode[] nodes,int index)
        {
            var n=nodes[index]; if(n.Child==uint.MaxValue)return;
            for(int a=0;a<8;a++) {
                Self(nodes,(int)n.Child+a);
                for(int b=0;b<a;b++)Pair(nodes,(int)n.Child+a,(int)n.Child+b);
            }
        }
        public static uint[] Validate(StageCNode[] nodes,Vector3 player,PlayerLodPolicy policy,bool checkBalance=true)
        {
            var hierarchy=IndependentHierarchyValidator.Validate(nodes);
            var counts=new uint[12];
            foreach(var n in nodes)if(n.Child==uint.MaxValue) {
                counts[n.Level-5]++;
                if(n.Level<13)Check(Distance(n,player)>policy.RadiusForLevel((int)n.Level+1),
                    "Leaf intersects required finer distance band");
                double w=128.0/Math.Pow(2,n.Level-5);
                double[] lo={n.X*.5-512,n.Y*.5-512,n.Z*.5-512};
                double near=0,far=0;
                for(int d=0;d<3;d++) {
                    double gap=Math.Max(0,Math.Max(lo[d],-(lo[d]+w)));
                    double extent=Math.Max(Math.Abs(lo[d]),Math.Abs(lo[d]+w));
                    near+=gap*gap; far+=extent*extent;
                }
                counts[far<=250000?11:near>250000?9:10]++;
            }
            if(checkBalance) {
                for(int a=0;a<512;a++) {
                    Self(nodes,a);
                    for(int b=0;b<a;b++)Pair(nodes,a,b);
                }
            }
            return counts;
        }
        static HashSet<Tuple<uint,uint,uint,uint>> Internal(StageCNode[] nodes)
        {
            var set=new HashSet<Tuple<uint,uint,uint,uint>>();
            foreach(var n in nodes)if(n.Child!=uint.MaxValue)set.Add(Tuple.Create(n.X,n.Y,n.Z,n.Level));
            return set;
        }
        public static uint[] Changes(StageCNode[] before,StageCNode[] after)
        {
            var a=Internal(before); var b=Internal(after); uint add=0,remove=0;
            foreach(var n in b)if(!a.Contains(n))add++;
            foreach(var n in a)if(!b.Contains(n))remove++;
            return new[]{add,remove};
        }
        public static bool IsSplit(StageCNode[] nodes,uint x,uint y,uint z,uint level)
        {
            foreach(var n in nodes)if(n.X==x && n.Y==y && n.Z==z && n.Level==level)return n.Child!=uint.MaxValue;
            return false;
        }
    }
}
