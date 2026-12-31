using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetStage17.Stage18
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,Pack=4)]
    public struct Stage18Node
    {
        public uint X,Y,Z,Level,Child,Parent,Flags,Reserved;
    }
    [Serializable] public sealed class Stage18CubeZoneInfo
    {
        public int level,desiredLod;
        public double halfExtentLattice,halfExtentWorld,cellsPerHalfExtent,worldCellSize;
        public double minWorldX,minWorldY,minWorldZ,maxWorldX,maxWorldY,maxWorldZ;
        public int nodesIntersecting,nodesFullyInside,nodesCrossingBoundary;
    }
    [Serializable] public sealed class Stage18CubeNeighborStats
    {
        public int facePairs,edgePairs,cornerPairs;
        public int faceBalanceViolations,edgeBalanceViolations,cornerBalanceViolations;
        public int totalBalanceViolations,totalUnorderedPairs,directedContacts,l12L13Pairs,l13L14Pairs;
        public int maxObservedLodDifference;
        public bool balanced2to1;
    }
    [Serializable] public sealed class Stage18CubeCapacityStats
    {
        public int nodeBufferUsage,publishedNodeCount,nodeCapacity,nodeHighWater,nodeHeadroom;
        public int leafBufferUsage,leafHighWater,leafCapacity,leafHeadroom;
        public int surfaceBufferUsage,indexBufferUsage,surfaceCapacity,indexCapacity;
        public long hierarchyAllocatedBytes,hierarchyPeakBytes,meshAllocatedBytes,meshPeakBytes,totalPeakBytes,budgetBytes,budgetHeadroomBytes;
        public int growthEvents;
        public bool refineCapacityRejected;
        public int refineRestoreCount;
        public string capacityRejections="";
    }
    [Serializable] public sealed class Stage18CubeLodDiagnostics
    {
        public string test,runMode;
        public int step,processId;
        public string spatialPolicy;
        public Vector3 playerPosition;
        public bool uniformControl;
        public int cubicHysteresisCells;
        public Stage18CubeZoneInfo[] zones=new Stage18CubeZoneInfo[0];
        public int[] leafCountPerLod=new int[10];
        public int[] internalCountPerLod=new int[10];
        public int refinementCount,coarseningCount,balancePropagationCount;
        public int maxObservedLodDifference;
        public Stage18CubeNeighborStats neighbors=new Stage18CubeNeighborStats();
        public Stage18CubeCapacityStats capacity=new Stage18CubeCapacityStats();
        public Stage18Validator.Result validation;
        public int inwardFacingTriangles,degenerateTriangles,duplicateTriangles,invalidVertexIndices;
        public bool cpuValidationExecuted,cpuGpuDiagMatch;
        public int cpuLeafCount,cpuFacePairs,cpuEdgePairs,cpuCornerPairs;
        public int cpuFaceBalanceViolations,cpuEdgeBalanceViolations,cpuCornerBalanceViolations;
        public int cpuMaxLodDifference,cpuL12L13Pairs,cpuL13L14Pairs;
        public bool cpuBalanced2to1;
    }

    public sealed class Stage18CubeLodGpuDiagnostics : IDisposable
    {
        readonly ComputeShader shader;
        readonly int resetKernel,analyzeKernel;
        readonly ComputeBuffer diag,zoneHalf;
        public Stage18CubeLodGpuDiagnostics(ComputeShader source)
        {
            shader=source??throw new ArgumentNullException(nameof(source));
            resetKernel=shader.FindKernel("ResetDiag");analyzeKernel=shader.FindKernel("AnalyzeNodes");
            diag=new ComputeBuffer(96,4);zoneHalf=new ComputeBuffer(15,4);zoneHalf.SetData(new int[15]);
        }
        public IEnumerator Run(ComputeBuffer nodes,ComputeBuffer treeState,int nodeCapacity,int nodeCount,
            Stage18SpatialLodPolicyMode policy,Stage18CubeLodPolicy cube,Vector3 player,Action<uint[]> done)
        {
            shader.SetBuffer(resetKernel,"_Diag",diag);
            shader.SetBuffer(analyzeKernel,"_Nodes",nodes);
            shader.SetBuffer(analyzeKernel,"_TreeState",treeState);
            shader.SetBuffer(analyzeKernel,"_ZoneHalf",zoneHalf);
            shader.SetBuffer(analyzeKernel,"_Diag",diag);
            shader.SetInt("_Capacity",nodeCapacity);
            shader.SetInt("_PolicyMode",policy==Stage18SpatialLodPolicyMode.Cubic?1:0);
            if(cube!=null){zoneHalf.SetData(cube.HalfExtentTable());shader.SetInts("_PlayerFixed",Stage18CubeLodPolicy.PlayerFixed(player));}
            else shader.SetInts("_PlayerFixed",0,0,0);
            shader.Dispatch(resetKernel,1,1,1);
            int totalGroups=nodeCount<=0?0:checked((nodeCount+255)/256);
            const int chunk=4096;
            for(int g=0;g<totalGroups;g+=chunk){
                shader.SetInt("_DispatchBase",checked(g*256));
                shader.Dispatch(analyzeKernel,Math.Min(chunk,totalGroups-g),1,1);
            }
            var read=AsyncGPUReadback.Request(diag);
            while(!read.done)yield return null;
            if(read.hasError){done(null);yield break;}
            var data=read.GetData<uint>();var result=new uint[96];
            for(int i=0;i<96;i++)result[i]=data[i];
            done(result);
        }
        public void Dispose(){diag.Dispose();zoneHalf.Dispose();}
    }

    public static class Stage18CubeLodDiagnosticsUtil
    {
        static uint Width(uint level){return 1u<<(int)(14u-level);}

        public static Stage18CubeZoneInfo[] BuildZones(Stage18CubeLodPolicy cube,Vector3 player,uint[] gpuWords)
        {
            var zones=new Stage18CubeZoneInfo[9];
            for(int z=0;z<9;z++){
                int level=Stage18CubeLodPolicy.FirstLevel+z;
                int H=cube!=null?cube.HalfExtentLattice(level):0;
                double hw=H*0.25;
                uint w=Width((uint)level);
                var zone=new Stage18CubeZoneInfo{level=level,desiredLod=level,halfExtentLattice=H,halfExtentWorld=hw,
                    cellsPerHalfExtent=w>0?(double)H/w:0.0,worldCellSize=w*0.25};
                if(cube!=null && H>0){
                    zone.minWorldX=player.x-hw;zone.maxWorldX=player.x+hw;
                    zone.minWorldY=player.y-hw;zone.maxWorldY=player.y+hw;
                    zone.minWorldZ=player.z-hw;zone.maxWorldZ=player.z+hw;
                }
                if(gpuWords!=null && gpuWords.Length>=96){
                    zone.nodesIntersecting=checked((int)gpuWords[48+3*z]);
                    zone.nodesFullyInside=checked((int)gpuWords[48+3*z+1]);
                    zone.nodesCrossingBoundary=checked((int)gpuWords[48+3*z+2]);
                }
                zones[z]=zone;
            }
            return zones;
        }

        public static void ApplyGpuWords(Stage18CubeLodDiagnostics d,uint[] words)
        {
            if(words==null || words.Length<96)return;
            d.leafCountPerLod=new int[10];d.internalCountPerLod=new int[10];
            for(int i=0;i<10;i++){d.leafCountPerLod[i]=checked((int)words[2+i]);d.internalCountPerLod[i]=checked((int)words[12+i]);}
            var n=new Stage18CubeNeighborStats{
                facePairs=checked((int)words[22]),edgePairs=checked((int)words[23]),cornerPairs=checked((int)words[24]),
                faceBalanceViolations=checked((int)words[25]),edgeBalanceViolations=checked((int)words[26]),cornerBalanceViolations=checked((int)words[27]),
                directedContacts=checked((int)words[29]),totalUnorderedPairs=checked((int)words[30]),
                l12L13Pairs=checked((int)words[31]),l13L14Pairs=checked((int)words[28])};
            int maxDiff=0;
            for(int i=9;i>=0;i--)if(words[32+i]!=0u){maxDiff=i;break;}
            n.maxObservedLodDifference=maxDiff;
            n.totalBalanceViolations=n.faceBalanceViolations+n.edgeBalanceViolations+n.cornerBalanceViolations;
            n.balanced2to1=n.totalBalanceViolations==0 && words[0]==0u;
            d.neighbors=n;d.maxObservedLodDifference=maxDiff;
        }

        public static void CpuValidate(Stage18CubeLodDiagnostics d,Stage18Node[] nodes,int nodeCount,int nodeCapacity)
        {
            d.cpuValidationExecuted=true;
            if(nodes==null || nodeCount<=0 || nodeCount>nodes.Length || nodeCount>nodeCapacity)return;
            int count=Math.Min(nodeCount,nodes.Length);
            int[] leafCounts=new int[10];int[] internalCounts=new int[10];
            int face=0,edge=0,corner=0,fv=0,ev=0,cv=0,maxDiff=0,directed=0,cpuLeaves=0,l12l13=0,l13l14=0;
            Func<int,int,int,uint> findLeaf=(qx,qy,qz)=>{
                if(qx<0||qy<0||qz<0||qx>=8192||qy>=8192||qz>=8192)return uint.MaxValue;
                uint index=(uint)((qx/1024)*64+(qy/1024)*8+qz/1024);
                for(int depth=0;depth<=9;depth++){
                    if(index>=count || index>=nodeCapacity)return uint.MaxValue;
                    var n=nodes[index];
                    if(n.Level<5||n.Level>14)return uint.MaxValue;
                    if(n.Child==uint.MaxValue)return index;
                    if(n.Level>=14||n.Child>count-8)return uint.MaxValue;
                    uint half=Width(n.Level);
                    uint mx=2*n.X+half,my=2*n.Y+half,mz=2*n.Z+half;
                    uint child=(uint)((qx>=mx?1:0)|(qy>=my?2:0)|(qz>=mz?4:0));
                    index=n.Child+child;
                }
                return uint.MaxValue;
            };
            for(int i=0;i<count;i++){
                var n=nodes[i];
                if(n.Level<5||n.Level>14)continue;
                if(n.Child==uint.MaxValue){leafCounts[n.Level-5]++;cpuLeaves++;}else internalCounts[n.Level-5]++;
            }
            uint[] seen=new uint[26];
            for(int i=0;i<count;i++){
                var n=nodes[i];
                if(n.Level<5||n.Level>14||n.Child!=uint.MaxValue)continue;
                int found=0;
                uint w=Width(n.Level);
                for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)for(int dz=-1;dz<=1;dz++){
                    if(dx==0&&dy==0&&dz==0)continue;
                    int qx=dx<0?(int)(2*n.X)-1:(dx>0?(int)(2*(n.X+w))+1:(int)(2*n.X+w));
                    int qy=dy<0?(int)(2*n.Y)-1:(dy>0?(int)(2*(n.Y+w))+1:(int)(2*n.Y+w));
                    int qz=dz<0?(int)(2*n.Z)-1:(dz>0?(int)(2*(n.Z+w))+1:(int)(2*n.Z+w));
                    uint other=findLeaf(qx,qy,qz);
                    if(other==uint.MaxValue || other==(uint)i)continue;
                    bool dup=false;
                    for(int k=0;k<found;k++)if(seen[k]==other){dup=true;break;}
                    if(dup)continue;
                    seen[found++]=other;
                    if((uint)i>=other)continue;
                    var b=nodes[other];
                    if(b.Level<5||b.Level>14||b.Child!=uint.MaxValue)continue;
                    long loX=Math.Max(n.X,b.X),loY=Math.Max(n.Y,b.Y),loZ=Math.Max(n.Z,b.Z);
                    long hiX=Math.Min((long)n.X+Width(n.Level),(long)b.X+Width(b.Level));
                    long hiY=Math.Min((long)n.Y+Width(n.Level),(long)b.Y+Width(b.Level));
                    long hiZ=Math.Min((long)n.Z+Width(n.Level),(long)b.Z+Width(b.Level));
                    if(hiX<loX||hiY<loY||hiZ<loZ)continue;
                    int fixedCount=(hiX==loX?1:0)+(hiY==loY?1:0)+(hiZ==loZ?1:0);
                    if(fixedCount<1||fixedCount>3)continue;
                    int diff=Math.Abs((int)n.Level-(int)b.Level);
                    if((n.Level==12&&b.Level==13)||(n.Level==13&&b.Level==12))l12l13++;
                    if((n.Level==13&&b.Level==14)||(n.Level==14&&b.Level==13))l13l14++;
                    if(diff>maxDiff)maxDiff=diff;
                    if(fixedCount==1){face++;if(diff>1)fv++;}
                    else if(fixedCount==2){edge++;if(diff>1)ev++;}
                    else{corner++;if(diff>1)cv++;}
                }
                directed+=found;
            }
            d.cpuLeafCount=cpuLeaves;
            d.cpuFacePairs=face;d.cpuEdgePairs=edge;d.cpuCornerPairs=corner;
            d.cpuFaceBalanceViolations=fv;d.cpuEdgeBalanceViolations=ev;d.cpuCornerBalanceViolations=cv;
            d.cpuMaxLodDifference=maxDiff;
            d.cpuL12L13Pairs=l12l13;d.cpuL13L14Pairs=l13l14;
            d.cpuBalanced2to1=(fv+ev+cv)==0;
            d.cpuGpuDiagMatch=face+edge+corner==d.neighbors.totalUnorderedPairs &&
                fv==d.neighbors.faceBalanceViolations && ev==d.neighbors.edgeBalanceViolations && cv==d.neighbors.cornerBalanceViolations &&
                maxDiff==d.neighbors.maxObservedLodDifference && l13l14==d.neighbors.l13L14Pairs && l12l13==d.neighbors.l12L13Pairs;
        }
    }
}
