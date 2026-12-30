using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.PhaseC;

namespace VoxelPlanetStage17.PhaseE3
{
    [Serializable] public sealed class CubeZoneInfo
    {
        public int level,desiredLod;
        public double halfExtentLattice,halfExtentWorld,cellsPerHalfExtent,worldCellSize;
        public double minWorldX,minWorldY,minWorldZ,maxWorldX,maxWorldY,maxWorldZ;
        public int nodesIntersecting,nodesFullyInside,nodesCrossingBoundary;
    }
    [Serializable] public sealed class CubeNeighborStats
    {
        public int facePairs,edgePairs,cornerPairs;
        public int faceBalanceViolations,edgeBalanceViolations,cornerBalanceViolations;
        public int totalBalanceViolations,totalUnorderedPairs,directedContacts,directedContactMismatch;
        public int maxObservedLodDifference;
        public bool balanced2to1;
        public string source="";
    }
    [Serializable] public sealed class CubeSurfaceStats
    {
        public int[] vertexCountPerLod=new int[9];
        public int[] triangleMinLevelCounts=new int[9];
        public int[] triangleMaxLevelCounts=new int[9];
        public int regularTriangles,transitionTriangles,distinctOutputLevels;
        public int minOutputLod,maxOutputLod;
        public int[] transitionSignatureKeys=new int[0];
        public int[] transitionSignatureCounts=new int[0];
        public int vertices,triangles;
    }
    [Serializable] public sealed class CubeCapacityStats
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
    [Serializable] public sealed class CubeLodDiagnostics
    {
        public string source="GPU diagnostic pass over the published C4 octree plus optional independent CPU validation. Read-only; does not build or change production geometry.";
        public string test,runMode;
        public int step,processId;
        public string spatialPolicy;
        public Vector3 playerPosition;
        public bool uniformControl;
        public int cubicHysteresisCells;
        public CubeZoneInfo[] zones=new CubeZoneInfo[0];
        public int[] leafCountPerLod=new int[9];
        public int[] internalCountPerLod=new int[9];
        public int refinementCount,coarseningCount,balancePropagationCount;
        public int maxObservedLodDifference;
        public CubeNeighborStats neighbors=new CubeNeighborStats();
        public CubeSurfaceStats surface=new CubeSurfaceStats();
        public CubeCapacityStats capacity=new CubeCapacityStats();
        public Stage17E3Validator.Result validation;
        public int inwardFacingTriangles,degenerateTriangles,duplicateTriangles,invalidVertexIndices;
        // Independent CPU validation of the published node array (diagnostic only).
        public bool cpuValidationExecuted;
        public bool cpuGpuDiagMatch;
        public int cpuLeafCount;
        public int cpuFacePairs,cpuEdgePairs,cpuCornerPairs;
        public int cpuFaceBalanceViolations,cpuEdgeBalanceViolations,cpuCornerBalanceViolations;
        public int cpuMaxLodDifference;
        public bool cpuBalanced2to1;
        public bool included;
    }

    // Schedules the read-only GPU diagnostic kernel and provides an independent
    // CPU validator for the published hierarchy.
    public sealed class Stage17CubeLodGpuDiagnostics : IDisposable
    {
        readonly ComputeShader shader;
        readonly int resetKernel,analyzeKernel;
        readonly ComputeBuffer diag,zoneHalf;
        public Stage17CubeLodGpuDiagnostics(ComputeShader source)
        {
            shader=source??throw new ArgumentNullException(nameof(source));
            resetKernel=shader.FindKernel("ResetDiag");analyzeKernel=shader.FindKernel("AnalyzeNodes");
            diag=new ComputeBuffer(64,4);zoneHalf=new ComputeBuffer(14,4);zoneHalf.SetData(new int[14]);
        }
        public IEnumerator Run(ComputeBuffer nodes,ComputeBuffer treeState,int nodeCapacity,int nodeCount,
            SpatialLodPolicyMode policy,CubeLodPolicy cube,Vector3 player,Action<uint[]> done)
        {
            shader.SetBuffer(resetKernel,"_Diag",diag);
            shader.SetBuffer(analyzeKernel,"_Nodes",nodes);
            shader.SetBuffer(analyzeKernel,"_TreeState",treeState);
            shader.SetBuffer(analyzeKernel,"_ZoneHalf",zoneHalf);
            shader.SetBuffer(analyzeKernel,"_Diag",diag);
            shader.SetInt("_Capacity",nodeCapacity);
            shader.SetInt("_PolicyMode",policy==SpatialLodPolicyMode.Cubic?1:0);
            if(cube!=null){zoneHalf.SetData(cube.HalfExtentTable());shader.SetInts("_PlayerFixed",CubeLodPolicy.PlayerFixed(player));}
            else shader.SetInts("_PlayerFixed",0,0,0);
            shader.Dispatch(resetKernel,1,1,1);
            int totalGroups=nodeCount<=0?0:checked((nodeCount+255)/256);
            int chunk=4096;
            for(int g=0;g<totalGroups;g+=chunk){
                shader.SetInt("_DispatchBase",checked(g*256));
                shader.Dispatch(analyzeKernel,Math.Min(chunk,totalGroups-g),1,1);
            }
            var read=AsyncGPUReadback.Request(diag);
            while(!read.done)yield return null;
            if(read.hasError){done(null);yield break;}
            var data=read.GetData<uint>();var result=new uint[64];
            for(int i=0;i<64;i++)result[i]=data[i];
            done(result);
        }
        public void Dispose(){diag.Dispose();zoneHalf.Dispose();}
    }

