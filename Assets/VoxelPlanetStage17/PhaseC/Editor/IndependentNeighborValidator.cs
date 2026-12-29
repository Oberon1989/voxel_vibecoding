using System;
using System.Collections.Generic;
using VoxelPlanetStage17.PhaseB;

namespace VoxelPlanetStage17.PhaseC
{
    // Independent closed-box intersection oracle. It enumerates every leaf pair.
    // It never calls the GPU lookup or Phase B equality, hashing or geometry helpers.
    public static class IndependentNeighborValidator
    {
        static void Check(bool ok,string why) { if(!ok)throw new InvalidOperationException(why); }
        static uint Width(StageCNode n) { return 1u << (13-(int)n.Level); }
        static uint Coord(StageCNode n,int d) { return d==0?n.X:d==1?n.Y:n.Z; }
        static int Compare(StageCNode a,StageCNode b) {
            if(a.X!=b.X)return a.X<b.X?-1:1;
            if(a.Y!=b.Y)return a.Y<b.Y?-1:1;
            if(a.Z!=b.Z)return a.Z<b.Z?-1:1;
            return a.Level.CompareTo(b.Level);
        }
        static ulong Pair(int a,int b) {
            return ((ulong)(uint)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
        }
        struct Extent {
            public uint X,Y,Z,Axis,Span,Fixed;
            public uint At(int d) { return d==0?X:d==1?Y:Z; }
        }
        static bool Intersect(StageCNode a,StageCNode b,out Extent e)
        {
            e=new Extent(); uint[] lo=new uint[3],hi=new uint[3]; int fixedCount=0; uint axis=3,span=0;
            for(int d=0;d<3;d++) {
                lo[d]=Math.Max(Coord(a,d),Coord(b,d));
                hi[d]=Math.Min(Coord(a,d)+Width(a),Coord(b,d)+Width(b));
                if(hi[d]<lo[d])return false;
                if(hi[d]==lo[d])fixedCount++;
            }
            if(fixedCount==0 || fixedCount>3)return false;
            if(fixedCount==1)for(int d=0;d<3;d++)if(hi[d]==lo[d])axis=(uint)d;
            if(fixedCount==2)for(int d=0;d<3;d++)if(hi[d]!=lo[d])axis=(uint)d;
            for(int d=0;d<3;d++)span=Math.Max(span,hi[d]-lo[d]);
            e=new Extent { X=lo[0],Y=lo[1],Z=lo[2],Axis=axis,Span=span,Fixed=(uint)fixedCount };
            return true;
        }
        static bool SameKey(CanonicalKey k,uint kind,uint x,uint y,uint z,uint a,uint span,uint ordinal=0) {
            return k.Kind==kind && k.X==x && k.Y==y && k.Z==z && k.A==a &&
                   k.Span==span && k.Ordinal==ordinal && k.Reserved==0;
        }
        static int Owner(Extent e,StageCNode[] nodes,List<int> leaves)
        {
            int best=-1;
            foreach(int i in leaves) {
                var n=nodes[i]; uint w=Width(n); bool contains=true;
                for(int d=0;d<3;d++) {
                    uint lo=e.At(d),hi=lo+(e.Fixed==3?0u:e.Axis==(uint)d && e.Fixed==1?0u:
                        e.Fixed==2 && e.Axis!=(uint)d?0u:e.Span);
                    contains &= Coord(n,d)<=lo && Coord(n,d)+w>=hi;
                }
                if(contains && (best<0 || Compare(n,nodes[best])<0))best=i;
            }
            return best;
        }
        public static int Validate(StageCNode[] nodes,StageCContact[] contacts)
        {
            var leaves=new List<int>();
            for(int i=0;i<nodes.Length;i++)if(nodes[i].Child==uint.MaxValue)leaves.Add(i);
            var expected=new Dictionary<ulong,Extent>();
            for(int a=0;a<leaves.Count;a++)for(int b=0;b<a;b++) {
                Extent e;
                if(Intersect(nodes[leaves[a]],nodes[leaves[b]],out e))expected.Add(Pair(leaves[a],leaves[b]),e);
            }
            Check(contacts.Length==expected.Count,"Contact count");
            var seen=new HashSet<ulong>();
            foreach(var c in contacts) {
                Check(c.First<nodes.Length && c.Second<nodes.Length && c.OwnerIndex<nodes.Length,"Invalid reference");
                int a=(int)c.First,b=(int)c.Second;
                Check(a!=b && nodes[a].Child==uint.MaxValue && nodes[b].Child==uint.MaxValue,"Nonleaf reference");
                Check(Compare(nodes[a],nodes[b])<0,"Pair order");
                ulong pair=Pair(a,b); Extent e;
                Check(seen.Add(pair) && expected.TryGetValue(pair,out e),"Duplicate or unexpected pair");
                // Recompute after the check to keep definite assignment independent of short circuit.
                Check(Intersect(nodes[a],nodes[b],out e),"No intersection");
                Check(c.FixedAxes==e.Fixed,"Contact dimension");
                uint kind=e.Fixed==1?7u:e.Fixed==2?5u:3u;
                Check(SameKey(c.Feature,kind,e.X,e.Y,e.Z,e.Fixed==3?0:e.Axis,e.Span),"Feature key");
                int owner=Owner(e,nodes,leaves);
                Check(owner>=0 && c.OwnerIndex==owner,"Owner index");
                var n=nodes[owner];
                Check(SameKey(c.Owner,2,n.X,n.Y,n.Z,n.Level,0),"Owner key");
            }
            return expected.Count;
        }
    }
}
