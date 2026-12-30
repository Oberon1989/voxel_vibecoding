using System;

namespace VoxelPlanetStage17.PhaseC
{
    public enum SpatialLodPolicyMode { Radial=0, Cubic=1 }

    // Nested axis-aligned cubic LOD zones for the C4 octree. All ownership
    // decisions use integer centered-lattice fixed point (1/1024 lattice) in the
    // GPU classifier. The half extents are stored in lattice units and must be
    // multiples of the target level cell width (dyadic octree alignment).
    public sealed class CubeLodPolicy
    {
        public const int FirstLevel=6, LastLevel=13, FixedScale=1024;
        // Uniform control uses a half extent that covers the full 1024 m domain
        // from any clamped player position.
        const int UniformHalfExtent=32768;
        readonly int[] halfExtentLattice=new int[14];
        public int HysteresisCells { get; private set; }
        public bool UniformControl { get; private set; }

        CubeLodPolicy(int[] extents,int hysteresisCells,bool uniformControl)
        {
            for(int l=FirstLevel;l<=LastLevel;l++) {
                uint w=1u<<(13-l);
                if(extents[l]<0 || extents[l]%checked((int)w)!=0)
                    throw new ArgumentException("Zone half extent for L"+l+" must be a non-negative multiple of "+w+" lattice units");
                if(l<LastLevel && extents[l]<extents[l+1])
                    throw new ArgumentException("Cubic zones must be nested: L"+l+" half extent is smaller than L"+(l+1));
                halfExtentLattice[l]=extents[l];
            }
            if(hysteresisCells<0 || hysteresisCells>4)throw new ArgumentException("Invalid cubic hysteresis");
            HysteresisCells=hysteresisCells;UniformControl=uniformControl;
        }

        // Default adaptive policy: every zone half extent is 32 target cells, so
        // each nested zone doubles in world size per level. World half extents:
        // L6 2048, L7 1024, L8 512, L9 256, L10 128, L11 64, L12 32, L13 16 m.
        // L6 is the global base level (covers the domain from any in-domain player).
        public static CubeLodPolicy Default()
        {
            var extents=new int[14];
            for(int l=FirstLevel;l<=LastLevel;l++)extents[l]=32*checked((int)(1u<<(13-l)));
            extents[FirstLevel]=UniformHalfExtent; // global base level
            return new CubeLodPolicy(extents,1,false);
        }

        // Explicit table in lattice-unit half extents (diagnostic override).
        public static CubeLodPolicy FromLatticeExtents(int[] extents,int hysteresisCells)
        {
            if(extents==null || extents.Length<14)throw new ArgumentException("Extents table needs 14 entries");
            return new CubeLodPolicy((int[])extents.Clone(),hysteresisCells,false);
        }

        // Same tree as Uniform(level): split to levels 6..level everywhere.
        public static CubeLodPolicy Uniform(int level)
        {
            if(level<5 || level>13)throw new ArgumentOutOfRangeException(nameof(level));
            var extents=new int[14];
            for(int l=FirstLevel;l<=level;l++)extents[l]=UniformHalfExtent;
            return new CubeLodPolicy(extents,0,true);
        }

        public int HalfExtentLattice(int level)
        {
            if(level<FirstLevel || level>LastLevel)return 0;
            return halfExtentLattice[level];
        }
        public double HalfExtentWorld(int level) { return HalfExtentLattice(level)*0.5; }
        public double CellWorldSize(int level) { return Math.Pow(2.0,12-level); }
        public int[] HalfExtentTable() { return (int[])halfExtentLattice.Clone(); }
        public bool SameSettings(CubeLodPolicy other)
        {
            if(other==null || HysteresisCells!=other.HysteresisCells || UniformControl!=other.UniformControl)return false;
            for(int l=FirstLevel;l<=LastLevel;l++)if(halfExtentLattice[l]!=other.halfExtentLattice[l])return false;
            return true;
        }
        // Deterministic integer conversion of world coordinates to centered-lattice
        // fixed point. Inputs are clamped to a range far outside every zone.
        public static int FixedCoordinate(double world)
        {
            double v=world*2.0*FixedScale;
            v=Math.Round(v,MidpointRounding.AwayFromZero);
            if(v>8388608.0)return 8388608;
            if(v<-8388608.0)return -8388608;
            return (int)v;
        }
        public static int[] PlayerFixed(UnityEngine.Vector3 p)
        {
            return new[]{FixedCoordinate(p.x),FixedCoordinate(p.y),FixedCoordinate(p.z)};
        }
    }
}
