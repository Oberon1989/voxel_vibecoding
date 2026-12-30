using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseE3
{
    // CPU diagnostic only. Inspects one cell independently of production geometry.
    // It never writes vertices, indices, or repair data into the GPU mesh path.
    [Serializable] public sealed class CellEdgeDiagnostic
    {
        public int index,axis,b,c,crossingCount;
        public double startWorldX,startWorldY,startWorldZ,endWorldX,endWorldY,endWorldZ;
        public double[] rootT;
        public bool multipleCrossings;
    }
    [Serializable] public sealed class CellFaceDiagnostic
    {
        public int index,axis,side,gridN,crossingSegments,insideRegions,outsideRegions;
        public bool insideRegionTouchesBoundary,outsideRegionTouchesBoundary,closedLoopDetected;
    }
    [Serializable] public sealed class HermiteSampleDiagnostic
    {
        public int axis,lineIndex;
        public double worldX,worldY,worldZ;
        public double normalX,normalY,normalZ;
        public double localX,localY,localZ;
        public double localPlaneD,rootT;
    }
    [Serializable] public sealed class AdjacentCellDiagnostic
    {
        public string relation;
        public uint x,y,z;
        public int level;
        public double worldCellSize;
        public bool existsInMesh,coarserThanCell,finerThanCell,mixedLodPair;
    }
    [Serializable] public sealed class CellTriangleDiagnostic
    {
        public int triangleIndex;
        public uint ia,ib,ic;
        public string keyA,keyB,keyC;
        public double score;
        public bool inward,degenerate,mixedLevels;
    }
    [Serializable] public sealed class CellDiagnosticsResult
    {
        public string method="CPU diagnostic only: independent dense sampling, exact Hermite line replay, double-precision QEF analysis and optional read-only mesh binding. No production geometry is generated or changed.";
        public string caseId,routeTest;
        public int routeStep;
        public Vector3 cameraPosition,lodPosition;
        public float distanceToSurface;
        public string fieldJson;
        public DensityFieldSpec field;
        public uint keyX,keyY,keyZ;
        public int keyLevel,level,latticeWidth;
        public double worldCellSize,worldMinX,worldMinY,worldMinZ,worldMaxX,worldMaxY,worldMaxZ;
        public double[] cornerDensity=new double[0];
        public int[] cornerInside=new int[0];
        public double edgeSampleFractionalStep;
        public CellEdgeDiagnostic[] edges=new CellEdgeDiagnostic[0];
        public int maximumEdgeCrossingCount,multiCrossedEdgeCount,totalEdgeCrossings;
        public CellFaceDiagnostic[] faces=new CellFaceDiagnostic[0];
        public int interiorGridN,detectedInsideComponents,detectedOutsideComponents,detectedSurfacePatchLowerBound;
        public double interiorMinDensity,interiorMaxDensity;
        public string localComplexity="UNKNOWN";
        public HermiteSampleDiagnostic[] hermiteSamples=new HermiteSampleDiagnostic[0];
        public int hermiteSampleCount;
        public double qefA00,qefA01,qefA02,qefA11,qefA12,qefA22,qefRhsX,qefRhsY,qefRhsZ,qefMassX,qefMassY,qefMassZ;
        public double qefLambda,qefMinEigenvalue,qefMaxEigenvalue,qefConditionNumber;
        public double qefUnconstrainedLocalX,qefUnconstrainedLocalY,qefUnconstrainedLocalZ;
        public double qefConstrainedLocalX,qefConstrainedLocalY,qefConstrainedLocalZ;
        public double qefGpuLikeLocalX,qefGpuLikeLocalY,qefGpuLikeLocalZ;
        public bool qefUnconstrainedInsideCell,qefAnyBoundaryClamp,qefPlaneSystemSingular;
        public double qefDistanceOutsideBounds,qefPlaneResidualRms,qefPlaneResidualMax,qefNormalSpreadDeg;
        public double qefVertexWorldX,qefVertexWorldY,qefVertexWorldZ,qefVertexRadialError;
        public bool hasEmittedVertex;
        public int emittedVertexIndex;
        public double emittedWorldX,emittedWorldY,emittedWorldZ,emittedLocalX,emittedLocalY,emittedLocalZ;
        public double emittedRadialError,emittedDistanceToUnconstrainedQef,emittedDistanceToConstrainedQef,emittedDistanceToGpuLikeQef;
        public double analyticsMs;
        public AdjacentCellDiagnostic[] adjacentCells=new AdjacentCellDiagnostic[0];
        public int adjacentCoarserCount,adjacentFinerCount,adjacentMixedLevelCount;
        public bool participatesInMixedLodTransition;
        public int triangleCountUsingCellVertices,regularTriangleCountUsingCellVertices,transitionTriangleCountUsingCellVertices;
        public CellTriangleDiagnostic[] trianglesUsingCellVertices=new CellTriangleDiagnostic[0];
        public string[] failureReferences=new string[0];
        public string[] notes=new string[0];
    }
    [Serializable] public sealed class CellDiagnosticFile
    {
        public string note="Standalone CPU cell diagnostics; no production mesh generated.";
        public DensityFieldSpec field;
        public CellDiagnosticsResult[] cells=new CellDiagnosticsResult[0];
    }

    public static class Stage17E3CellDiagnostics
    {
        sealed class Vec3d
        {
            public double x,y,z;
            public Vec3d(double x,double y,double z){this.x=x;this.y=y;this.z=z;}
            public static Vec3d operator+(Vec3d a,Vec3d b)=>new Vec3d(a.x+b.x,a.y+b.y,a.z+b.z);
            public static Vec3d operator-(Vec3d a,Vec3d b)=>new Vec3d(a.x-b.x,a.y-b.y,a.z-b.z);
            public static Vec3d operator*(Vec3d a,double s)=>new Vec3d(a.x*s,a.y*s,a.z*s);
            public double Dot(Vec3d b)=>x*b.x+y*b.y+z*b.z;
            public double Length=>Math.Sqrt(x*x+y*y+z*z);
            public Vec3d Normalized(){double l=Length;return l>1e-15?new Vec3d(x/l,y/l,z/l):new Vec3d(0,0,0);}
        }

        static double EvalWorld(Vec3d p,DensityComponentSpec[] comps)
        {
            double r=Math.Sqrt(p.x*p.x+p.y*p.y+p.z*p.z);
            double d=r-500.0;
            if(comps!=null)for(int i=0;i<comps.Length;i++)
            {
                var q=comps[i];
                double arg=q.k.x*p.x+q.k.y*p.y+q.k.z*p.z+q.phase;
                d-=q.amplitude*Math.Sin(arg);
            }
            return d;
        }
        static Vec3d NormalWorld(Vec3d p,DensityComponentSpec[] comps)
        {
            double r=Math.Sqrt(p.x*p.x+p.y*p.y+p.z*p.z);
            Vec3d g=r>1e-15?new Vec3d(p.x/r,p.y/r,p.z/r):new Vec3d(0,1,0);
            if(comps!=null)for(int i=0;i<comps.Length;i++)
            {
                var q=comps[i];
                double arg=q.k.x*p.x+q.k.y*p.y+q.k.z*p.z+q.phase;
                double c=q.amplitude*Math.Cos(arg);
                g.x-=c*q.k.x;g.y-=c*q.k.y;g.z-=c*q.k.z;
            }
            return g.Normalized();
        }
        static bool Inside(Vec3d p,DensityComponentSpec[] comps)=>EvalWorld(p,comps)<0.0;
        static double WorldFromLocal(uint lo,uint width,double local){return ((double)lo+(double)width*local-1024.0)*0.5;}
        static Vec3d WorldPoint(Stage17E3Validator.Box key,double lx,double ly,double lz)
        {
            uint w=1u<<(int)(13-key.level);
            return new Vec3d(WorldFromLocal(key.x,w,lx),WorldFromLocal(key.y,w,ly),WorldFromLocal(key.z,w,lz));
        }
        static double BisectRoot(Func<double,double> f,double a,double b,double fa)
        {
            double lo=a,hi=b,flo=fa;
            for(int i=0;i<52;i++)
            {
                double m=0.5*(lo+hi),fm=f(m);
                if((flo<0.0)==(fm<0.0)){lo=m;flo=fm;}else hi=m;
            }
            return 0.5*(lo+hi);
        }
        static double RadialError(Vec3d p,DensityComponentSpec[] comps)
        {
            double r=p.Length;
            if(r<1e-9)return double.NaN;
            Vec3d u=p*(1.0/r);
            double sum=0.0;if(comps!=null)foreach(var c in comps)sum+=Math.Abs(c.amplitude);
            double lo=Math.Max(1.0,500.0-sum-30.0),hi=500.0+sum+30.0;
            double prevR=lo,prevD=EvalWorld(u*lo,comps);
            int n=256;double best=double.NaN,bestDist=double.MaxValue;
            for(int i=1;i<=n;i++)
            {
                double rr=lo+(hi-lo)*i/n;double dd=EvalWorld(u*rr,comps);
                if((prevD<0.0)!=(dd<0.0))
                {
                    double rt=BisectRoot(t=>EvalWorld(u*(rr-(hi-lo)/n+t*(hi-lo)/n),comps),0.0,1.0,prevD<0?1.0:-1.0);
                    double root=rr-(hi-lo)/n+rt*(hi-lo)/n;
                    double dist=Math.Abs(root-r);
                    if(dist<bestDist){bestDist=dist;best=root;}
                }
                prevR=rr;prevD=dd;
            }
            return double.IsNaN(best)?double.NaN:Math.Abs(r-best);
        }
        static void GridComponents3D(bool[,,] g,int n,out int insideComponents,out int outsideComponents)
        {
            insideComponents=0;outsideComponents=0;
            var seen=new bool[n+1,n+1,n+1];
            for(int i=0;i<=n;i++)for(int j=0;j<=n;j++)for(int k=0;k<=n;k++)
            {
                if(seen[i,j,k])continue;
                bool target=g[i,j,k];
                if(target)insideComponents++;else outsideComponents++;
                var st=new Stack<(int,int,int)>();st.Push((i,j,k));seen[i,j,k]=true;
                while(st.Count>0)
                {
                    var (a,b,c)=st.Pop();
                    for(int d=0;d<6;d++)
                    {
                        int da=d==0?1:d==1?-1:0,db=d==2?1:d==3?-1:0,dc=d==4?1:d==5?-1:0;
                        int ia=a+da,ib=b+db,ic=c+dc;
                        if(ia>=0&&ia<=n&&ib>=0&&ib<=n&&ic>=0&&ic<=n&&!seen[ia,ib,ic]&&g[ia,ib,ic]==target)
                        {seen[ia,ib,ic]=true;st.Push((ia,ib,ic));}
                    }
                }
            }
        }
        static void Eigen(double[,] A,out double e0,out double e1,out double e2)
        {
            double a00=A[0,0],a11=A[1,1],a22=A[2,2],a01=A[0,1],a02=A[0,2],a12=A[1,2];
            double p1=a01*a01+a02*a02+a12*a12;
            if(p1<1e-24){e0=a00;e1=a11;e2=a22;return;}
            double q=(a00+a11+a22)/3.0;
            double b00=a00-q,b11=a11-q,b22=a22-q;
            double p2=b00*b00+b11*b11+b22*b22+2.0*p1;
            double p=Math.Sqrt(p2/6.0);double inv=1.0/Math.Max(p,1e-20);
            double c00=b00*inv,c11=b11*inv,c22=b22*inv,c01=a01*inv,c02=a02*inv,c12=a12*inv;
            double det=c00*(c11*c22-c12*c12)-c01*(c01*c22-c12*c02)+c02*(c01*c12-c11*c02);
            double r=Math.Max(-1.0,Math.Min(1.0,det*0.5));double phi=Math.Acos(r)/3.0;
            e0=q+2.0*p*Math.Cos(phi);e2=q+2.0*p*Math.Cos(phi+2.0943951023931953);e1=3.0*q-e0-e2;
        }
        static bool Solve3(double[,] M,double[] b,out double x,out double y,out double z)
        {
            var a=new double[3,4];
            for(int i=0;i<3;i++){for(int j=0;j<3;j++)a[i,j]=M[i,j];a[i,3]=b[i];}
            for(int col=0;col<3;col++)
            {
                int piv=col;double best=Math.Abs(a[col,col]);
                for(int r=col+1;r<3;r++){double v=Math.Abs(a[r,col]);if(v>best){best=v;piv=r;}}
                if(best<1e-14){x=y=z=0;return false;}
                if(piv!=col)for(int j=0;j<4;j++){double t=a[col,j];a[col,j]=a[piv,j];a[piv,j]=t;}
                double d=a[col,col];
                for(int j=col;j<4;j++)a[col,j]/=d;
                for(int r=0;r<3;r++)if(r!=col){double f=a[r,col];for(int j=col;j<4;j++)a[r,j]-=f*a[col,j];}
            }
            x=a[0,3];y=a[1,3];z=a[2,3];return true;
        }
        static string KeyString(Stage17E3Validator.Box k)=>"("+k.x+","+k.y+","+k.z+",L"+k.level+")";
        static ulong KeyHash(uint x,uint y,uint z,uint lv)=>x|((ulong)y<<14)|((ulong)z<<28)|((ulong)lv<<42);
        static Stage17E3Validator.Box FindNeighbor(Dictionary<ulong,int> map,Stage17E3Validator.Box k,int sx,int sy,int sz)
        {
            uint w=1u<<(int)(13-k.level);long half=w/2;
            long px=sx>0?k.x+w:(sx<0?k.x:k.x+half);
            long py=sy>0?k.y+w:(sy<0?k.y:k.y+half);
            long pz=sz>0?k.z+w:(sz<0?k.z:k.z+half);
            long qx=px*4+(sx>0?1:sx<0?-1:0);
            long qy=py*4+(sy>0?1:sy<0?-1:0);
            long qz=pz*4+(sz>0?1:sz<0?-1:0);
            for(int l=13;l>=5;l--)
            {
                long lw=1L<<(13-l);long step=4L*lw;
                long lx=FloorDiv(qx,step)*lw,ly=FloorDiv(qy,step)*lw,lz=FloorDiv(qz,step)*lw;
                if(lx<0||ly<0||lz<0||lx>=8192||ly>=8192||lz>=8192)continue;
                var cand=new Stage17E3Validator.Box{x=(uint)lx,y=(uint)ly,z=(uint)lz,level=(uint)l};
                if(map.ContainsKey(KeyHash(cand.x,cand.y,cand.z,cand.level)))return cand;
            }
            return new Stage17E3Validator.Box{level=255};
        }
        static long FloorDiv(long a,long b)=>a>=0?a/b:-((-a+b-1)/b);

        public static CellDiagnosticsResult Diagnose(DensityFieldSpec field,Stage17E3Validator.Box key,
            Vector4[] meshVertices=null,uint[] meshIndices=null,Stage17E3Validator.Box[] meshKeys=null,
            string[] failureReferences=null,string caseId=null)
        {
            var sw=System.Diagnostics.Stopwatch.StartNew();
            var r=new CellDiagnosticsResult{keyX=key.x,keyY=key.y,keyZ=key.z,keyLevel=(int)key.level,level=(int)key.level,caseId=caseId,field=field};
            r.fieldJson=field!=null?JsonUtility.ToJson(field):"";
            var comps=field!=null&&field.components!=null?field.components:new DensityComponentSpec[0];
            uint w=1u<<(int)(13-key.level);
            double h=w*0.5;
            r.latticeWidth=(int)w;r.worldCellSize=h;
            r.worldMinX=WorldFromLocal(key.x,w,0);r.worldMaxX=WorldFromLocal(key.x,w,1);
            r.worldMinY=WorldFromLocal(key.y,w,0);r.worldMaxY=WorldFromLocal(key.y,w,1);
            r.worldMinZ=WorldFromLocal(key.z,w,0);r.worldMaxZ=WorldFromLocal(key.z,w,1);
            r.cornerDensity=new double[8];r.cornerInside=new int[8];
            for(int i=0;i<8;i++)
            {
                double lx=(i&1)!=0?1:0,ly=(i&2)!=0?1:0,lz=(i&4)!=0?1:0;
                double d=EvalWorld(WorldPoint(key,lx,ly,lz),comps);
                r.cornerDensity[i]=d;r.cornerInside[i]=d<0?1:0;
            }
            r.edgeSampleFractionalStep=1.0/64.0;
            var edges=new List<CellEdgeDiagnostic>();
            int edgeIndex=0,maxCross=0,multiEdges=0,totalCross=0;
            for(int axis=0;axis<3;axis++)
                for(int b=0;b<2;b++)for(int c=0;c<2;c++)
                {
                    int u=(axis+1)%3,v=(axis+2)%3;
                    double l0x=0,l0y=0,l0z=0,l1x=0,l1y=0,l1z=0;
                    if(axis==0){l1x=1;l0y=l1y=b;l0z=l1z=c;}
                    else if(axis==1){l0x=l1x=b;l1y=1;l0z=l1z=c;}
                    else {l0x=l1x=b;l0y=l1y=c;l1z=1;}
                    Vec3d p0=WorldPoint(key,l0x,l0y,l0z),p1=WorldPoint(key,l1x,l1y,l1z);
                    var roots=new List<double>();double prevT=0,prevD=EvalWorld(p0,comps);
                    for(int i=1;i<=64;i++)
                    {
                        double t=(double)i/64;Vec3d p=p0+(p1-p0)*t;double d=EvalWorld(p,comps);
                        if((prevD<0.0)!=(d<0.0))
                        {
                            double denom=prevD-d;double t0=(denom!=0.0)?prevT+(t-prevT)*(prevD/denom):0.5*(prevT+t);
                            double rt=BisectRoot(tt=>EvalWorld(p0+(p1-p0)*tt,comps),prevT,t,prevD);
                            roots.Add(rt);
                        }
                        prevT=t;prevD=d;
                    }
                    var e=new CellEdgeDiagnostic{index=edgeIndex++,axis=axis,b=b,c=c,crossingCount=roots.Count,rootT=roots.ToArray(),
                        startWorldX=p0.x,startWorldY=p0.y,startWorldZ=p0.z,endWorldX=p1.x,endWorldY=p1.y,endWorldZ=p1.z,
                        multipleCrossings=roots.Count>1};
                    edges.Add(e);if(roots.Count>maxCross)maxCross=roots.Count;if(roots.Count>1)multiEdges++;totalCross+=roots.Count;
                }
            r.edges=edges.ToArray();r.maximumEdgeCrossingCount=maxCross;r.multiCrossedEdgeCount=multiEdges;r.totalEdgeCrossings=totalCross;
            // Six faces, 16x16 grid.
            var faces=new List<CellFaceDiagnostic>();int fi=0;
            for(int axis=0;axis<3;axis++)for(int side=0;side<2;side++)
            {
                int u=(axis+1)%3,v=(axis+2)%3;
                Vec3d o=WorldPoint(key,axis==0?side:0,axis==1?side:0,axis==2?side:0);
                Vec3d eu=new Vec3d(u==0?1:0,u==1?1:0,u==2?1:0)*h;
                Vec3d ev=new Vec3d(v==0?1:0,v==1?1:0,v==2?1:0)*h;
                int n=16;var g=new bool[n+1,n+1];
                for(int i=0;i<=n;i++)for(int j=0;j<=n;j++)g[i,j]=Inside(o+eu*((double)i/n)+ev*((double)j/n),comps);
                int seg=0;for(int i=0;i<n;i++)for(int j=0;j<=n;j++){if(g[i,j]!=g[i+1,j])seg++;if(g[j,i]!=g[j,i+1])seg++;}
                Func<bool,bool> touches=target=>{
                    var seen=new bool[n+1,n+1];var st=new Stack<(int,int)>();bool tb=false;
                    for(int si=0;si<=n;si++)for(int sj=0;sj<=n;sj++)if(g[si,sj]==target&&!seen[si,sj])
                    {
                        st.Push((si,sj));seen[si,sj]=true;
                        while(st.Count>0){var (a,b)=st.Pop();if(a==0||b==0||a==n||b==n)tb=true;
                            for(int d=0;d<4;d++){int da=d==0?1:d==1?-1:0,db=d==2?1:d==3?-1:0;int ia=a+da,ib=b+db;
                                if(ia>=0&&ia<=n&&ib>=0&&ib<=n&&!seen[ia,ib]&&g[ia,ib]==target){seen[ia,ib]=true;st.Push((ia,ib));}}}
                    }
                    return tb;
                };
                Func<bool,int> compsFace=target=>{
                    var seen=new bool[n+1,n+1];int cc=0;
                    for(int si=0;si<=n;si++)for(int sj=0;sj<=n;sj++)if(g[si,sj]==target&&!seen[si,sj])
                    {cc++;var st=new Stack<(int,int)>();st.Push((si,sj));seen[si,sj]=true;
                        while(st.Count>0){var (a,b)=st.Pop();for(int d=0;d<4;d++){int da=d==0?1:d==1?-1:0,db=d==2?1:d==3?-1:0;int ia=a+da,ib=b+db;
                            if(ia>=0&&ia<=n&&ib>=0&&ib<=n&&!seen[ia,ib]&&g[ia,ib]==target){seen[ia,ib]=true;st.Push((ia,ib));}}}}
                    return cc;
                };
                bool inTouch=touches(true),outTouch=touches(false);
                faces.Add(new CellFaceDiagnostic{index=fi++,axis=axis,side=side,gridN=n,crossingSegments=seg,
                    insideRegions=compsFace(true),outsideRegions=compsFace(false),
                    insideRegionTouchesBoundary=inTouch,outsideRegionTouchesBoundary=outTouch,
                    closedLoopDetected=(!inTouch&&compsFace(true)>0)||(!outTouch&&compsFace(false)>0)});
            }
            r.faces=faces.ToArray();
            // Interior 16^3 grid.
            int N=16;var grid=new bool[N+1,N+1,N+1];double minD=double.MaxValue,maxD=double.MinValue;
            var cellCorners=WorldPoint(key,0,0,0);double wx=r.worldMaxX-r.worldMinX,wy=r.worldMaxY-r.worldMinY,wz=r.worldMaxZ-r.worldMinZ;
            for(int i=0;i<=N;i++)for(int j=0;j<=N;j++)for(int k=0;k<=N;k++)
            {
                var p=new Vec3d(r.worldMinX+wx*i/N,r.worldMinY+wy*j/N,r.worldMinZ+wz*k/N);
                double d=EvalWorld(p,comps);if(d<minD)minD=d;if(d>maxD)maxD=d;grid[i,j,k]=d<0.0;
            }
            r.interiorGridN=N;r.interiorMinDensity=minD;r.interiorMaxDensity=maxD;
            GridComponents3D(grid,N,out r.detectedInsideComponents,out r.detectedOutsideComponents);
            r.detectedSurfacePatchLowerBound=Math.Max(r.detectedInsideComponents,r.detectedOutsideComponents);
            if(maxCross>1&&(r.detectedInsideComponents>1||r.detectedOutsideComponents>1))r.localComplexity="MULTI_EDGE_AND_MULTI_COMPONENT";
            else if(maxCross>1)r.localComplexity="MULTI_EDGE_CROSSING";
            else if(r.detectedInsideComponents>1||r.detectedOutsideComponents>1)r.localComplexity="MULTI_COMPONENT";
            else r.localComplexity="SIMPLE";
            // Hermite samples exactly on the GPU QEF line set.
            uint sub=2u,hL=Math.Max(1u,w/sub),divs=w/hL;
            var samples=new List<HermiteSampleDiagnostic>();
            double[,] A=new double[3,3];double[] rhs=new double[3],mass=new double[3];
            int count=0;double resSq=0,maxRes=0;var normals=new List<Vec3d>();
            int lineIndex=0;
            for(uint axis=0;axis<3;axis++)
            {
                uint u=(axis+1)%3,v=(axis+2)%3;
                for(uint a=0;a<divs;a++)for(uint b=0;b<=divs;b++)for(uint c=0;c<=divs;c++)
                {
                    if(b!=0&&b!=divs&&c!=0&&c!=divs)continue;
                    long[] pp={key.x,key.y,key.z};
                    pp[axis]+=a*hL;pp[u]+=b*hL;pp[v]+=c*hL;
                    long[] qq={pp[0],pp[1],pp[2]};qq[axis]+=hL;
                    var pw=new Vec3d((pp[0]-1024)*0.5,(pp[1]-1024)*0.5,(pp[2]-1024)*0.5);
                    var qw=new Vec3d((qq[0]-1024)*0.5,(qq[1]-1024)*0.5,(qq[2]-1024)*0.5);
                    bool sp=Inside(pw,comps);if(sp==Inside(qw,comps))continue;
                    double rootT=BisectRoot(tt=>EvalWorld(pw+(qw-pw)*tt,comps),0.0,1.0,sp?1.0:-1.0);
                    Vec3d rootW=pw+(qw-pw)*rootT;
                    Vec3d nrm=NormalWorld(rootW,comps);
                    // Cell local coordinate from raw lattice lo.
                    double clx=((rootW.x*2.0+1024.0)-(double)key.x)/(double)w;
                    double cly=((rootW.y*2.0+1024.0)-(double)key.y)/(double)w;
                    double clz=((rootW.z*2.0+1024.0)-(double)key.z)/(double)w;
                    double d=nrm.x*clx+nrm.y*cly+nrm.z*clz;
                    samples.Add(new HermiteSampleDiagnostic{axis=(int)axis,lineIndex=lineIndex++,
                        worldX=rootW.x,worldY=rootW.y,worldZ=rootW.z,normalX=nrm.x,normalY=nrm.y,normalZ=nrm.z,
                        localX=clx,localY=cly,localZ=clz,localPlaneD=d,rootT=rootT});
                    A[0,0]+=nrm.x*nrm.x;A[0,1]+=nrm.x*nrm.y;A[0,2]+=nrm.x*nrm.z;
                    A[1,1]+=nrm.y*nrm.y;A[1,2]+=nrm.y*nrm.z;A[2,2]+=nrm.z*nrm.z;
                    rhs[0]+=nrm.x*d;rhs[1]+=nrm.y*d;rhs[2]+=nrm.z*d;
                    mass[0]+=clx;mass[1]+=cly;mass[2]+=clz;count++;
                    normals.Add(nrm);
                }
            }
            A[1,0]=A[0,1];A[2,0]=A[0,2];A[2,1]=A[1,2];
            r.hermiteSamples=samples.ToArray();r.hermiteSampleCount=count;
            r.qefA00=A[0,0];r.qefA01=A[0,1];r.qefA02=A[0,2];r.qefA11=A[1,1];r.qefA12=A[1,2];r.qefA22=A[2,2];
            r.qefMassX=count>0?mass[0]/count:0;r.qefMassY=count>0?mass[1]/count:0;r.qefMassZ=count>0?mass[2]/count:0;
            r.qefRhsX=rhs[0];r.qefRhsY=rhs[1];r.qefRhsZ=rhs[2];
            double e0,e1,e2;Eigen(A,out e0,out e1,out e2);
            r.qefMinEigenvalue=Math.Min(e0,Math.Min(e1,e2));r.qefMaxEigenvalue=Math.Max(e0,Math.Max(e1,e2));
            r.qefConditionNumber=r.qefMaxEigenvalue/Math.Max(r.qefMinEigenvalue,1e-12);
            double lambda=0.05*count;r.qefLambda=lambda;
            var Ar=new double[3,3];for(int i=0;i<3;i++)for(int j=0;j<3;j++)Ar[i,j]=A[i,j];for(int i=0;i<3;i++)Ar[i,i]+=lambda;
            double[] br={rhs[0]+lambda*r.qefMassX,rhs[1]+lambda*r.qefMassY,rhs[2]+lambda*r.qefMassZ};
            double ux,uy,uz;bool solved=Solve3(Ar,br,out ux,out uy,out uz);r.qefPlaneSystemSingular=!solved;
            r.qefUnconstrainedLocalX=ux;r.qefUnconstrainedLocalY=uy;r.qefUnconstrainedLocalZ=uz;
            r.qefUnconstrainedInsideCell=ux>=0&&ux<=1&&uy>=0&&uy<=1&&uz>=0&&uz<=1;
            double cx=Math.Max(0.0001,Math.Min(0.9999,ux)),cy=Math.Max(0.0001,Math.Min(0.9999,uy)),cz=Math.Max(0.0001,Math.Min(0.9999,uz));
            r.qefConstrainedLocalX=cx;r.qefConstrainedLocalY=cy;r.qefConstrainedLocalZ=cz;
            r.qefDistanceOutsideBounds=Math.Sqrt(Math.Pow(Math.Max(0,Math.Max(-ux,ux-1)),2)+Math.Pow(Math.Max(0,Math.Max(-uy,uy-1)),2)+Math.Pow(Math.Max(0,Math.Max(-uz,uz-1)),2));
            // GPU-like 24-step gradient solution for comparison.
            double gx=Math.Max(0.0001,Math.Min(0.9999,mass[0]/Math.Max(1,count)));
            double gy=Math.Max(0.0001,Math.Min(0.9999,mass[1]/Math.Max(1,count)));
            double gz=Math.Max(0.0001,Math.Min(0.9999,mass[2]/Math.Max(1,count)));
            double step=1.0/(Ar[0,0]+Ar[1,1]+Ar[2,2]+1e-20);
            for(int it=0;it<24;it++)
            {
                double nx=gx-step*(Ar[0,0]*gx+Ar[0,1]*gy+Ar[0,2]*gz-br[0]);
                double ny=gy-step*(Ar[1,0]*gx+Ar[1,1]*gy+Ar[1,2]*gz-br[1]);
                double nz=gz-step*(Ar[2,0]*gx+Ar[2,1]*gy+Ar[2,2]*gz-br[2]);
                gx=Math.Max(0.0001,Math.Min(0.9999,nx));gy=Math.Max(0.0001,Math.Min(0.9999,ny));gz=Math.Max(0.0001,Math.Min(0.9999,nz));
            }
            r.qefGpuLikeLocalX=gx;r.qefGpuLikeLocalY=gy;r.qefGpuLikeLocalZ=gz;
            r.qefAnyBoundaryClamp=Math.Abs(gx-0.0001)<1e-6||Math.Abs(gx-0.9999)<1e-6||Math.Abs(gy-0.0001)<1e-6||Math.Abs(gy-0.9999)<1e-6||Math.Abs(gz-0.0001)<1e-6||Math.Abs(gz-0.9999)<1e-6;
            foreach(var s in samples)
            {
                double res=Math.Abs(s.normalX*cx+s.normalY*cy+s.normalZ*cz-s.localPlaneD);
                resSq+=res*res;if(res>maxRes)maxRes=res;
            }
            r.qefPlaneResidualRms=count>0?Math.Sqrt(resSq/count):0;r.qefPlaneResidualMax=maxRes;
            double spread=0;for(int i=0;i<normals.Count;i++)for(int j=i+1;j<normals.Count;j++)
            {double dot=Math.Max(-1.0,Math.Min(1.0,normals[i].Dot(normals[j])));double deg=Math.Acos(dot)*180.0/Math.PI;if(deg>spread)spread=deg;}
            r.qefNormalSpreadDeg=spread;
            Vec3d qwPos=WorldPoint(key,cx,cy,cz);r.qefVertexWorldX=qwPos.x;r.qefVertexWorldY=qwPos.y;r.qefVertexWorldZ=qwPos.z;
            r.qefVertexRadialError=RadialError(qwPos,comps);
            // Optional read-only mesh context.
            if(meshKeys!=null && meshVertices!=null)
            {
                int found=-1;
                for(int i=0;i<Math.Min(meshVertices.Length,meshKeys.Length);i++)
                {
                    var k=meshKeys[i];
                    if(k.x==key.x&&k.y==key.y&&k.z==key.z&&k.level==key.level){found=i;break;}
                }
                if(found>=0)
                {
                    r.hasEmittedVertex=true;r.emittedVertexIndex=found;
                    var v=meshVertices[found];r.emittedWorldX=v.x;r.emittedWorldY=v.y;r.emittedWorldZ=v.z;
                    r.emittedLocalX=((v.x*2.0+1024.0)-key.x)/w;r.emittedLocalY=((v.y*2.0+1024.0)-key.y)/w;r.emittedLocalZ=((v.z*2.0+1024.0)-key.z)/w;
                    r.emittedRadialError=RadialError(new Vec3d(v.x,v.y,v.z),comps);
                    r.emittedDistanceToUnconstrainedQef=Math.Sqrt(Math.Pow(r.emittedLocalX-ux,2)+Math.Pow(r.emittedLocalY-uy,2)+Math.Pow(r.emittedLocalZ-uz,2));
                    r.emittedDistanceToConstrainedQef=Math.Sqrt(Math.Pow(r.emittedLocalX-cx,2)+Math.Pow(r.emittedLocalY-cy,2)+Math.Pow(r.emittedLocalZ-cz,2));
                    r.emittedDistanceToGpuLikeQef=Math.Sqrt(Math.Pow(r.emittedLocalX-gx,2)+Math.Pow(r.emittedLocalY-gy,2)+Math.Pow(r.emittedLocalZ-gz,2));
                }
                // Build lookup over emitted cell keys (base vertex keys only).
                var map=new Dictionary<ulong,int>();
                for(int i=0;i<meshKeys.Length;i++){var k=meshKeys[i];ulong kh=KeyHash(k.x,k.y,k.z,k.level);if(!map.ContainsKey(kh))map[kh]=i;}
                var adj=new List<AdjacentCellDiagnostic>();int co=0,fi2=0,mix=0;
                string[] relations={"face","edge","corner"};
                for(int sx=-1;sx<=1;sx++)for(int sy=-1;sy<=1;sy++)for(int sz=-1;sz<=1;sz++)
                {
                    if(sx==0&&sy==0&&sz==0)continue;
                    int nz=(sx!=0?1:0)+(sy!=0?1:0)+(sz!=0?1:0);
                    var nb=FindNeighbor(map,key,sx,sy,sz);
                    var a=new AdjacentCellDiagnostic{relation=relations[nz-1],x=nb.x,y=nb.y,z=nb.z,level=(int)nb.level};
                    if(nb.level!=255)
                    {
                        uint nw=1u<<(int)(13-nb.level);a.worldCellSize=nw*0.5;a.existsInMesh=true;
                        a.coarserThanCell=nb.level<key.level;a.finerThanCell=nb.level>key.level;a.mixedLodPair=nb.level!=key.level;
                        if(a.coarserThanCell)co++;if(a.finerThanCell)fi2++;if(a.mixedLodPair)mix++;
                    }
                    else {a.worldCellSize=0;a.existsInMesh=false;}
                    adj.Add(a);
                }
                r.adjacentCells=adj.ToArray();r.adjacentCoarserCount=co;r.adjacentFinerCount=fi2;r.adjacentMixedLevelCount=mix;
                // Triangles using any emitted vertex with this cell key.
                var triList=new List<CellTriangleDiagnostic>();int tcount=0,reg=0,trans=0;
                if(meshIndices!=null)for(int t=0;t+2<meshIndices.Length;t+=3)
                {
                    uint ia=meshIndices[t],ib=meshIndices[t+1],ic=meshIndices[t+2];
                    if(ia>=meshVertices.Length||ib>=meshVertices.Length||ic>=meshVertices.Length)continue;
                    bool usesA=meshKeys[ia].x==key.x&&meshKeys[ia].y==key.y&&meshKeys[ia].z==key.z&&meshKeys[ia].level==key.level;
                    bool usesB=meshKeys[ib].x==key.x&&meshKeys[ib].y==key.y&&meshKeys[ib].z==key.z&&meshKeys[ib].level==key.level;
                    bool usesC=meshKeys[ic].x==key.x&&meshKeys[ic].y==key.y&&meshKeys[ic].z==key.z&&meshKeys[ic].level==key.level;
                    if(!usesA&&!usesB&&!usesC)continue;
                    tcount++;
                    Vector3 pa=meshVertices[ia],pb=meshVertices[ib],pc=meshVertices[ic];
                    Vector3 normal=Vector3.Cross(pb-pa,pc-pa);
                    double score=Vector3.Dot(normal,pa+pb+pc);bool inward=score<=0;bool deg=normal.sqrMagnitude==0;
                    bool mixedLevels=meshKeys[ia].level!=meshKeys[ib].level||meshKeys[ib].level!=meshKeys[ic].level||meshKeys[ia].level!=meshKeys[ic].level;
                    if(mixedLevels)trans++;else reg++;
                    if(triList.Count<32)triList.Add(new CellTriangleDiagnostic{triangleIndex=t/3,ia=ia,ib=ib,ic=ic,
                        keyA=KeyString(meshKeys[ia]),keyB=KeyString(meshKeys[ib]),keyC=KeyString(meshKeys[ic]),
                        score=score,inward=inward,degenerate=deg,mixedLevels=mixedLevels});
                }
                r.triangleCountUsingCellVertices=tcount;r.regularTriangleCountUsingCellVertices=reg;r.transitionTriangleCountUsingCellVertices=trans;
                r.trianglesUsingCellVertices=triList.ToArray();
                r.participatesInMixedLodTransition=(r.adjacentMixedLevelCount>0||trans>0||co>0||fi2>0);
            }
            if(failureReferences!=null)r.failureReferences=failureReferences;
            var notes=new List<string>();
            if(maxCross>1)notes.Add("At least one cell edge is crossed more than once by the analytical surface.");
            if(r.detectedInsideComponents>1||r.detectedOutsideComponents>1)notes.Add("Dense interior sampling finds more than one connected same-sign region inside the cell.");
            if(r.qefConditionNumber>1e4)notes.Add("QEF normal matrix has high condition number.");
            if(!r.qefUnconstrainedInsideCell)notes.Add("Unconstrained QEF solution lies outside the cell bounds.");
            if(r.qefAnyBoundaryClamp)notes.Add("GPU-like QEF solution touches the 0.0001/0.9999 per-axis clamp.");
            if(r.hasEmittedVertex)notes.Add("Emitted vertex and incident triangles bound read-only from the validated mesh.");
            r.notes=notes.ToArray();
            sw.Stop();r.analyticsMs=sw.Elapsed.TotalMilliseconds;
            return r;
        }
    }
}
