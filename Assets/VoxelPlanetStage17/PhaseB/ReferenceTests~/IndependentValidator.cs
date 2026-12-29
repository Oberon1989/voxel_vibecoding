using System;
using System.Collections.Generic;
using System.Linq;
using VoxelPlanetStage17.PhaseB;

namespace PhaseBTests
{
    // Deliberately uses numeric geometry and textual word tuples, never CanonicalKey equality,
    // comparison, hashing, or the registry's geometry helpers.
    public static class IndependentValidator
    {
        static void Check(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
        static uint[] Words(CanonicalKey k) { return new[]{k.Kind,k.X,k.Y,k.Z,k.A,k.Span,k.Ordinal,k.Reserved}; }
        static string Text(CanonicalKey k) { return string.Join(",",Words(k).Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture))); }
        static long[] Point(CanonicalKey k) { return new long[]{k.X,k.Y,k.Z}; }
        static long Width(CanonicalKey l) { Check(l.Kind==2 && l.A>=5 && l.A<=13,"leaf level"); return 1L << (13-(int)l.A); }
        static bool Pow2(long n) { return n>0 && (n&(n-1))==0; }
        static bool Contains(long a,long n,long b,long m) { return a<=b && b+m<=a+n; }
        static bool Intersects(long a,long n,long b,long m) { return a<b+m && b<a+n; }
        static int Compare(CanonicalKey a,CanonicalKey b) {
            uint[] x=Words(a),y=Words(b); for(int i=0;i<8;i++)if(x[i]!=y[i])return x[i]<y[i]?-1:1; return 0;
        }
        public static void Wire(CanonicalKey k) {
            byte[] b=k.Serialize(); Check(b.Length==32,"wire length"); uint[] w=Words(k);
            for(int i=0;i<8;i++) { uint v=0; for(int j=3;j>=0;j--)v=(v<<8)|b[4*i+j]; Check(v==w[i],"wire word"); }
            uint hash=2166136261u;
            unchecked { foreach(byte octet in b)hash=(hash^octet)*16777619u; }
            Check(unchecked((uint)k.GetHashCode())==hash,"independent FNV-1a");
            Check(Text(CanonicalKey.Deserialize(b))==Text(k),"wire round trip");
        }
        static void Range(CanonicalKey k) {
            Check(k.Reserved==0,"reserved");
            if(k.Kind==1 || k.Kind==2 || k.Kind==9 || k.Kind==11) {
                uint l=k.Kind==11?5:k.A; Check(l>=5 && l<=13,"node level");
                long n=1L<<(13-(int)l);
                foreach(long p in Point(k))Check(p>=0 && p+n<=2048 && p%n==0,"node bounds");
                if(k.Kind==9)Check(k.Span==0 && k.Ordinal<=1048575,"patch fields");
                else Check((k.Kind!=11 || k.A==0) && k.Span==0 && k.Ordinal==0,"node fields");
            } else if(k.Kind==3) {
                foreach(long p in Point(k))Check(p>=0 && p<=2048,"vertex range");
                Check(k.A==0 && k.Span==0 && k.Ordinal==0,"vertex fields");
            } else if(k.Kind>=4 && k.Kind<=8) {
                Check(k.A<3 && Pow2(k.Span) && k.Span<=256,"feature fields");
                bool face=k.Kind==6 || k.Kind==7;
                long[] p=Point(k);
                for(int d=0;d<3;d++) {
                    bool extends=face?d!=(int)k.A:d==(int)k.A;
                    Check(p[d]%k.Span==0 && p[d]<=2048 && (!extends || p[d]+k.Span<=2048),"feature bounds");
                }
                Check(k.Kind==8?k.Ordinal<=255:k.Ordinal==0,"root ordinal");
            } else throw new InvalidOperationException("kind");
        }
        static bool FaceIncident(CanonicalKey leaf,CanonicalKey f) {
            long[] p=Point(leaf),q=Point(f); long n=Width(leaf),s=f.Span; int a=(int)f.A;
            if(q[a]!=p[a] && q[a]!=p[a]+n)return false;
            for(int d=0;d<3;d++)if(d!=a && !Contains(p[d],n,q[d],s))return false;
            return true;
        }
        static bool EdgeIncident(CanonicalKey leaf,CanonicalKey e) {
            long[] p=Point(leaf),q=Point(e); long n=Width(leaf); int a=(int)e.A; bool boundary=false;
            for(int d=0;d<3;d++) {
                if(!Contains(p[d],n,q[d],d==a?e.Span:0))return false;
                if(d!=a && (q[d]==p[d] || q[d]==p[d]+n))boundary=true;
            }
            return boundary;
        }
        static bool VertexIncident(CanonicalKey leaf,CanonicalKey v) {
            long[] p=Point(leaf),q=Point(v); long n=Width(leaf); bool boundary=false;
            for(int d=0;d<3;d++) {
                if(!Contains(p[d],n,q[d],0))return false;
                if(q[d]==p[d] || q[d]==p[d]+n)boundary=true;
            }
            return boundary;
        }
        static bool OnPerimeter(CanonicalKey edge,CanonicalKey face) {
            int a=(int)edge.A,b=(int)face.A; if(a==b)return false;
            long[] e=Point(edge),f=Point(face); int c=3-a-b;
            return e[b]==f[b] && (e[c]==f[c] || e[c]==f[c]+face.Span)
                && Contains(f[a],face.Span,e[a],edge.Span);
        }
        public static void Validate(CanonicalKey[] leaves,BoundaryRecord[] records) {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var faces=new List<CanonicalKey>(); var edges=new List<CanonicalKey>(); var vertices=new List<CanonicalKey>();
            foreach(var l in leaves) { Range(l); Check(l.Kind==2,"input kind"); Wire(l); }
            for(int i=0;i<leaves.Length;i++)for(int j=0;j<i;j++) {
                long[] a=Point(leaves[i]),b=Point(leaves[j]); bool overlap=true;
                for(int d=0;d<3;d++)overlap &= Intersects(a[d],Width(leaves[i]),b[d],Width(leaves[j]));
                Check(!overlap,"overlapping input");
            }
            foreach(var r in records) {
                CanonicalKey k=r.Feature; Range(k); Wire(k);
                Check(seen.Add(Text(k)),"duplicate feature");
                Check(Text(r.Ownership.Feature)==Text(k),"ownership feature");
                var expected=new List<CanonicalKey>();
                foreach(var l in leaves) {
                    bool hit=k.Kind==7?FaceIncident(l,k):k.Kind==5?EdgeIncident(l,k):k.Kind==3?VertexIncident(l,k):false;
                    if(hit)expected.Add(l);
                }
                Check(k.Kind==7 || k.Kind==5 || k.Kind==3,"record kind");
                Check(expected.Count>0 && expected.Count==r.Incidents.Length,"incidence count");
                var actual=new HashSet<string>(r.Incidents.Select(Text),StringComparer.Ordinal);
                Check(actual.Count==expected.Count && expected.All(l=>actual.Contains(Text(l))),"incidence set");
                CanonicalKey owner=expected[0]; foreach(var l in expected)if(Compare(l,owner)<0)owner=l;
                Check(Text(owner)==Text(r.Ownership.Owner),"owner");
                if(k.Kind==7)faces.Add(k); else if(k.Kind==5)edges.Add(k); else vertices.Add(k);
            }
            // Each leaf face must be exactly partitioned, with no gaps or overlaps.
            foreach(var l in leaves)for(int axis=0;axis<3;axis++)for(int side=0;side<2;side++) {
                long[] p=Point(l); long n=Width(l),plane=p[axis]+side*n,area=0;
                int u=(axis+1)%3,v=(axis+2)%3; var tiles=new List<CanonicalKey>();
                foreach(var f in faces)if(f.A==axis && Point(f)[axis]==plane && FaceIncident(l,f)) {
                    long[] q=Point(f);
                    foreach(var g in tiles) { long[] t=Point(g); Check(!(Intersects(q[u],f.Span,t[u],g.Span)
                        && Intersects(q[v],f.Span,t[v],g.Span)),"overlapping face tiles"); }
                    tiles.Add(f); area+=(long)f.Span*f.Span;
                }
                Check(area==n*n,"face coverage");
            }
            // Each tile perimeter must be exactly partitioned into edge segments.
            foreach(var f in faces) {
                int normal=(int)f.A; long[] p=Point(f);
                for(int a=0;a<3;a++)if(a!=normal)for(int side=0;side<2;side++) {
                    int c=3-a-normal; long fixedC=p[c]+side*f.Span;
                    var intervals=new List<Tuple<long,long>>();
                    foreach(var e in edges)if(e.A==a && OnPerimeter(e,f)) {
                        long[] q=Point(e); if(q[c]==fixedC)intervals.Add(Tuple.Create(q[a],q[a]+e.Span));
                    }
                    intervals.Sort((x,y)=>x.Item1.CompareTo(y.Item1)); long cursor=p[a];
                    foreach(var t in intervals) { Check(t.Item1==cursor,"edge overlap or gap"); cursor=t.Item2; }
                    Check(cursor==p[a]+f.Span,"edge coverage");
                }
            }
            foreach(var e in edges) {
                Check(faces.Any(f=>OnPerimeter(e,f)),"extraneous edge");
                foreach(int end in new[]{0,1}) {
                    long[] q=Point(e); q[e.A]+=end*e.Span;
                    Check(vertices.Any(v=>v.X==q[0] && v.Y==q[1] && v.Z==q[2]),"missing vertex");
                }
            }
            foreach(var v in vertices)Check(edges.Any(e=>{ long[] p=Point(e),q=Point(v); int a=(int)e.A;
                bool start=true,end=true;
                for(int d=0;d<3;d++) { start &= q[d]==p[d]; end &= q[d]==p[d]+(d==a?e.Span:0); }
                return start || end;
            }),"extraneous vertex");
        }
    }
}
