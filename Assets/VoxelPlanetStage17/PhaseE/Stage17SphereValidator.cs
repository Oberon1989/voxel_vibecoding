using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Globalization;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseE
{
    // Independent diagnostic only. Reads the emitted GPU vertices and indices.
    // It does not create, repair or publish any geometry.
    public static class Stage17SphereValidator
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Box { public uint x,y,z,level; }
        [Serializable] public sealed class Result
        {
            public bool passed;
            public int candidateVertices,usedVertices,triangles,edges,components,euler;
            public int boundaryEdges,unexplainedInternalBoundaryEdges,nonManifoldEdges,edgesUsedOverTwice,
                edgesUsedOnce,edgesUsedZero, windingConflicts,flippedTriangles,degenerateTriangles,
                zeroAreaTriangles,duplicateTriangles,invalidVertexIndices,invalidTriangleIndices,
                invalidPositions,unsupportedConfigurations,missingRaySamples,transitionCracks;
            public int raySamples,rayMultipleHits;
            public float maxRadialDeviation;
            public double edgeMs,vertexMs,triangleMs,edgesMs,rootsMs,rayMs,hashMs;
            public string geometrySHA256;
        }
        struct Edge { public int uses,orientation,firstTriangle; }
        sealed class EdgeComparer : IEqualityComparer<ulong>
        {
            public bool Equals(ulong a,ulong b){return a==b;}
            public int GetHashCode(ulong k){
                ulong x=k;x^=x>>33;x*=0xff51afd7ed558ccdUL;x^=x>>33;x*=0xc4ceb9fe1a85ec53UL;x^=x>>33;
                return unchecked((int)x);
            }
        }
        static int Root(int[] parent,int x) { while(parent[x]!=x){parent[x]=parent[parent[x]];x=parent[x];}return x; }
        static void Join(int[] parent,int a,int b) { a=Root(parent,a);b=Root(parent,b);if(a!=b)parent[b]=a; }
        static string Location(int i,Vector4[] p,Box[] keys)
        {
            if(i<0 || i>=p.Length)return "unavailable";
            var k=keys[i];var v=p[i];
            return string.Format(CultureInfo.InvariantCulture,
                "node=({0},{1},{2},L{3}) world=({4:R},{5:R},{6:R})",k.x,k.y,k.z,k.level,v.x,v.y,v.z);
        }
        static ulong EdgeKey(int a,int b) => ((ulong)(uint)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
        static void DumpRaw(string rejectionPath,Vector4[] p,uint[] indices,Box[] boxes)
        {
            string name="rawmesh-"+Path.GetFileName(rejectionPath).Replace("rejections-","").Replace(".txt",".bin");
            using(var w=new BinaryWriter(new FileStream(Path.Combine(Path.GetDirectoryName(rejectionPath),name),FileMode.CreateNew,FileAccess.Write)))
            {
                w.Write(p.Length);w.Write(indices.Length);
                for(int i=0;i<p.Length;i++){
                    w.Write(p[i].x);w.Write(p[i].y);w.Write(p[i].z);w.Write(p[i].w);
                    w.Write(boxes[i].x);w.Write(boxes[i].y);w.Write(boxes[i].z);w.Write(boxes[i].level);
                }
                foreach(uint i in indices)w.Write(i);
            }
        }
        static string Hash(Vector4[] p,uint[] indices,Box[] boxes)
        {
            using(var sha=SHA256.Create()){
                using(var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write))
                using(var w=new BinaryWriter(stream)){
                    w.Write(p.Length);w.Write(indices.Length);
                    for(int i=0;i<p.Length;i++){
                        w.Write(p[i].x);w.Write(p[i].y);w.Write(p[i].z);w.Write(p[i].w);
                        w.Write(boxes[i].x);w.Write(boxes[i].y);w.Write(boxes[i].z);w.Write(boxes[i].level);
                    }
                    foreach(uint i in indices)w.Write(i);
                    w.Flush();stream.FlushFinalBlock();
                    return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
                }
            }
        }
        static void CubeUV(Vector3 p,out int face,out float u,out float v)
        {
            float ax=Mathf.Abs(p.x),ay=Mathf.Abs(p.y),az=Mathf.Abs(p.z);
            if(ax>=ay && ax>=az){face=p.x>=0?0:1;u=p.z/ax;v=p.y/ax;}
            else if(ay>=az){face=p.y>=0?2:3;u=p.x/ay;v=p.z/ay;}
            else {face=p.z>=0?4:5;u=p.x/az;v=p.y/az;}
            u=Mathf.Clamp01(u*.5f+.5f);v=Mathf.Clamp01(v*.5f+.5f);
        }
        static bool Ray(Vector3 d,Vector3 a,Vector3 b,Vector3 c,out float t)
        {
            t=0;Vector3 e=b-a,f=c-a,h=Vector3.Cross(d,f);
            float det=Vector3.Dot(e,h);if(Mathf.Abs(det)<1e-8f)return false;
            float inv=1/det;Vector3 s=-a;float u=inv*Vector3.Dot(s,h);
            if(u<0 || u>1)return false;
            Vector3 q=Vector3.Cross(s,e);float v=inv*Vector3.Dot(d,q);
            if(v<0 || u+v>1)return false;
            t=inv*Vector3.Dot(f,q);return t>0;
        }
        public static Result Validate(Vector4[] vertices,uint[] indices,Box[] keys,string rejectionPath)
        {
            var r=new Result{candidateVertices=vertices.Length,triangles=indices.Length/3};
            var phaseWatch=System.Diagnostics.Stopwatch.StartNew();
            if(keys.Length!=vertices.Length)throw new ArgumentException("Identity count");
            var parent=new int[vertices.Length];var used=new bool[vertices.Length];
            for(int i=0;i<parent.Length;i++)parent[i]=i;
            var edges=new Dictionary<ulong,Edge>(new EdgeComparer());
            var triangles=new HashSet<(int,int,int)>();
            using(var log=new StreamWriter(new FileStream(rejectionPath,FileMode.CreateNew,FileAccess.Write))){
                void Reject(string reason,int triangle,int a,int b=-1)
                {
                    log.WriteLine($"{reason}\ttriangle={triangle}\t{Location(a,vertices,keys)}\tother={Location(b,vertices,keys)}\texpected=false");
                }
                for(int i=0;i<vertices.Length;i++){
                    var p=vertices[i];var k=keys[i];
                    bool finite=!(float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||
                                  float.IsInfinity(p.x)||float.IsInfinity(p.y)||float.IsInfinity(p.z));
                    if(!finite || k.level<5 || k.level>13){
                        r.invalidPositions++;Reject("invalid position or level", -1,i);continue;
                    }
                    if(p.w!=0)r.maxRadialDeviation=Mathf.Max(r.maxRadialDeviation,Mathf.Abs(new Vector3(p.x,p.y,p.z).magnitude-500));
                }
                r.vertexMs=phaseWatch.Elapsed.TotalMilliseconds;phaseWatch.Restart();
                if(indices.Length%3!=0){r.invalidTriangleIndices++;log.WriteLine("index count is not divisible by three");}
                for(int t=0;t+2<indices.Length;t+=3){
                    uint ua=indices[t],ub=indices[t+1],uc=indices[t+2];
                    if(ua>=vertices.Length || ub>=vertices.Length || uc>=vertices.Length){
                        r.invalidVertexIndices+=(ua>=vertices.Length?1:0)+(ub>=vertices.Length?1:0)+(uc>=vertices.Length?1:0);
                        r.invalidTriangleIndices++;Reject("invalid index",t/3,-1);continue;
                    }
                    int a=(int)ua,b=(int)ub,c=(int)uc;
                    if(a==b || b==c || c==a){r.degenerateTriangles++;Reject("repeated index",t/3,a,b);continue;}
                    int x=Math.Min(a,Math.Min(b,c)),z=Math.Max(a,Math.Max(b,c)),y=a+b+c-x-z;
                    if(!triangles.Add((x,y,z))){r.duplicateTriangles++;Reject("duplicate triangle",t/3,a,b);}
                    Vector3 pa=vertices[a],pb=vertices[b],pc=vertices[c];
                    Vector3 normal=Vector3.Cross(pb-pa,pc-pa);
                    if(normal.sqrMagnitude==0){r.zeroAreaTriangles++;r.degenerateTriangles++;Reject("zero area",t/3,a,b);}
                    else if(Vector3.Dot(normal,pa+pb+pc)<=0){
                        r.flippedTriangles++;
                        log.WriteLine("inward orientation\ttriangle="+t/3+"\t"+Location(a,vertices,keys)+
                            "\t"+Location(b,vertices,keys)+"\t"+Location(c,vertices,keys)+
                            "\tindices="+a+","+b+","+c+"\tscore="+Vector3.Dot(normal,pa+pb+pc).ToString("R",CultureInfo.InvariantCulture)+"\texpected=false");
                    }
                    used[a]=used[b]=used[c]=true;Join(parent,a,b);Join(parent,b,c);
                    for(int j=0;j<3;j++){
                        int from=j==0?a:j==1?b:c,to=j==0?b:j==1?c:a;
                        ulong key=EdgeKey(from,to);edges.TryGetValue(key,out Edge e);
                        if(e.uses==0)e.firstTriangle=t/3;
                        e.uses++;e.orientation+=from<to?1:-1;edges[key]=e;
                    }
                }
                r.triangleMs=phaseWatch.Elapsed.TotalMilliseconds;phaseWatch.Restart();
                foreach(var pair in edges){
                    int a=(int)(pair.Key>>32),b=(int)(uint)pair.Key;var e=pair.Value;
                    if(e.uses==1){r.boundaryEdges++;r.edgesUsedOnce++;r.unexplainedInternalBoundaryEdges++;
                        Reject("boundary edge",e.firstTriangle,a,b);}
                    if(e.uses>2){r.nonManifoldEdges++;r.edgesUsedOverTwice++;Reject("nonmanifold edge",e.firstTriangle,a,b);}
                    if(e.uses==2 && e.orientation!=0){r.windingConflicts++;Reject("winding conflict",e.firstTriangle,a,b);}
                }
                r.edgesMs=phaseWatch.Elapsed.TotalMilliseconds;phaseWatch.Restart();
                var roots=new HashSet<int>();
                for(int i=0;i<used.Length;i++)if(used[i]){r.usedVertices++;roots.Add(Root(parent,i));}
                r.edges=edges.Count;r.components=roots.Count;r.euler=r.usedVertices-r.edges+r.triangles;
                r.rootsMs=phaseWatch.Elapsed.TotalMilliseconds;phaseWatch.Restart();
                r.edgeMs=r.vertexMs+r.triangleMs+r.edgesMs+r.rootsMs;
                // Radial rays sample geometric coverage independently of index incidence.
                // Triangles are binned by cube-face projection; all 96 rays and the exact
                // Ray triangle test are unchanged. A triangle spanning faces is added to
                // every bin, and same-face bins include a one-cell conservative margin.
                r.raySamples=96;
                const int N=16,BinCount=6*N*N;
                var rayDirs=new Vector3[r.raySamples];
                for(int j=0;j<r.raySamples;j++){
                    float z=1-2*(j+.5f)/r.raySamples,angle=j*2.39996323f;
                    float s=Mathf.Sqrt(1-z*z);rayDirs[j]=new Vector3(s*Mathf.Cos(angle),s*Mathf.Sin(angle),z);
                }
                var bins=new List<int>[BinCount];
                for(int b=0;b<BinCount;b++)bins[b]=new List<int>();
                for(int t=0;t+2<indices.Length;t+=3){
                    uint ua=indices[t],ub=indices[t+1],uc=indices[t+2];
                    if(ua>=vertices.Length || ub>=vertices.Length || uc>=vertices.Length)continue;
                    Vector3 pa=vertices[(int)ua],pb=vertices[(int)ub],pc=vertices[(int)uc];
                    int tri=t/3;
                    if(pa.sqrMagnitude<1e-12f || pb.sqrMagnitude<1e-12f || pc.sqrMagnitude<1e-12f){
                        for(int b=0;b<BinCount;b++)bins[b].Add(tri);continue;
                    }
                    CubeUV(pa,out int fa,out float ua0,out float va0);
                    CubeUV(pb,out int fb,out float ub0,out float vb0);
                    CubeUV(pc,out int fc,out float uc0,out float vc0);
                    if(fa==fb && fa==fc){
                        float u0=Mathf.Min(ua0,Mathf.Min(ub0,uc0)),u1=Mathf.Max(ua0,Mathf.Max(ub0,uc0));
                        float v0=Mathf.Min(va0,Mathf.Min(vb0,vc0)),v1=Mathf.Max(va0,Mathf.Max(vb0,vc0));
                        int x0=Mathf.Clamp(Mathf.FloorToInt(u0*N)-1,0,N-1),x1=Mathf.Clamp(Mathf.FloorToInt(u1*N)+1,0,N-1);
                        int y0=Mathf.Clamp(Mathf.FloorToInt(v0*N)-1,0,N-1),y1=Mathf.Clamp(Mathf.FloorToInt(v1*N)+1,0,N-1);
                        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)bins[fa*N*N+x+y*N].Add(tri);
                    }else for(int b=0;b<BinCount;b++)bins[b].Add(tri);
                }
                for(int j=0;j<r.raySamples;j++){
                    Vector3 d=rayDirs[j];
                    CubeUV(d,out int face,out float uu,out float vv);
                    int cx=Mathf.Clamp((int)(uu*N),0,N-1),cy=Mathf.Clamp((int)(vv*N),0,N-1);
                    var hits=new List<float>();
                    foreach(int tri in bins[face*N*N+cx+cy*N]){
                        int t=tri*3;int a=(int)indices[t],b=(int)indices[t+1],c=(int)indices[t+2];
                        if(Ray(d,vertices[a],vertices[b],vertices[c],out float distance)){
                            bool same=false;foreach(float old in hits)if(Mathf.Abs(old-distance)<.001f)same=true;
                            if(!same)hits.Add(distance);
                        }
                    }
                    if(hits.Count==0){r.missingRaySamples++;log.WriteLine($"missing radial sample direction={d} expected=false");}
                    if(hits.Count>1){r.rayMultipleHits++;log.WriteLine($"multiple radial intersections direction={d} expected=false");}
                }
                r.rayMs=phaseWatch.Elapsed.TotalMilliseconds;phaseWatch.Restart();
            }
            r.transitionCracks=r.boundaryEdges; // All open edges are unexplained on this closed surface.
            r.geometrySHA256=Hash(vertices,indices,keys);
            r.hashMs=phaseWatch.Elapsed.TotalMilliseconds;
            if(r.flippedTriangles!=0 || r.boundaryEdges!=0 || r.nonManifoldEdges!=0 || r.windingConflicts!=0 || r.degenerateTriangles!=0)
                DumpRaw(rejectionPath,vertices,indices,keys);
            r.passed=r.triangles>0 && r.components==1 && r.euler==2 &&
                r.boundaryEdges==0 && r.nonManifoldEdges==0 && r.windingConflicts==0 &&
                r.flippedTriangles==0 && r.degenerateTriangles==0 && r.duplicateTriangles==0 &&
                r.invalidVertexIndices==0 && r.invalidTriangleIndices==0 && r.invalidPositions==0 &&
                r.missingRaySamples==0 && r.rayMultipleHits==0;
            return r;
        }
    }
}
