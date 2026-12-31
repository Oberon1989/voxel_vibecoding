using System;

namespace VoxelPlanetStage17.Stage18
{
    // Stage 18 radial control policy. Cubic-zone ownership remains the production
    // policy; this type supplies entry radii for the historical radial control.
    [Serializable]
    public sealed class Stage18PlayerLodPolicy
    {
        readonly float[] thresholds;
        public float Hysteresis { get; private set; }
        public Stage18PlayerLodPolicy(float[] radii,float hysteresis)
        {
            if(radii==null || radii.Length!=9 || !Finite(hysteresis) || hysteresis<0 || hysteresis>100000)
                throw new ArgumentException("Invalid LOD policy");
            thresholds=(float[])radii.Clone();
            for(int i=0;i<9;i++) {
                if(!Finite(thresholds[i]) || thresholds[i]<=0 || thresholds[i]>100000 ||
                   (i>0 && thresholds[i]>=thresholds[i-1]))throw new ArgumentException("Radii must be finite and decreasing");
            }
            Hysteresis=hysteresis;
        }
        static bool Finite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
        internal float[] CopyThresholds() { var r=new float[16];Array.Copy(thresholds,r,thresholds.Length);return r; }
        public float RadiusForLevel(int level)
        {
            if(level<6 || level>14)throw new ArgumentOutOfRangeException(nameof(level));
            return thresholds[level-6];
        }
        public static Stage18PlayerLodPolicy Default()
        { return new Stage18PlayerLodPolicy(new float[]{6400,3200,1600,800,400,200,100,50,25},5); }
    }
}
