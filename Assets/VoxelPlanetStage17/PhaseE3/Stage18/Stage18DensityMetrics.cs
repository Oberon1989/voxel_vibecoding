using System;
using UnityEngine;

namespace VoxelPlanetStage17.Stage18
{
    [Serializable]
    public sealed class DensityComponentSpec
    {
        public float amplitude;      // world units
        public float wavelength;     // world units
        public float lambdaOverH;
        public float amplitudeOverH;
        public float phase;
        public Vector3 direction;    // unit direction
        public Vector3 k;            // rad / world unit
    }

    [Serializable]
    public sealed class DensityFieldSpec
    {
        public string id, mode, description;
        public int level;
        public float h, sampleSpacing;
        public DensityComponentSpec[] components;
    }

    [Serializable]
    public sealed class DensityAccuracy
    {
        public bool computed;
        public int usedVertices, sampledTriangles, levelVertices;
        public double maxRadialError, rmsRadialError, meanRadialError;
        public double maxCentroidRadialError, rmsCentroidRadialError;
        public double maxNormalErrorDeg, meanNormalErrorDeg;
        public int verticesOutsideTolerance, centroidsOutsideTolerance;
        public int transitionVertices;
        public double transitionMaxRadialError, transitionRmsRadialError;
        public int[] perLevelVertices = new int[10];
        public double[] perLevelMaxRadialError = new double[10];
        public double[] perLevelRmsRadialError = new double[10];
        public double toleranceMaxRadial, toleranceRmsRadial, toleranceMeanNormalDeg, toleranceMaxNormalDeg;
        public bool withinTolerance;
        public double analyticCPU_ms;
        public string method = "CPU diagnostic only: independent dense bisection of the analytical sphere+sinusoid field along emitted vertex/centroid directions; analytic gradient normals; no production geometry";
    }

    // CPU diagnostic only. Never used to build or repair production geometry.
    public static class Stage18DensityMetrics
    {
        static double D(Vector3 u,double r,DensityComponentSpec[] c)
        {
            double disp=0.0;
            for(int i=0;i<c.Length;i++){
                var q=c[i];
                double arg=r*(q.k.x*u.x+q.k.y*u.y+q.k.z*u.z)+q.phase;
                disp+=q.amplitude*Math.Sin(arg);
            }
            return r-500.0-disp;
        }

        static double Root(Vector3 u,double hint,DensityComponentSpec[] c)
        {
            double sum=0.0;
            for(int i=0;i<c.Length;i++)sum+=Math.Abs(c[i].amplitude);
            double lo=Math.Max(1.0,500.0-sum-30.0), hi=500.0+sum+30.0;
            for(int ex=0;ex<6;ex++){
                if(D(u,lo,c)<=0.0 && D(u,hi,c)>=0.0)break;
                lo=Math.Max(1.0,lo-2.0*(hi-lo));
                hi=hi+2.0*(hi-lo);
            }
            double dlo=D(u,lo,c), dhi=D(u,hi,c);
            if(dlo>0.0 || dhi<0.0){
                // A folded radial field can have multiple roots. Find a sign
                // change bracket and pick the root nearest the suggested radius.
                int n=128; double best=double.NaN,bestDist=double.MaxValue;
                double prevR=lo,prevD=dlo;
                for(int i=1;i<=n;i++){
                    double rr=lo+(hi-lo)*i/n;
                    double dd=D(u,rr,c);
                    if((prevD<=0.0 && dd>=0.0)||(prevD>=0.0 && dd<=0.0)){
                        double a=prevR,b=rr,da=prevD;
                        for(int k=0;k<48;k++){double m=0.5*(a+b);double dm=D(u,m,c);if((da<=0.0)==(dm<=0.0)){a=m;da=dm;}else b=m;}
                        double root=0.5*(a+b);double dist=Math.Abs(root-hint);
                        if(dist<bestDist){bestDist=dist;best=root;}
                    }
                    prevR=rr;prevD=dd;
                }
                if(!double.IsNaN(best))return best;
                return double.NaN;
            }
            for(int k=0;k<56;k++){
                double m=0.5*(lo+hi);
                if(D(u,m,c)<0.0)lo=m;else hi=m;
            }
            return 0.5*(lo+hi);
        }

        static Vector3 AnalyticNormal(Vector3 u,double r,DensityComponentSpec[] c)
        {
            double gx=u.x,gy=u.y,gz=u.z;
            Vector3 p=u*(float)r;
            for(int i=0;i<c.Length;i++){
                var q=c[i];
                double arg=(q.k.x*p.x+q.k.y*p.y+q.k.z*p.z)+q.phase;
                double coef=q.amplitude*Math.Cos(arg);
                gx-=coef*q.k.x;gy-=coef*q.k.y;gz-=coef*q.k.z;
            }
            double len=Math.Sqrt(gx*gx+gy*gy+gz*gz);
            if(len<1e-12)return u;
            return new Vector3((float)(gx/len),(float)(gy/len),(float)(gz/len));
        }

