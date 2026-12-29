using System;

namespace VoxelPlanetStage17.PhaseB
{
    public readonly struct NodeKey : IEquatable<NodeKey>, IComparable<NodeKey>
    {
        readonly CanonicalKey value;
        public NodeKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Node); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Node); return value; } }
        public bool Equals(NodeKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is NodeKey && Equals((NodeKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(NodeKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct LatticeVertexKey : IEquatable<LatticeVertexKey>, IComparable<LatticeVertexKey>
    {
        readonly CanonicalKey value;
        public LatticeVertexKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Vertex); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Vertex); return value; } }
        public bool Equals(LatticeVertexKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is LatticeVertexKey && Equals((LatticeVertexKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(LatticeVertexKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct CanonicalEdgeKey : IEquatable<CanonicalEdgeKey>, IComparable<CanonicalEdgeKey>
    {
        readonly CanonicalKey value;
        public CanonicalEdgeKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Edge); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Edge); return value; } }
        public bool Equals(CanonicalEdgeKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is CanonicalEdgeKey && Equals((CanonicalEdgeKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(CanonicalEdgeKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct EdgeSegmentKey : IEquatable<EdgeSegmentKey>, IComparable<EdgeSegmentKey>
    {
        readonly CanonicalKey value;
        public EdgeSegmentKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.EdgeSegment); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.EdgeSegment); return value; } }
        public bool Equals(EdgeSegmentKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is EdgeSegmentKey && Equals((EdgeSegmentKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(EdgeSegmentKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct CanonicalFaceKey : IEquatable<CanonicalFaceKey>, IComparable<CanonicalFaceKey>
    {
        readonly CanonicalKey value;
        public CanonicalFaceKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Face); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Face); return value; } }
        public bool Equals(CanonicalFaceKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is CanonicalFaceKey && Equals((CanonicalFaceKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(CanonicalFaceKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct FaceTileKey : IEquatable<FaceTileKey>, IComparable<FaceTileKey>
    {
        readonly CanonicalKey value;
        public FaceTileKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.FaceTile); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.FaceTile); return value; } }
        public bool Equals(FaceTileKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is FaceTileKey && Equals((FaceTileKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(FaceTileKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct SurfaceRootKey : IEquatable<SurfaceRootKey>, IComparable<SurfaceRootKey>
    {
        readonly CanonicalKey value;
        public SurfaceRootKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.SurfaceRoot); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.SurfaceRoot); return value; } }
        public bool Equals(SurfaceRootKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is SurfaceRootKey && Equals((SurfaceRootKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(SurfaceRootKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct ForestRootKey : IEquatable<ForestRootKey>, IComparable<ForestRootKey>
    {
        readonly CanonicalKey value;
        public ForestRootKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.ForestRoot); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.ForestRoot); return value; } }
        public bool Equals(ForestRootKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is ForestRootKey && Equals((ForestRootKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(ForestRootKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct LeafKey : IEquatable<LeafKey>, IComparable<LeafKey>
    {
        readonly CanonicalKey value;
        public LeafKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Leaf); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Leaf); return value; } }
        public bool Equals(LeafKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is LeafKey && Equals((LeafKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(LeafKey other) { return Value.CompareTo(other.Value); }
    }
    public readonly struct PatchKey : IEquatable<PatchKey>, IComparable<PatchKey>
    {
        readonly CanonicalKey value;
        public PatchKey(CanonicalKey key) { Identity.RequireKind(key,KeyKind.Patch); value=key; }
        public CanonicalKey Value { get { Identity.RequireKind(value,KeyKind.Patch); return value; } }
        public bool Equals(PatchKey other) { return Value.Equals(other.Value); }
        public override bool Equals(object other) { return other is PatchKey && Equals((PatchKey)other); }
        public override int GetHashCode() { return Value.GetHashCode(); }
        public int CompareTo(PatchKey other) { return Value.CompareTo(other.Value); }
    }
}
