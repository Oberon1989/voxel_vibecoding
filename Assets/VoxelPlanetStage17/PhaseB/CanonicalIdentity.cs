using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace VoxelPlanetStage17.PhaseB
{
    public enum KeyKind : uint
    {
        Node = 1, Leaf = 2, Vertex = 3, Edge = 4, EdgeSegment = 5,
        Face = 6, FaceTile = 7, SurfaceRoot = 8, Patch = 9, ForestRoot = 11
    }

    // Wire format: eight little-endian uint32 words, in the order below.
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    public readonly struct CanonicalKey : IEquatable<CanonicalKey>, IComparable<CanonicalKey>
    {
        public readonly uint Kind, X, Y, Z, A, Span, Ordinal, Reserved;
        internal CanonicalKey(uint k, uint x, uint y, uint z, uint a, uint s, uint n, uint r = 0)
        { Kind=k; X=x; Y=y; Z=z; A=a; Span=s; Ordinal=n; Reserved=r; }
        public uint At(int i) { switch(i) { case 0:return Kind; case 1:return X; case 2:return Y;
            case 3:return Z; case 4:return A; case 5:return Span; case 6:return Ordinal;
            case 7:return Reserved; default:throw new ArgumentOutOfRangeException(nameof(i)); } }
        public uint Coordinate(int axis) { switch(axis) { case 0:return X; case 1:return Y;
            case 2:return Z; default:throw new ArgumentOutOfRangeException(nameof(axis)); } }
        public int CompareTo(CanonicalKey b) { for(int i=0;i<8;i++) { int c=At(i).CompareTo(b.At(i)); if(c!=0)return c; } return 0; }
        public bool Equals(CanonicalKey b) { return CompareTo(b)==0; }
        public override bool Equals(object b) { return b is CanonicalKey && Equals((CanonicalKey)b); }
        public override int GetHashCode() { unchecked { uint h=2166136261u; for(int i=0;i<8;i++) {
            uint w=At(i); for(int j=0;j<4;j++) { h=(h^(byte)w)*16777619u; w>>=8; } } return (int)h; } }
        public byte[] Serialize() { Identity.Validate(this); var b=new byte[32]; for(int i=0;i<8;i++) {
            uint w=At(i); for(int j=0;j<4;j++) { b[4*i+j]=(byte)w; w>>=8; } } return b; }
        public static CanonicalKey Deserialize(byte[] b) {
            if(b==null || b.Length!=32) throw new ArgumentException("Expected 32 bytes");
            var w=new uint[8]; for(int i=0;i<8;i++) for(int j=0;j<4;j++) w[i]|=(uint)b[4*i+j]<<(8*j);
            var k=new CanonicalKey(w[0],w[1],w[2],w[3],w[4],w[5],w[6],w[7]); Identity.Validate(k); return k;
        }
        public override string ToString() { return $"{Kind}:{X},{Y},{Z}:{A}:{Span}:{Ordinal}:{Reserved}"; }
    }

    public static class Identity
    {
        public const uint Domain=2048, RootSpan=256, MinLevel=5, MaxLevel=13;
        public const uint MaxRootOrdinal=255, MaxPatchOrdinal=1048575;
        static void Require(bool ok, string why) { if(!ok) throw new ArgumentOutOfRangeException(why); }
        public static uint Width(uint level) { Require(level>=MinLevel && level<=MaxLevel,"level"); return 1u << (int)(MaxLevel-level); }
        public static double Meters(uint lattice) { return lattice * 0.5; }
        public static uint WorldToLattice(double meters) {
            double q=(meters+512.0)*2.0;
            Require(!double.IsNaN(q) && q>=0 && q<=Domain && q==Math.Floor(q),"world coordinate");
            return (uint)q;
        }
        public static double LatticeToWorld(uint x) { Require(x<=Domain,"coordinate"); return x*0.5-512.0; }
        static void Box(uint x,uint y,uint z,uint s) {
            Require(s>0 && s<=RootSpan && (s&(s-1))==0,"span");
            Require(x<=Domain-s && y<=Domain-s && z<=Domain-s && x%s==0 && y%s==0 && z%s==0,"box");
        }
        static void Feature(uint x,uint y,uint z,uint axis,uint span, bool face) {
            Require(axis<3 && span>0 && span<=RootSpan && (span&(span-1))==0,"feature span or axis");
            uint[] p={x,y,z}; for(int i=0;i<3;i++) {
                bool extends=face ? i!=(int)axis : i==(int)axis;
                Require(p[i]<=Domain && p[i]%span==0 && (!extends || p[i]<=Domain-span),"feature coordinate");
            }
        }
        static CanonicalKey Make(KeyKind k,uint x,uint y,uint z,uint a=0,uint s=0,uint n=0)
        { return new CanonicalKey((uint)k,x,y,z,a,s,n); }
        public static CanonicalKey Node(uint x,uint y,uint z,uint level) {
            Box(x,y,z,Width(level)); return Make(KeyKind.Node,x,y,z,level);
        }
        public static CanonicalKey Leaf(CanonicalKey node) {
            RequireKind(node,KeyKind.Node); return Make(KeyKind.Leaf,node.X,node.Y,node.Z,node.A);
        }
        public static CanonicalKey ForestRoot(uint x,uint y,uint z) {
            Box(x,y,z,RootSpan); return Make(KeyKind.ForestRoot,x,y,z);
        }
        public static CanonicalKey Child(CanonicalKey node,int octant) {
            RequireKind(node,KeyKind.Node); Require(node.A<MaxLevel && octant>=0 && octant<8,"child");
            uint h=Width(node.A+1);
            return Node(node.X+((octant&1)!=0?h:0),node.Y+((octant&2)!=0?h:0),
                node.Z+((octant&4)!=0?h:0),node.A+1);
        }
        public static CanonicalKey Parent(CanonicalKey node) {
            RequireKind(node,KeyKind.Node); Require(node.A>MinLevel,"parent");
            uint s=Width(node.A-1); return Node(node.X/s*s,node.Y/s*s,node.Z/s*s,node.A-1);
        }
        public static CanonicalKey Vertex(uint x,uint y,uint z) {
            Require(x<=Domain && y<=Domain && z<=Domain,"vertex"); return Make(KeyKind.Vertex,x,y,z);
        }
        public static CanonicalKey Edge(uint x,uint y,uint z,uint axis,uint span,bool segment=false) {
            Feature(x,y,z,axis,span,false); return Make(segment?KeyKind.EdgeSegment:KeyKind.Edge,x,y,z,axis,span);
        }
        public static CanonicalKey Face(uint x,uint y,uint z,uint axis,uint span,bool tile=false) {
            Feature(x,y,z,axis,span,true); return Make(tile?KeyKind.FaceTile:KeyKind.Face,x,y,z,axis,span);
        }
        public static CanonicalKey SurfaceRoot(CanonicalKey segment,uint ordinal) {
            RequireKind(segment,KeyKind.EdgeSegment); Require(ordinal<=MaxRootOrdinal,"root ordinal");
            return Make(KeyKind.SurfaceRoot,segment.X,segment.Y,segment.Z,segment.A,segment.Span,ordinal);
        }
        public static CanonicalKey Patch(CanonicalKey leaf,uint ordinal) {
            RequireKind(leaf,KeyKind.Leaf); Require(ordinal<=MaxPatchOrdinal,"patch ordinal");
            return Make(KeyKind.Patch,leaf.X,leaf.Y,leaf.Z,leaf.A,0,ordinal);
        }
        public static void RequireKind(CanonicalKey k,KeyKind kind) { Validate(k); Require(k.Kind==(uint)kind,"key kind"); }
        public static void Validate(CanonicalKey k) {
            CanonicalKey v;
            switch((KeyKind)k.Kind) {
                case KeyKind.Node: v=Node(k.X,k.Y,k.Z,k.A); break;
                case KeyKind.Leaf: Box(k.X,k.Y,k.Z,Width(k.A)); v=Make(KeyKind.Leaf,k.X,k.Y,k.Z,k.A); break;
                case KeyKind.ForestRoot: v=ForestRoot(k.X,k.Y,k.Z); break;
                case KeyKind.Vertex: v=Vertex(k.X,k.Y,k.Z); break;
                case KeyKind.Edge: v=Edge(k.X,k.Y,k.Z,k.A,k.Span); break;
                case KeyKind.EdgeSegment: v=Edge(k.X,k.Y,k.Z,k.A,k.Span,true); break;
                case KeyKind.Face: v=Face(k.X,k.Y,k.Z,k.A,k.Span); break;
                case KeyKind.FaceTile: v=Face(k.X,k.Y,k.Z,k.A,k.Span,true); break;
                case KeyKind.SurfaceRoot:
                    Require(k.Ordinal<=MaxRootOrdinal,"root ordinal"); Feature(k.X,k.Y,k.Z,k.A,k.Span,false);
                    v=Make(KeyKind.SurfaceRoot,k.X,k.Y,k.Z,k.A,k.Span,k.Ordinal); break;
                case KeyKind.Patch:
                    Box(k.X,k.Y,k.Z,Width(k.A)); Require(k.Ordinal<=MaxPatchOrdinal,"patch ordinal");
                    v=Make(KeyKind.Patch,k.X,k.Y,k.Z,k.A,0,k.Ordinal); break;
                default: throw new ArgumentOutOfRangeException("unknown key kind");
            }
            if(v.CompareTo(k)!=0) throw new ArgumentException("Noncanonical reserved fields");
        }
    }

    // Two consecutive 32-byte keys. Owner is an incident leaf, chosen by the registry.
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    public readonly struct Ownership
    {
        public readonly CanonicalKey Feature, Owner;
        public Ownership(CanonicalKey feature,CanonicalKey owner) { Feature=feature; Owner=owner; }
        public byte[] Serialize() {
            var a=Feature.Serialize(); var b=Owner.Serialize(); var result=new byte[64];
            Array.Copy(a,0,result,0,32); Array.Copy(b,0,result,32,32); return result;
        }
    }
}
