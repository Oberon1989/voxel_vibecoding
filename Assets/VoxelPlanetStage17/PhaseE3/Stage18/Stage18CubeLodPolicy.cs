using System;

namespace VoxelPlanetStage17.Stage18
{
    public enum Stage18SpatialLodPolicyMode { Radial=0, Cubic=1 }

    // Stage 18 nested axis-aligned cubic LOD zones for the L5..L14 octree.
    // One lattice unit is 0.25 m; L14 width is 1 unit (0.25 m), L13 width is
    // 2 units (0.5 m). Fixed-point ownership uses 1/1024 lattice unit.
    public sealed class Stage18CubeLodPolicy
    {
        public const int FirstLevel=6, LastLevel=14, MinLevel=5, FixedScale=1024;
        public const int UniformHalfExtent=32768;
        readonly int[] halfExtentLattice=new int[15];
        public int HysteresisCells { get; private set; }
        public bool UniformControl { get; private set; }

        Stage18CubeLodPolicy(int[] extents,int hysteresisCells,bool uniformControl)
        {
            for(int l=FirstLevel;l<=LastLevel;l++) {
                uint w=1u<<(14-l);
                if(extents[l]<0 || extents[l]%checked((int)w)!=0)
                    throw new ArgumentException("Zone half extent for L"+l+" must be a non-negative multiple of "+w+" lattice units");
                if(l<LastLevel && extents[l]<extents[l+1])
                    throw new ArgumentException("Cubic zones must be nested: L"+l+" half extent is smaller than L"+(l+1));
                halfExtentLattice[l]=extents[l];
            }
            if(hysteresisCells<0 || hysteresisCells>4)throw new ArgumentException("Invalid cubic hysteresis");
            HysteresisCells=hysteresisCells;UniformControl=uniformControl;
        }

        // Default adaptive policy: every local zone half extent is 32 target cells.
        // L6 covers the full domain from any in-domain player; L7..L14 halve each
        // step. World half extents: L6 2048, L7 1024, ..., L13 16, L14 8 m.
        public static Stage18CubeLodPolicy Default()
        {
            var extents=new int[15];
            for(int l=FirstLevel;l<=LastLevel;l++)extents[l]=32*checked((int)(1u<<(14-l)));
            extents[FirstLevel]=UniformHalfExtent;
            return new Stage18CubeLodPolicy(extents,1,false);
        }

        public static Stage18CubeLodPolicy FromLatticeExtents(int[] extents,int hysteresisCells)
        {
            if(extents==null || extents.Length<15)throw new ArgumentException("Extents table needs 15 entries");
            return new Stage18CubeLodPolicy((int[])extents.Clone(),hysteresisCells,false);
        }

        // Same tree as Uniform(level): split to levels 5..level everywhere.
        // L15 and above are explicitly unsupported and rejected here.
        public static Stage18CubeLodPolicy Uniform(int level)
        {
            if(level<MinLevel || level>LastLevel)
                throw new ArgumentOutOfRangeException(nameof(level),"Unsupported Stage18 LOD level L"+level+"; supported L5..L14, L15 is out of scope");
            var extents=new int[15];
            for(int l=FirstLevel;l<=level;l++)extents[l]=UniformHalfExtent;
            return new Stage18CubeLodPolicy(extents,0,true);
        }

        public int HalfExtentLattice(int level)
        {
            if(level<MinLevel || level>LastLevel)return 0;
            return halfExtentLattice[level];
        }
        public double HalfExtentWorld(int level) { return HalfExtentLattice(level)*0.25; }
        public double CellWorldSize(int level) { return Math.Pow(2.0,14-level)*0.25; }
        public int[] HalfExtentTable() { return (int[])halfExtentLattice.Clone(); }

        public static int FixedCoordinate(double world)
        {
            double v=world*4.0*FixedScale;
            v=Math.Round(v,MidpointRounding.AwayFromZero);
            if(v>8388608.0)return 8388608;
            if(v<-8388608.0)return -8388608;
            return (int)v;
        }
        public static int[] PlayerFixed(UnityEngine.Vector3 p)
        {
            return new[]{FixedCoordinate(p.x),FixedCoordinate(p.y),FixedCoordinate(p.z)};
        }
        public static void VerifyLevelRepresentation(){
            if(LastLevel!=14)throw new InvalidOperationException("Stage18 max level must be L14");
            for(int l=MinLevel;l<=LastLevel;l++){
                uint w=1u<<(14-l);
                double cell=w*0.25;
                if(l==13 && Math.Abs(cell-0.5)>1e-12)throw new InvalidOperationException("L13 cell width must be 0.5 m");
                if(l==14 && Math.Abs(cell-0.25)>1e-12)throw new InvalidOperationException("L14 cell width must be 0.25 m");
            }
        }
    }
}
