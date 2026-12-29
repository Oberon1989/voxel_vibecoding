using System;
using System.Collections.Generic;

namespace VoxelPlanetStage17.PhaseC
{
    // Checks the exported tree using integer partition arithmetic, without the GPU
    // neighbor or key construction code. Every node must be reachable exactly once.
    public static class IndependentHierarchyValidator
    {
        public sealed class Summary
        {
            public int nodes, leaves;
            public int[] leavesByLevel=new int[9];
            public ulong latticeVolume;
        }
        static void Check(bool ok,string message)
        { if(!ok)throw new InvalidOperationException(message); }
        public static Summary Validate(StageCNode[] nodes)
        {
            Check(nodes!=null && nodes.Length>=512,"Missing roots");
            var seen=new bool[nodes.Length]; var roots=new bool[512];
            var work=new Stack<int>(); var result=new Summary { nodes=nodes.Length };
            for(int i=0;i<512;i++) {
                var n=nodes[i];
                Check(n.Level==5 && n.Parent==uint.MaxValue,"Root level or parent");
                Check(n.X%256==0 && n.Y%256==0 && n.Z%256==0 &&
                      n.X<2048 && n.Y<2048 && n.Z<2048,"Root bounds");
                int root=(int)((n.X/256)*64+(n.Y/256)*8+n.Z/256);
                Check(!roots[root],"Duplicate root"); roots[root]=true;
                seen[i]=true; work.Push(i);
            }
            while(work.Count>0) {
                int index=work.Pop(); var n=nodes[index];
                Check(n.Level>=5 && n.Level<=13,"Invalid level");
                uint width=1u<<(13-(int)n.Level);
                Check(n.X%width==0 && n.Y%width==0 && n.Z%width==0 &&
                    n.X<=2048-width && n.Y<=2048-width && n.Z<=2048-width,"Node bounds");
                Check(n.Flags==0 && n.Reserved==0,"Unexpected node flags");
                if(n.Child==uint.MaxValue) {
                    result.leaves++; result.leavesByLevel[n.Level-5]++;
                    result.latticeVolume+=(ulong)width*width*width;
                } else {
                    Check(n.Level<13 && n.Child>=512 && n.Child<=(uint)nodes.Length-8,"Child range");
                    uint half=width/2;
                    for(uint c=0;c<8;c++) {
                        int j=(int)(n.Child+c); var child=nodes[j];
                        Check(!seen[j],"Duplicate child or cycle"); seen[j]=true;
                        Check(child.Parent==(uint)index && child.Level==n.Level+1,"Parent or level");
                        Check(child.X==n.X+(c%2)*half && child.Y==n.Y+((c/2)%2)*half &&
                              child.Z==n.Z+(c/4)*half,"Child bounds or octant");
                        work.Push(j);
                    }
                }
            }
            foreach(bool b in seen)Check(b,"Unreachable node");
            Check(result.latticeVolume==2048UL*2048UL*2048UL,"Volume coverage");
            return result;
        }
    }
}