        public static DensityAccuracy Compute(Vector4[] v,uint[] ix,Stage18Validator.Box[] keys,
            DensityFieldSpec field,Stage18Validator.Result validation,float h)
        {
            var r=new DensityAccuracy{computed=true};
            r.toleranceMaxRadial=0.25*h;
            r.toleranceRmsRadial=0.125*h;
            r.toleranceMeanNormalDeg=15.0;
            r.toleranceMaxNormalDeg=45.0;
            if(field==null || field.components==null)field=new DensityFieldSpec{components=new DensityComponentSpec[0]};
            var comps=field.components??new DensityComponentSpec[0];
            int nv=Math.Min(v.Length,keys.Length);
            var used=new bool[nv];
            for(int t=0;t+2<ix.Length;t+=3){used[ix[t]]=true;used[ix[t+1]]=true;used[ix[t+2]]=true;}
            var normals=new Vector3[nv];
            var mixed=new bool[nv];
            int nt=ix.Length/3;
            for(int t=0;t<ix.Length;t+=3){
                int a=(int)ix[t],b=(int)ix[t+1],c=(int)ix[t+2];
                Vector3 pa=v[a],pb=v[b],pc=v[c];
                Vector3 fn=Vector3.Cross(pb-pa,pc-pa);
                normals[a]+=fn;normals[b]+=fn;normals[c]+=fn;
                uint la=keys[a].level,lb=keys[b].level,lc=keys[c].level;
                if(la!=lb || lb!=lc){mixed[a]=true;mixed[b]=true;mixed[c]=true;}
            }
            var sw=System.Diagnostics.Stopwatch.StartNew();
            double sumErr=0.0,sumSq=0.0,maxErr=0.0;
            double sumN=0.0,maxN=0.0;int normalCount=0;
            var sumSqL=new double[10];
            var sumNL=new double[10];
            double transSq=0.0,transMax=0.0;
            for(int i=0;i<nv;i++){
                if(!used[i])continue;
                Vector3 p=v[i];
                float len=p.magnitude;
                if(!(len>1e-6f) || float.IsNaN(len) || float.IsInfinity(len))continue;
                Vector3 u=p/len;
                double trueR=Root(u,len,comps);
                if(double.IsNaN(trueR))continue;
                double err=Math.Abs((double)len-trueR);
                if(err>maxErr)maxErr=err;sumErr+=err;sumSq+=err*err;
                if(err>r.toleranceMaxRadial)r.verticesOutsideTolerance++;
                r.usedVertices++;
                int li=(int)keys[i].level-5;
                if(li>=0 && li<10){
                    r.levelVertices++;
                    r.perLevelVertices[li]++;
                    if(err>r.perLevelMaxRadialError[li])r.perLevelMaxRadialError[li]=err;
                    sumSqL[li]+=err*err;sumNL[li]+=err;
                }
                if(mixed[i]){
                    r.transitionVertices++;
                    if(err>transMax)transMax=err;transSq+=err*err;
                }
                Vector3 mn=normals[i];
                if(mn.sqrMagnitude>1e-20f){
                    mn.Normalize();
                    Vector3 an=AnalyticNormal(u,trueR,comps);
                    double dot=Math.Max(-1.0,Math.Min(1.0,(double)Vector3.Dot(mn,an)));
                    double deg=Math.Acos(dot)*180.0/Math.PI;
                    if(deg>maxN)maxN=deg;sumN+=deg;normalCount++;
                }
            }
            double triSum=0.0,triSq=0.0,triMax=0.0;int triCount=0;
            for(int t=0;t+2<ix.Length;t+=3){
                int a=(int)ix[t],b=(int)ix[t+1],c=(int)ix[t+2];
                Vector3 cen=(v[a]+v[b]+v[c])/3f;
                float len=cen.magnitude;
                if(!(len>1e-6f))continue;
                Vector3 u=cen/len;
                double trueR=Root(u,len,comps);
                if(double.IsNaN(trueR))continue;
                double err=Math.Abs((double)len-trueR);
                if(err>triMax)triMax=err;triSum+=err;triSq+=err*err;triCount++;
                if(err>r.toleranceMaxRadial)r.centroidsOutsideTolerance++;
            }
            sw.Stop();
            r.analyticCPU_ms=sw.Elapsed.TotalMilliseconds;
            r.sampledTriangles=triCount;
            if(r.usedVertices>0){
                r.maxRadialError=maxErr;
                r.meanRadialError=sumErr/r.usedVertices;
                r.rmsRadialError=Math.Sqrt(sumSq/r.usedVertices);
                if(normalCount>0){r.maxNormalErrorDeg=maxN;r.meanNormalErrorDeg=sumN/normalCount;}
                if(r.transitionVertices>0){
                    r.transitionMaxRadialError=transMax;
                    r.transitionRmsRadialError=Math.Sqrt(transSq/r.transitionVertices);
                }
                for(int l=0;l<10;l++)if(r.perLevelVertices[l]>0)
                    r.perLevelRmsRadialError[l]=Math.Sqrt(sumSqL[l]/r.perLevelVertices[l]);
            }
            if(triCount>0){
                r.maxCentroidRadialError=triMax;
                r.rmsCentroidRadialError=Math.Sqrt(triSq/triCount);
            }
            r.withinTolerance=validation!=null && validation.passed &&
                r.usedVertices>0 && r.maxRadialError<=r.toleranceMaxRadial &&
                r.rmsRadialError<=r.toleranceRmsRadial &&
                r.meanNormalErrorDeg<=r.toleranceMeanNormalDeg &&
                r.maxNormalErrorDeg<=r.toleranceMaxNormalDeg &&
                validation.missingRaySamples==0 && validation.rayMultipleHits==0;
            return r;
        }
    }
}
