using System;
using System.Collections.Generic;

namespace VoxelPlanetStage17.PhaseB
{
    public sealed class BoundaryRecord
    {
        public readonly CanonicalKey Feature;
        public readonly CanonicalKey[] Incidents;
        public readonly Ownership Ownership;
        public BoundaryRecord(CanonicalKey feature,CanonicalKey[] incidents,CanonicalKey owner)
        { Feature=feature; Incidents=incidents; Ownership=new Ownership(feature,owner); }
    }

    // CPU reference only. The input is an explicit, nonoverlapping set of aligned leaves.
    // Exterior faces of the supplied set are retained. Nothing is published on failure.
    public sealed class BoundaryRegistry
    {
        public readonly BoundaryRecord[] Records;
        BoundaryRegistry(BoundaryRecord[] records) { Records=records; }
        sealed class FaceInput
        {
            public CanonicalKey Leaf, Face;
            public int Side;
        }
        sealed class Line : IComparable<Line>
        {
            public uint Axis,X,Y,Z;
            public readonly List<Tuple<uint,uint>> Intervals=new List<Tuple<uint,uint>>();
            public int CompareTo(Line b) { int c=Axis.CompareTo(b.Axis); if(c!=0)return c;
                c=X.CompareTo(b.X); if(c!=0)return c; c=Y.CompareTo(b.Y); return c!=0?c:Z.CompareTo(b.Z); }
            public uint[] Point(uint t) { var p=new[]{X,Y,Z}; p[Axis]=t; return p; }
        }
        static uint[] Pos(CanonicalKey k) { return new[]{k.X,k.Y,k.Z}; }
        static uint Size(CanonicalKey k) { return Identity.Width(k.A); }
        static bool Overlap(uint a,uint sa,uint b,uint sb) { return a<b+sb && b<a+sa; }
        static bool OverlapBox(CanonicalKey a,CanonicalKey b) {
            uint sa=Size(a),sb=Size(b);
            for(int i=0;i<3;i++) if(!Overlap(a.Coordinate(i),sa,b.Coordinate(i),sb))return false;
            return true;
        }
        static void AddIncident(SortedDictionary<CanonicalKey,SortedSet<CanonicalKey>> map,
            CanonicalKey f,CanonicalKey leaf) {
            SortedSet<CanonicalKey> set;
            if(!map.TryGetValue(f,out set)) { set=new SortedSet<CanonicalKey>(); map.Add(f,set); }
            if(!set.Add(leaf)) throw new InvalidOperationException("Duplicate incidence");
        }
        static void SplitFace(FaceInput f,List<FaceInput> faces,
            SortedDictionary<CanonicalKey,SortedSet<CanonicalKey>> output,int capacity) {
            SplitFace(Pos(f.Face),f.Face.A,f.Face.Span,f.Leaf,faces,output,capacity);
        }
        static void SplitFace(uint[] p,uint axis,uint span,CanonicalKey leaf,List<FaceInput> faces,
            SortedDictionary<CanonicalKey,SortedSet<CanonicalKey>> output,int capacity) {
            int u=((int)axis+1)%3,v=((int)axis+2)%3;
            bool split=false;
            foreach(var other in faces) {
                var g=other.Face;
                if(g.A==axis && g.Coordinate((int)axis)==p[axis] && g.Span<span &&
                    Overlap(p[u],span,g.Coordinate(u),g.Span) &&
                    Overlap(p[v],span,g.Coordinate(v),g.Span)) { split=true; break; }
            }
            if(split) {
                if(span<2)throw new InvalidOperationException("Invalid face subdivision");
                uint h=span/2;
                for(int j=0;j<4;j++) { var q=(uint[])p.Clone(); q[u]+=(j&1)!=0?h:0; q[v]+=(j&2)!=0?h:0;
                    SplitFace(q,axis,h,leaf,faces,output,capacity); }
            } else {
                var key=Identity.Face(p[0],p[1],p[2],axis,span,true);
                AddIncident(output,key,leaf);
                if(output.Count>capacity)throw new InvalidOperationException("Registry capacity exceeded");
            }
        }
        static void AddLine(SortedDictionary<Line,Line> lines,uint[] p,uint axis,uint span) {
            var query=new Line { Axis=axis,X=p[0],Y=p[1],Z=p[2] };
            uint start=p[axis];
            if(axis==0)query.X=0; else if(axis==1)query.Y=0; else query.Z=0;
            Line line;
            if(!lines.TryGetValue(query,out line)) { line=query; lines.Add(line,line); }
            line.Intervals.Add(Tuple.Create(start,start+span));
        }
        static bool ContainsPoint(CanonicalKey leaf,uint[] p) {
            uint s=Size(leaf); bool boundary=false;
            for(int i=0;i<3;i++) { uint a=leaf.Coordinate(i); if(p[i]<a || p[i]>a+s)return false;
                boundary |= p[i]==a || p[i]==a+s; }
            return boundary;
        }
        static bool ContainsSegment(CanonicalKey leaf,uint[] p,uint axis,uint span) {
            uint s=Size(leaf); bool transverseBoundary=false;
            for(int i=0;i<3;i++) { uint a=leaf.Coordinate(i);
                if(p[i]<a || p[i]>a+s || ((uint)i==axis && p[i]+span>a+s))return false;
                if((uint)i!=axis && (p[i]==a || p[i]==a+s))transverseBoundary=true; }
            return transverseBoundary;
        }
        static CanonicalKey[] Sorted(IEnumerable<CanonicalKey> keys) {
            var list=new List<CanonicalKey>(keys); list.Sort(); return list.ToArray();
        }
        public static BoundaryRegistry Build(IEnumerable<CanonicalKey> input,int capacity) {
            if(input==null || capacity<0)throw new ArgumentException("Invalid input or capacity");
            var leaves=new List<CanonicalKey>(input); leaves.Sort();
            for(int i=0;i<leaves.Count;i++) {
                Identity.RequireKind(leaves[i],KeyKind.Leaf);
                for(int j=0;j<i;j++) if(OverlapBox(leaves[i],leaves[j]))
                    throw new ArgumentException("Duplicate or overlapping leaves");
            }
            var faces=new List<FaceInput>();
            foreach(var l in leaves) for(uint a=0;a<3;a++) for(int side=0;side<2;side++) {
                var p=Pos(l); if(side==1)p[a]+=Size(l);
                faces.Add(new FaceInput { Leaf=l,Face=Identity.Face(p[0],p[1],p[2],a,Size(l)),Side=side });
            }
            var map=new SortedDictionary<CanonicalKey,SortedSet<CanonicalKey>>();
            foreach(var f in faces)SplitFace(f,faces,map,capacity);
            foreach(var entry in map) {
                if(entry.Value.Count>2)throw new InvalidOperationException("Ambiguous face ownership");
                if(entry.Value.Count==2) {
                    int sides=0;
                    foreach(var l in entry.Value) if(l.Coordinate((int)entry.Key.A)==entry.Key.Coordinate((int)entry.Key.A))sides++;
                    if(sides!=1)throw new InvalidOperationException("Face incidences must be on opposite sides");
                }
            }
            var lines=new SortedDictionary<Line,Line>();
            foreach(var entry in map) {
                var f=entry.Key; uint u=(f.A+1)%3,v=(f.A+2)%3;
                for(int side=0;side<2;side++) {
                    var p=Pos(f); if(side==1)p[v]+=f.Span; AddLine(lines,p,u,f.Span);
                    p=Pos(f); if(side==1)p[u]+=f.Span; AddLine(lines,p,v,f.Span);
                }
            }
            foreach(var item in lines) {
                Line line=item.Key; var cuts=new SortedSet<uint>();
                foreach(var interval in line.Intervals) { cuts.Add(interval.Item1); cuts.Add(interval.Item2); }
                var points=new List<uint>(cuts);
                for(int i=1;i<points.Count;i++) {
                    uint lo=points[i-1],hi=points[i]; bool covered=false;
                    foreach(var interval in line.Intervals) if(interval.Item1<=lo && interval.Item2>=hi) { covered=true; break; }
                    if(!covered)continue;
                    while(lo<hi) {
                        uint span=1;
                        while(span<=Identity.RootSpan/2 && span*2<=hi-lo && lo%(span*2)==0)span*=2;
                        var p=line.Point(lo); var key=Identity.Edge(p[0],p[1],p[2],line.Axis,span,true);
                        var incident=new SortedSet<CanonicalKey>();
                        foreach(var leaf in leaves) if(ContainsSegment(leaf,p,line.Axis,span))incident.Add(leaf);
                        if(incident.Count==0)throw new InvalidOperationException("Unowned edge segment");
                        if(map.ContainsKey(key))throw new InvalidOperationException("Duplicate edge segment");
                        map.Add(key,incident);
                        if(map.Count>capacity)throw new InvalidOperationException("Registry capacity exceeded");
                        lo+=span;
                    }
                }
            }
            var vertices=new SortedSet<CanonicalKey>();
            foreach(var entry in map) if(entry.Key.Kind==(uint)KeyKind.EdgeSegment) {
                var e=entry.Key; var p=Pos(e); vertices.Add(Identity.Vertex(p[0],p[1],p[2]));
                p[e.A]+=e.Span; vertices.Add(Identity.Vertex(p[0],p[1],p[2]));
            }
            foreach(var vertex in vertices) {
                var p=Pos(vertex); var incident=new SortedSet<CanonicalKey>();
                foreach(var leaf in leaves)if(ContainsPoint(leaf,p))incident.Add(leaf);
                if(incident.Count==0)throw new InvalidOperationException("Unowned vertex");
                map.Add(vertex,incident);
                if(map.Count>capacity)throw new InvalidOperationException("Registry capacity exceeded");
            }
            var records=new List<BoundaryRecord>();
            foreach(var entry in map) {
                var incident=Sorted(entry.Value);
                records.Add(new BoundaryRecord(entry.Key,incident,incident[0]));
            }
            return new BoundaryRegistry(records.ToArray());
        }
        public void ValidateOwnership(Ownership ownership) {
            Identity.Validate(ownership.Feature); Identity.RequireKind(ownership.Owner,KeyKind.Leaf);
            foreach(var record in Records) if(record.Feature.Equals(ownership.Feature)) {
                if(!record.Ownership.Owner.Equals(ownership.Owner))throw new ArgumentException("Invalid owner");
                return;
            }
            throw new ArgumentException("Unknown feature");
        }
    }
}
