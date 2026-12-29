using System;
using UnityEngine;
using VoxelPlanetStage17.PhaseB;

namespace VoxelPlanetStage17.PhaseC
{
    [Serializable]
    public sealed class PlayerLodPolicy
    {
        // The Phase B lattice covers [-512, 512] on each world axis.
        public const double WorldMinimum=-512.0, LatticeMetres=0.5;
        public static double CellMetres(int level)
        { return Identity.Meters(Identity.Width(checked((uint)level))); }
        public static double LatticeToWorld(uint coordinate)
        { return Identity.LatticeToWorld(coordinate); }
        readonly float[] thresholds;
        public float Hysteresis { get; private set; }
        // Entry radii for L6 through L13, in metres.
        public PlayerLodPolicy(float[] radii,float hysteresis)
        {
            if(radii==null || radii.Length!=8 || !Finite(hysteresis) || hysteresis<0 || hysteresis>100000)
                throw new ArgumentException("Invalid LOD policy");
            thresholds=(float[])radii.Clone();
            for(int i=0;i<8;i++) {
                if(!Finite(thresholds[i]) || thresholds[i]<=0 || thresholds[i]>100000 ||
                   (i>0 && thresholds[i]>=thresholds[i-1]))throw new ArgumentException("Radii must be finite and decreasing");
            }
            Hysteresis=hysteresis;
        }
        static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
        internal float[] CopyThresholds() { return (float[])thresholds.Clone(); }
        internal bool SameSettings(PlayerLodPolicy other)
        {
            if(other==null || Hysteresis!=other.Hysteresis)return false;
            for(int i=0;i<8;i++)if(thresholds[i]!=other.thresholds[i])return false;
            return true;
        }
        public float RadiusForLevel(int level)
        {
            if(level<6 || level>13)throw new ArgumentOutOfRangeException(nameof(level));
            return thresholds[level-6];
        }
        public static PlayerLodPolicy Default()
        { return new PlayerLodPolicy(new float[]{6400,3200,1600,800,400,200,100,50},5); }
    }

    public sealed class StageCAdaptiveLod
    {
        readonly StageCHierarchyGpu tree;
        readonly StageCNeighborsGpu neighbors;
        readonly StageCStatsGpu stats;
        public StageCAdaptiveLod(StageCHierarchyGpu tree,StageCNeighborsGpu neighbors,StageCStatsGpu stats=null)
        { this.tree=tree??throw new ArgumentNullException(nameof(tree)); this.neighbors=neighbors??throw new ArgumentNullException(nameof(neighbors)); this.stats=stats; }
        // All selection, balancing and history publication remain on the GPU.
        public void Update(Vector3 player,PlayerLodPolicy policy,bool reverse=false)
        {
            tree.BuildPlayer(player,policy,reverse);
            neighbors.Balance(reverse);
            if(stats!=null)stats.Measure();
            tree.CommitPlayerState();
        }
    }
}