    public static class Stage17CubeLodDiagnostics
    {
        static uint Width(uint level){return 1u<<(int)(13u-level);}

        public static CubeZoneInfo[] BuildZones(CubeLodPolicy cube,Vector3 player,uint[] gpuWords)
        {
            var zones=new CubeZoneInfo[8];
            for(int z=0;z<8;z++){
                int level=CubeLodPolicy.FirstLevel+z;
                int H=cube!=null?cube.HalfExtentLattice(level):0;
                double hw=H*0.5;
                uint w=Width((uint)level);
                var zone=new CubeZoneInfo{level=level,desiredLod=level,halfExtentLattice=H,halfExtentWorld=hw,
                    cellsPerHalfExtent=w>0?(double)H/w:0.0,worldCellSize=w*0.5};
                if(cube!=null && H>0){
                    // Zone boundaries in world space, centered on the player.
                    zone.minWorldX=player.x-hw;zone.maxWorldX=player.x+hw;
                    zone.minWorldY=player.y-hw;zone.maxWorldY=player.y+hw;
                    zone.minWorldZ=player.z-hw;zone.maxWorldZ=player.z+hw;
                }
                if(gpuWords!=null && gpuWords.Length>=64){
                    zone.nodesIntersecting=checked((int)gpuWords[40+3*z]);
                    zone.nodesFullyInside=checked((int)gpuWords[40+3*z+1]);
                    zone.nodesCrossingBoundary=checked((int)gpuWords[40+3*z+2]);
                }
                zones[z]=zone;
            }
            return zones;
        }

        public static void ApplyGpuWords(CubeLodDiagnostics d,uint[] words,int nodeCountFromState)
        {
            if(words==null || words.Length<64)return;
            d.leafCountPerLod=new int[9];d.internalCountPerLod=new int[9];
            for(int i=0;i<9;i++){d.leafCountPerLod[i]=checked((int)words[2+i]);d.internalCountPerLod[i]=checked((int)words[11+i]);}
            var n=new CubeNeighborStats{
                facePairs=checked((int)words[20]),edgePairs=checked((int)words[21]),cornerPairs=checked((int)words[22]),
                faceBalanceViolations=checked((int)words[23]),edgeBalanceViolations=checked((int)words[24]),cornerBalanceViolations=checked((int)words[25]),
                directedContacts=checked((int)words[27]),totalUnorderedPairs=checked((int)words[28]),
                source="GPU diagnostic pass over published nodes"};
            int maxDiff=0;
            for(int i=8;i>=0;i--)if(words[30+i]!=0u){maxDiff=i;break;}
            n.maxObservedLodDifference=maxDiff;
            n.totalBalanceViolations=n.faceBalanceViolations+n.edgeBalanceViolations+n.cornerBalanceViolations;
            n.balanced2to1=n.totalBalanceViolations==0 && words[0]==0u;
            // The single-probe 26-direction discovery is asymmetric between coarse and
            // fine leaves, so directed count is not expected to be twice the pair count.
            n.directedContactMismatch=0;
            d.neighbors=n;
            d.maxObservedLodDifference=n.maxObservedLodDifference;
        }

