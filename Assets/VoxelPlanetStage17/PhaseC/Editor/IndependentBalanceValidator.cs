using System;
using System.Collections.Generic;

namespace VoxelPlanetStage17.PhaseC
{
    public static class IndependentBalanceValidator
    {
        public sealed class Summary
        {
            public long faceViolations,edgeViolations,cornerViolations;
            public int maxLevelGap;
            public long Violations { get { return faceViolations+edgeViolations+cornerViolations; } }
        }
        // Brute-force closed-box adjacency. No GPU neighbor records are consumed.
        public static Summary Validate(StageCNode[] nodes)
        {
            var leaves=new List<StageCNode>();
            foreach(var n in nodes)if(n.Child==uint.MaxValue)leaves.Add(n);
            var s=new Summary();
            for(int i=0;i<leaves.Count;i++)for(int j=0;j<i;j++) {
                var a=leaves[i]; var b=leaves[j];
                int gap=Math.Abs((int)a.Level-(int)b.Level);
                if(gap<=1)continue;
                uint aw=1u<<(13-(int)a.Level),bw=1u<<(13-(int)b.Level);
                if(a.X+aw<b.X || b.X+bw<a.X || a.Y+aw<b.Y || b.Y+bw<a.Y || a.Z+aw<b.Z || b.Z+bw<a.Z)continue;
                int fixedAxes=0;
                if(a.X+aw==b.X || b.X+bw==a.X)fixedAxes++;
                if(a.Y+aw==b.Y || b.Y+bw==a.Y)fixedAxes++;
                if(a.Z+aw==b.Z || b.Z+bw==a.Z)fixedAxes++;
                if(fixedAxes==0)throw new InvalidOperationException("Overlapping leaves");
                if(fixedAxes==1)s.faceViolations++;
                else if(fixedAxes==2)s.edgeViolations++;
                else s.cornerViolations++;
                s.maxLevelGap=Math.Max(s.maxLevelGap,gap);
            }
            return s;
        }
    }
}
