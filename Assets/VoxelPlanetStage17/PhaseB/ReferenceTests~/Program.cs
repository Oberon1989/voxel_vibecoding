using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using VoxelPlanetStage17.PhaseB;

namespace PhaseBTests
{
    static class Program
    {
        static int assertions,expectedRejections,fixtures;
        static void Check(bool ok,string message) { assertions++; if(!ok)throw new Exception(message); }
        static void Reject(Action action,string name) {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            catch(InvalidOperationException) { rejected=true; }
            Check(rejected,"Expected rejection: "+name); expectedRejections++;
        }
        static CanonicalKey L(uint x,uint y,uint z,uint level) { return Identity.Leaf(Identity.Node(x,y,z,level)); }
        static CanonicalKey[] FaceFixture(uint l,int axis) {
            uint s=1u<<(13-(int)l),h=s/2;
            var result=new List<CanonicalKey>{L(0,0,0,l)};
            for(int j=0;j<4;j++) {
                uint[] p={0,0,0}; p[axis]=s; p[(axis+1)%3]=(j&1)!=0?h:0; p[(axis+2)%3]=(j&2)!=0?h:0;
                result.Add(L(p[0],p[1],p[2],l+1));
            }
            return result.ToArray();
        }
        static string Digest(BoundaryRecord[] records) {
            using(var stream=new MemoryStream()) {
                foreach(var r in records) {
                    var b=r.Ownership.Serialize(); stream.Write(b,0,b.Length);
                    var n=BitConverter.GetBytes(r.Incidents.Length);
                    if(!BitConverter.IsLittleEndian)Array.Reverse(n);
                    stream.Write(n,0,n.Length);
                    foreach(var l in r.Incidents) { b=l.Serialize(); stream.Write(b,0,b.Length); }
                }
                using(var sha=SHA256.Create())return Convert.ToHexString(sha.ComputeHash(stream.ToArray())).ToLowerInvariant();
            }
        }
        static void Fixture(CanonicalKey[] leaves,List<string> digests) {
            var reg=BoundaryRegistry.Build(leaves,100000);
            IndependentValidator.Validate(leaves,reg.Records); fixtures++;
            string hash=Digest(reg.Records); digests.Add(hash);
            foreach(var r in reg.Records)reg.ValidateOwnership(r.Ownership);
            var reverse=BoundaryRegistry.Build(leaves.Reverse(),100000);
            Check(hash==Digest(reverse.Records),"reverse traversal");
            for(int seed=1;seed<=4;seed++) {
                var shuffled=(CanonicalKey[])leaves.Clone(); var rng=new Random(seed);
                for(int i=shuffled.Length-1;i>0;i--) { int j=rng.Next(i+1); var tmp=shuffled[i]; shuffled[i]=shuffled[j]; shuffled[j]=tmp; }
                var other=BoundaryRegistry.Build(shuffled,100000);
                Check(hash==Digest(other.Records),"seeded traversal");
            }
        }
        sealed class ConstantHash : IEqualityComparer<CanonicalKey>
        {
            public bool Equals(CanonicalKey a,CanonicalKey b) { return a.Equals(b); }
            public int GetHashCode(CanonicalKey k) { return 7; }
        }
        static void IdentityTests() {
            Check(Marshal.SizeOf<CanonicalKey>()==32,"key stride");
            Check(Marshal.SizeOf<Ownership>()==64,"ownership stride");
            string[] fields={"Kind","X","Y","Z","A","Span","Ordinal","Reserved"};
            for(int i=0;i<fields.Length;i++)Check(Marshal.OffsetOf<CanonicalKey>(fields[i]).ToInt32()==4*i,"field offset");
            Check(Marshal.OffsetOf<Ownership>("Owner").ToInt32()==32,"owner offset");
            var unique=new HashSet<string>();
            for(uint l=5;l<=13;l++) {
                uint s=1u<<(13-(int)l);
                Check(Identity.Width(l)==s && Identity.Meters(s)==128.0/Math.Pow(2,l-5),"level scale");
                var n=Identity.Node(0,0,0,l); var leaf=Identity.Leaf(n);
                IndependentValidator.Wire(n); IndependentValidator.Wire(leaf);
                Check(unique.Add(Convert.ToHexString(n.Serialize())),"node uniqueness");
                var max=Identity.Node(2048-s,2048-s,2048-s,l); IndependentValidator.Wire(max);
                Check(unique.Add(Convert.ToHexString(max.Serialize())),"max uniqueness");
                if(l<13) {
                    var children=new HashSet<string>();
                    for(int i=0;i<8;i++) { var c=Identity.Child(n,i); Check(Identity.Parent(c).Equals(n),"parent");
                        Check(children.Add(Convert.ToHexString(c.Serialize())),"child identity"); }
                }
                var e=Identity.Edge(0,0,0,0,s,true); var f=Identity.Face(0,0,0,0,s,true);
                IndependentValidator.Wire(e); IndependentValidator.Wire(f);
                IndependentValidator.Wire(Identity.SurfaceRoot(e,255));
                IndependentValidator.Wire(Identity.Patch(leaf,4096));
                IndependentValidator.Wire(Identity.Patch(leaf,1048575));
            }
            for(uint z=0;z<2048;z+=256)for(uint y=0;y<2048;y+=256)for(uint x=0;x<2048;x+=256) {
                var r=Identity.ForestRoot(x,y,z); IndependentValidator.Wire(r);
                Check(unique.Add(Convert.ToHexString(r.Serialize())),"adjacent root identity");
            }
            foreach(uint x in new uint[]{0,64,2048})IndependentValidator.Wire(Identity.Vertex(x,0,0));
            Check(!Identity.Vertex(0,0,0).Equals(Identity.Vertex(64,0,0)),"old six-bit alias");
            Check(!Identity.Node(0,0,0,5).Equals(Identity.Node(0,0,0,13)),"old three-bit alias");
            var leaf0=L(0,0,0,13);
            Check(!Identity.Patch(leaf0,0).Equals(Identity.Patch(leaf0,4096)),"old patch alias");
            var n0=Identity.Node(0,0,0,13);
            var e0=Identity.Edge(0,0,0,0,1,true);
            Check(new NodeKey(n0).Value.Kind==1 && new LeafKey(leaf0).Value.Kind==2,"typed node and leaf");
            Check(new LatticeVertexKey(Identity.Vertex(0,0,0)).Value.Kind==3,"typed vertex");
            Check(new CanonicalEdgeKey(Identity.Edge(0,0,0,0,1)).Value.Kind==4 &&
                new EdgeSegmentKey(e0).Value.Kind==5,"typed edge and segment");
            Check(new CanonicalFaceKey(Identity.Face(0,0,0,0,1)).Value.Kind==6 &&
                new FaceTileKey(Identity.Face(0,0,0,0,1,true)).Value.Kind==7,"typed face and tile");
            Check(new SurfaceRootKey(Identity.SurfaceRoot(e0,0)).Value.Kind==8 &&
                new PatchKey(Identity.Patch(leaf0,0)).Value.Kind==9 &&
                new ForestRootKey(Identity.ForestRoot(0,0,0)).Value.Kind==11,"typed root and patch");
            Reject(()=>new NodeKey(leaf0),"wrong typed key");
            Reject(()=>{ var unused=default(NodeKey).Value; },"default typed key");
            Check(Identity.WorldToLattice(-512)==0 && Identity.WorldToLattice(512)==2048 &&
                Identity.LatticeToWorld(1024)==0,"world conversion");
            var dict=new Dictionary<CanonicalKey,int>(new ConstantHash());
            for(uint x=0;x<100;x++)dict.Add(Identity.Vertex(x,0,0),(int)x);
            for(uint x=0;x<100;x++)Check(dict[Identity.Vertex(x,0,0)]==(int)x,"hash collision resolution");
            Reject(()=>Identity.Width(4),"level low"); Reject(()=>Identity.Width(14),"level high");
            Reject(()=>Identity.Node(2048,0,0,13),"coordinate overflow");
            Reject(()=>Identity.Node(1,0,0,5),"misaligned node");
            Reject(()=>Identity.Vertex(4096,0,0),"vertex overflow");
            Reject(()=>Identity.WorldToLattice(-513),"negative world overflow");
            Reject(()=>Identity.WorldToLattice(0.1),"off lattice");
            Reject(()=>Identity.WorldToLattice(double.NaN),"NaN");
            Reject(()=>Identity.ForestRoot(1,0,0),"invalid root");
            Reject(()=>Identity.Parent(Identity.Node(0,0,0,5)),"root parent");
            Reject(()=>Identity.Child(Identity.Node(0,0,0,13),0),"finest child");
            Reject(()=>Identity.Child(Identity.Node(0,0,0,5),8),"child index");
            Reject(()=>Identity.Face(0,0,0,3,1,true),"face axis");
            Reject(()=>Identity.Face(0,1,0,0,2,true),"face tile alignment");
            Reject(()=>Identity.Edge(0,0,0,0,3,true),"edge segment span");
            Reject(()=>Identity.Edge(2048,0,0,0,1,true),"edge segment extent");
            Reject(()=>Identity.Patch(leaf0,1048576),"patch range");
            Reject(()=>Identity.SurfaceRoot(Identity.Edge(0,0,0,0,1,true),256),"root ordinal");
            var bytes=Identity.Vertex(0,0,0).Serialize(); bytes[28]=1;
            Reject(()=>CanonicalKey.Deserialize(bytes),"reserved wire word");
            Reject(()=>CanonicalKey.Deserialize(new byte[31]),"wire length");
        }
        static void Mutations() {
            var leaves=FaceFixture(12,0); var reg=BoundaryRegistry.Build(leaves,10000);
            Reject(()=>BoundaryRegistry.Build(new[]{leaves[0],leaves[0]},10000),"duplicate leaf");
            Reject(()=>BoundaryRegistry.Build(new[]{L(0,0,0,12),L(0,0,0,13)},10000),"overlap");
            Reject(()=>BoundaryRegistry.Build(leaves,1),"capacity");
            var face=reg.Records.First(r=>r.Feature.Kind==7 && r.Incidents.Length==2);
            Reject(()=>reg.ValidateOwnership(new Ownership(face.Feature,Identity.Leaf(Identity.Node(100,0,0,13)))),"invalid owner");
            Reject(()=>reg.ValidateOwnership(new Ownership(Identity.Vertex(2048,2048,2048),leaves[0])),"unknown feature");
            var removed=reg.Records.Where(r=>!ReferenceEquals(r,face)).ToArray();
            Reject(()=>IndependentValidator.Validate(leaves,removed),"missing face");
            Reject(()=>IndependentValidator.Validate(leaves,reg.Records.Concat(new[]{face}).ToArray()),"duplicate feature");
            var wrongOwner=new BoundaryRecord(face.Feature,face.Incidents,face.Incidents[1]);
            Reject(()=>IndependentValidator.Validate(leaves,reg.Records.Select(r=>ReferenceEquals(r,face)?wrongOwner:r).ToArray()),"owner mutation");
            var wrongIncidence=new BoundaryRecord(face.Feature,new[]{leaves[0]},leaves[0]);
            Reject(()=>IndependentValidator.Validate(leaves,reg.Records.Select(r=>ReferenceEquals(r,face)?wrongIncidence:r).ToArray()),"incidence mutation");
            var edge=reg.Records.First(r=>r.Feature.Kind==5);
            Reject(()=>IndependentValidator.Validate(leaves,reg.Records.Where(r=>!ReferenceEquals(r,edge)).ToArray()),"missing edge");
            var vertex=reg.Records.First(r=>r.Feature.Kind==3);
            Reject(()=>IndependentValidator.Validate(leaves,reg.Records.Where(r=>!ReferenceEquals(r,vertex)).ToArray()),"missing vertex");
        }
        static CanonicalKey[] SubdivisionFixture(int seed) {
            var rng=new Random(seed);
            var nodes=new List<CanonicalKey>{Identity.Node(0,0,0,9)};
            for(int step=0;step<3;step++) {
                int i=rng.Next(nodes.Count); var parent=nodes[i]; nodes.RemoveAt(i);
                for(int octant=0;octant<8;octant++)nodes.Add(Identity.Child(parent,octant));
            }
            return nodes.Select(Identity.Leaf).ToArray();
        }
        static int Main(string[] args) {
            try {
                IdentityTests(); var digests=new List<string>();
                for(uint l=5;l<13;l++)for(int axis=0;axis<3;axis++) {
                    var leaves=FaceFixture(l,axis); Fixture(leaves,digests);
                    var records=BoundaryRegistry.Build(leaves,100000).Records;
                    uint plane=1u<<(13-(int)l);
                    Check(records.Count(r=>r.Feature.Kind==7 && r.Feature.A==axis &&
                        r.Feature.Coordinate(axis)==plane && r.Incidents.Length==2)==4,"four shared face tiles");
                    uint edgeAxis=(uint)((axis+1)%3);
                    Check(records.Count(r=>r.Feature.Kind==5 && r.Feature.A==edgeAxis &&
                        r.Feature.Coordinate(axis)==plane &&
                        r.Feature.Coordinate((axis+2)%3)==0 && r.Feature.Coordinate((int)edgeAxis)<plane)==2,
                        "coarse edge split into two segments");
                }
                // Four levels meet along an edge and at corners, including a non-balanced input.
                Fixture(new[]{L(0,0,0,10),L(8,0,0,11),L(8,4,0,12),L(8,4,2,13),
                    L(8,4,4,11),L(8,5,2,13)},digests);
                Fixture(new[]{L(0,0,0,5),L(256,0,0,5),L(0,256,0,5),L(0,0,256,5)},digests);
                Fixture(new[]{L(2047,2047,2047,13)},digests);
                Fixture(Array.Empty<CanonicalKey>(),digests);
                for(int seed=10;seed<18;seed++)Fixture(SubdivisionFixture(seed),digests);
                Mutations();
                string combined=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",digests)))).ToLowerInvariant();
                Console.WriteLine($"PASS fixtures={fixtures} assertions={assertions} expected_rejections={expectedRejections} digest={combined}");
                return 0;
            } catch(Exception e) { Console.Error.WriteLine("FAIL "+e); return 1; }
        }
    }
}