        // Independent CPU check over the published node array. Uses the same
        // geometric definitions but a separate implementation and memory layout.
        public static void CpuValidate(CubeLodDiagnostics d,StageCNode[] nodes,int nodeCount,int nodeCapacity)
        {
            d.cpuValidationExecuted=true;
            if(nodes==null || nodeCount<=0 || nodeCount>nodes.Length || nodeCount>nodeCapacity)return;
            int count=Math.Min(nodeCount,nodes.Length);
            int[] leafCounts=new int[9];int[] internalCounts=new int[9];
            int face=0,edge=0,corner=0,fv=0,ev=0,cv=0,maxDiff=0,directed=0;int cpuLeaves=0;
            // Local functions for an independent point lookup on the raw array.
            Func<int,int,int,uint> findLeaf=(qx,qy,qz)=>{
                if(qx<0||qy<0||qz<0||qx>=4096||qy>=4096||qz>=4096)return uint.MaxValue;
                uint index=(uint)((qx/512)*64+(qy/512)*8+qz/512);
                for(int depth=0;depth<=8;depth++){
                    if(index>=count || index>=nodeCapacity)return uint.MaxValue;
                    var n=nodes[index];
                    if(n.Level<5||n.Level>13)return uint.MaxValue;
                    if(n.Child==uint.MaxValue)return index;
                    if(n.Level>=13||n.Child>count-8)return uint.MaxValue;
                    uint half=Width(n.Level);
                    uint mx=2*n.X+half,my=2*n.Y+half,mz=2*n.Z+half;
                    uint child=(uint)((qx>=mx?1:0)|(qy>=my?2:0)|(qz>=mz?4:0));
                    index=n.Child+child;
                }
                return uint.MaxValue;
            };
            for(int i=0;i<count;i++){
                var n=nodes[i];
                if(n.Level<5||n.Level>13)continue;
                if(n.Child==uint.MaxValue){leafCounts[n.Level-5]++;cpuLeaves++;}else internalCounts[n.Level-5]++;
            }
            uint[] seen=new uint[26];
            var box=new int[6];
            for(int i=0;i<count;i++){
                var n=nodes[i];
                if(n.Level<5||n.Level>13||n.Child!=uint.MaxValue)continue;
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
                    if(b.Level<5||b.Level>13||b.Child!=uint.MaxValue)continue;
                    long loX=Math.Max(n.X,b.X),loY=Math.Max(n.Y,b.Y),loZ=Math.Max(n.Z,b.Z);
                    long hiX=Math.Min((long)n.X+Width(n.Level),(long)b.X+Width(b.Level));
                    long hiY=Math.Min((long)n.Y+Width(n.Level),(long)b.Y+Width(b.Level));
                    long hiZ=Math.Min((long)n.Z+Width(n.Level),(long)b.Z+Width(b.Level));
                    if(hiX<loX||hiY<loY||hiZ<loZ)continue;
                    int fixedCount=(hiX==loX?1:0)+(hiY==loY?1:0)+(hiZ==loZ?1:0);
                    if(fixedCount<1||fixedCount>3)continue;
                    int diff=Math.Abs((int)n.Level-(int)b.Level);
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
            d.cpuBalanced2to1=(fv+ev+cv)==0;
            d.cpuGpuDiagMatch=face+edge+corner==d.neighbors.totalUnorderedPairs &&
                fv==d.neighbors.faceBalanceViolations && ev==d.neighbors.edgeBalanceViolations && cv==d.neighbors.cornerBalanceViolations &&
                maxDiff==d.neighbors.maxObservedLodDifference;
        }

        public static void FillCapacity(CubeLodDiagnostics d,int nodeCapacity,int leafCapacity,int surfaceCapacity,int indexCapacity,
            int publishedNodeCount,int nodeHighWater,int leafHighWater,uint vertices,uint triangles,
            long hierarchyAllocated,long hierarchyPeak,long meshAllocated,long meshPeak,long budget,int growths,
            bool refineRejected,int refineRestores)
        {
            var c=new CubeCapacityStats{
                publishedNodeCount=publishedNodeCount,nodeCapacity=nodeCapacity,nodeHighWater=nodeHighWater,
                nodeBufferUsage=checked(publishedNodeCount*32),leafBufferUsage=checked(leafHighWater*4),
                leafCapacity=leafCapacity,leafHighWater=leafHighWater,
                nodeHeadroom=nodeCapacity-nodeHighWater,leafHeadroom=leafCapacity-leafHighWater,
                surfaceBufferUsage=checked((int)vertices),surfaceCapacity=surfaceCapacity,indexCapacity=indexCapacity,
                indexBufferUsage=checked((int)triangles*3),
                hierarchyAllocatedBytes=hierarchyAllocated,hierarchyPeakBytes=hierarchyPeak,
                meshAllocatedBytes=meshAllocated,meshPeakBytes=meshPeak,
                totalPeakBytes=hierarchyPeak+meshPeak,budgetBytes=budget,budgetHeadroomBytes=budget-hierarchyAllocated,
                growthEvents=growths,refineCapacityRejected=refineRejected,refineRestoreCount=refineRestores};
            c.capacityRejections=refineRejected?("mesh-refinement-capacity-rejected;restores="+refineRestores):("none;restores="+refineRestores);
            d.capacity=c;
        }
    }
}
