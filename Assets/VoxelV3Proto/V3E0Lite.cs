#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace VoxelV3Proto
{
    public static class V3E0LiteStatus
    {
        public const uint EvalOnly = 0u;
        public const uint AGraph = 1u;
        public const uint ANoRoot = 2u;
        public const uint BUnresolved = 3u;
        public const uint UUnsupported = 4u;
    }

    public static class V3E0LiteReason
    {
        public const uint None = 0u;
        public const uint UnsupportedMode = 1u;
        public const uint InvalidInterval = 2u;
        public const uint NonFinite = 3u;
        public const uint NonsmoothTie = 4u;
        public const uint DerivNotStrict = 5u;
        public const uint EndpointUnresolved = 6u;
        public const uint MixedRootRegion = 7u;
    }

    public static class V3E0LiteEvalFlags
    {
        public const uint Ok = 0u;
        public const uint Unsupported = 1u;
        public const uint Tie = 2u;
        public const uint Invalid = 4u;
        public const uint NonFinite = 8u;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct V3E0Case
    {
        public int mode;
        public int axis;
        public int op;
        public int pad;
        public Vector4 a;
        public Vector4 b;
        public Vector4 c;
        public Vector4 d;
        public Vector4 blo;
        public Vector4 bhi;

        public static V3E0Case Make(string label, int mode, int axis, int op,
            Vector4 a, Vector4 b, Vector4 c, Vector4 d, Vector3 blo, Vector3 bhi)
        {
            return new V3E0Case
            {
                mode = mode,
                axis = axis,
                op = op,
                pad = 0,
                a = a,
                b = b,
                c = c,
                d = d,
                blo = new Vector4(blo.x, blo.y, blo.z, 0f),
                bhi = new Vector4(bhi.x, bhi.y, bhi.z, 0f)
            };
        }
    }

    public sealed class V3E0LiteBatchResult
    {
        public V3E0Case[] Cases;
        public float[] FloatOut;
        public uint[] UintOut;
        public double DispatchMs;
        public double SyncMs;
        public int Count;

        public float F(int i, int off) { return FloatOut[i * 64 + off]; }
        public uint U(int i, int off) { return UintOut[i * 8 + off]; }
        public uint Flags(int i) { return U(i, 0); }
        public uint Status(int i) { return U(i, 1); }
        public uint Reason(int i) { return U(i, 2); }
        public uint SubOne(int i) { return U(i, 3); }
        public uint SubNone(int i) { return U(i, 4); }
        public uint SubUnres(int i) { return U(i, 5); }
    }

    public sealed class V3E0LiteSession : IDisposable
    {
        public const string ShaderPath = "Assets/VoxelV3Proto/Shaders/V3E0Lite.compute";
        public const int FloatStride = 64;
        public const int UintStride = 8;
        public const int CaseBytes = 112;

        readonly ComputeShader _shader;
        readonly ComputeBuffer _cases;
        readonly ComputeBuffer _floatOut;
        readonly ComputeBuffer _uintOut;
        readonly int _evalKernel;
        readonly int _graphKernel;
        readonly int _capacity;

        public int BufferCount { get { return 3; } }
        public int Capacity { get { return _capacity; } }
        public long MemoryBytes { get { return (long)_capacity * (CaseBytes + FloatStride * 4 + UintStride * 4); } }
        public double WarmupMs { get; private set; }

        public V3E0LiteSession(int capacity = 1024)
        {
            _capacity = capacity;
            _shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            if (_shader == null) throw new InvalidOperationException("E0-Lite shader not found: " + ShaderPath);
            _evalKernel = _shader.FindKernel("CSE0EvalBatch");
            _graphKernel = _shader.FindKernel("CSE0GraphCertBatch");
            _cases = new ComputeBuffer(capacity, CaseBytes);
            _floatOut = new ComputeBuffer(capacity * FloatStride, 4);
            _uintOut = new ComputeBuffer(capacity * UintStride, 4);
        }

        public V3E0LiteBatchResult RunEval(V3E0Case[] cases)
        {
            return Run(cases, _evalKernel);
        }

        public V3E0LiteBatchResult RunGraphCert(V3E0Case[] cases)
        {
            return Run(cases, _graphKernel);
        }

        // First dispatch on D3D12 can include pipeline-state creation.
        // Warm both kernels once so the reported timings are steady-state dispatches.
        public void Warmup()
        {
            var probe = new[]
            {
                V3E0Case.Make("", 0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1))
            };
            var sw = Stopwatch.StartNew();
            Run(probe, _evalKernel);
            Run(probe, _graphKernel);
            sw.Stop();
            WarmupMs = sw.Elapsed.TotalMilliseconds;
        }

        V3E0LiteBatchResult Run(V3E0Case[] cases, int kernel)
        {
            if (cases == null) throw new ArgumentNullException("cases");
            if (cases.Length > _capacity) throw new InvalidOperationException("E0-Lite batch exceeds capacity");
            int n = cases.Length;
            _cases.SetData(cases);
            _shader.SetInt("E0CaseCount", n);
            _shader.SetBuffer(kernel, "E0Cases", _cases);
            _shader.SetBuffer(kernel, "E0FloatOut", _floatOut);
            _shader.SetBuffer(kernel, "E0UintOut", _uintOut);

            int groups = (n + 63) / 64;
            var swDispatch = Stopwatch.StartNew();
            _shader.Dispatch(kernel, groups, 1, 1);
            swDispatch.Stop();

            var swSync = Stopwatch.StartNew();
            var floats = new float[n * FloatStride];
            var uints = new uint[n * UintStride];
            if (n > 0)
            {
                _floatOut.GetData(floats, 0, 0, n * FloatStride);
                _uintOut.GetData(uints, 0, 0, n * UintStride);
            }
            swSync.Stop();

            return new V3E0LiteBatchResult
            {
                Cases = cases,
                FloatOut = floats,
                UintOut = uints,
                DispatchMs = swDispatch.Elapsed.TotalMilliseconds,
                SyncMs = swSync.Elapsed.TotalMilliseconds,
                Count = n
            };
        }

        public void Dispose()
        {
            _cases.Release();
            _floatOut.Release();
            _uintOut.Release();
        }
    }

    // Independent CPU reference using double endpoints and outward rounding.
    // It is used only to validate the GPU float32 interval enclosure.
    public struct DInterval
    {
        public double Lo;
        public double Hi;

        public static DInterval Invalid { get { return new DInterval { Lo = 1.0, Hi = -1.0 }; } }
        public bool Valid { get { return Lo <= Hi && !double.IsNaN(Lo) && !double.IsNaN(Hi); } }
        public double Width { get { return Hi - Lo; } }
    }

    public struct V3E0CpuEval
    {
        public DInterval f;
        public DInterval gx, gy, gz;
        public DInterval hxx, hxy, hxz, hyy, hyz, hzz;
        public uint flags;
    }

    public static class V3E0CpuRef
    {
        public static DInterval Make(double lo, double hi)
        {
            if (double.IsNaN(lo) || double.IsNaN(hi) || lo > hi) return DInterval.Invalid;
            return new DInterval { Lo = lo, Hi = hi };
        }

        public static DInterval Const(double c)
        {
            if (double.IsNaN(c)) return DInterval.Invalid;
            return Make(c, c);
        }

        static double NextUp(double x)
        {
            if (double.IsNaN(x) || x == double.PositiveInfinity) return x;
            if (x == 0.0) return double.Epsilon;
            long bits = BitConverter.DoubleToInt64Bits(x);
            if (bits >= 0) bits++;
            else bits--;
            return BitConverter.Int64BitsToDouble(bits);
        }

        static double NextDown(double x)
        {
            if (double.IsNaN(x) || x == double.NegativeInfinity) return x;
            if (x == 0.0) return -double.Epsilon;
            long bits = BitConverter.DoubleToInt64Bits(x);
            if (bits >= 0) bits--;
            else bits++;
            return BitConverter.Int64BitsToDouble(bits);
        }

        static DInterval RoundOut(double lo, double hi, int steps)
        {
            if (double.IsNaN(lo) || double.IsNaN(hi)) return DInterval.Invalid;
            if (lo == double.PositiveInfinity) lo = double.MaxValue;
            if (hi == double.NegativeInfinity) hi = -double.MaxValue;
            for (int i = 0; i < steps; i++)
            {
                lo = NextDown(lo);
                hi = NextUp(hi);
            }
            return Make(lo, hi);
        }

        public static DInterval Add(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            return RoundOut(a.Lo + b.Lo, a.Hi + b.Hi, 2);
        }

        public static DInterval Sub(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            return RoundOut(a.Lo - b.Hi, a.Hi - b.Lo, 2);
        }

        public static DInterval Mul(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            double p0 = a.Lo * b.Lo, p1 = a.Lo * b.Hi, p2 = a.Hi * b.Lo, p3 = a.Hi * b.Hi;
            if (double.IsNaN(p0) || double.IsNaN(p1) || double.IsNaN(p2) || double.IsNaN(p3)) return DInterval.Invalid;
            double mn = Math.Min(Math.Min(p0, p1), Math.Min(p2, p3));
            double mx = Math.Max(Math.Max(p0, p1), Math.Max(p2, p3));
            return RoundOut(mn, mx, 2);
        }

        public static DInterval Square(DInterval a)
        {
            if (!a.Valid) return DInterval.Invalid;
            double l2 = a.Lo * a.Lo, h2 = a.Hi * a.Hi;
            if (double.IsNaN(l2) || double.IsNaN(h2)) return DInterval.Invalid;
            if (a.Lo <= 0.0 && a.Hi >= 0.0) return RoundOut(0.0, Math.Max(l2, h2), 2);
            return RoundOut(Math.Min(l2, h2), Math.Max(l2, h2), 2);
        }

        public static DInterval Div(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            if (b.Lo <= 0.0 && b.Hi >= 0.0) return DInterval.Invalid;
            double q0 = a.Lo / b.Lo, q1 = a.Lo / b.Hi, q2 = a.Hi / b.Lo, q3 = a.Hi / b.Hi;
            if (double.IsNaN(q0) || double.IsNaN(q1) || double.IsNaN(q2) || double.IsNaN(q3)) return DInterval.Invalid;
            double mn = Math.Min(Math.Min(q0, q1), Math.Min(q2, q3));
            double mx = Math.Max(Math.Max(q0, q1), Math.Max(q2, q3));
            return RoundOut(mn, mx, 4);
        }

        public static DInterval Min(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            return Make(Math.Min(a.Lo, b.Lo), Math.Min(a.Hi, b.Hi));
        }

        public static DInterval Max(DInterval a, DInterval b)
        {
            if (!a.Valid || !b.Valid) return DInterval.Invalid;
            return Make(Math.Max(a.Lo, b.Lo), Math.Max(a.Hi, b.Hi));
        }

        public static DInterval MulC(DInterval a, double c) { return Mul(a, Const(c)); }

        static DInterval Sum(params DInterval[] terms)
        {
            DInterval s = Const(0.0);
            for (int i = 0; i < terms.Length; i++) s = Add(s, terms[i]);
            return s;
        }

        static DInterval AffineValue(DInterval px, DInterval py, DInterval pz, Vector4 A, Vector4 B)
        {
            DInterval dx = Sub(px, Const(A.x));
            DInterval dy = Sub(py, Const(A.y));
            DInterval dz = Sub(pz, Const(A.z));
            return Sum(Mul(dx, Const(B.x)), Mul(dy, Const(B.y)), Mul(dz, Const(B.z)));
        }

        static V3E0CpuEval EvalAffine(DInterval px, DInterval py, DInterval pz, Vector4 A, Vector4 B)
        {
            var r = new V3E0CpuEval();
            r.f = AffineValue(px, py, pz, A, B);
            r.gx = Const(B.x); r.gy = Const(B.y); r.gz = Const(B.z);
            r.hxx = r.hxy = r.hxz = r.hyy = r.hyz = r.hzz = Const(0.0);
            r.flags = 0u;
            return r;
        }

        static V3E0CpuEval EvalSphere(DInterval px, DInterval py, DInterval pz, Vector4 A)
        {
            var r = new V3E0CpuEval();
            DInterval dx = Sub(px, Const(A.x));
            DInterval dy = Sub(py, Const(A.y));
            DInterval dz = Sub(pz, Const(A.z));
            r.f = Sub(Sum(Square(dx), Square(dy), Square(dz)), Square(Const(A.w)));
            r.gx = MulC(dx, 2.0); r.gy = MulC(dy, 2.0); r.gz = MulC(dz, 2.0);
            r.hxx = Const(2.0); r.hyy = Const(2.0); r.hzz = Const(2.0);
            r.hxy = r.hxz = r.hyz = Const(0.0);
            r.flags = 0u;
            return r;
        }

        static DInterval QuadValue(DInterval x, DInterval y, DInterval z, Vector4 A, Vector4 B, Vector4 C)
        {
            DInterval qxx = Const(A.x), qyy = Const(A.y), qzz = Const(A.z), qxy = Const(A.w);
            DInterval qxz = Const(B.x), qyz = Const(B.y), lx = Const(B.z), ly = Const(B.w);
            DInterval lz = Const(C.x), cc = Const(C.y);
            return Sum(
                Mul(qxx, Square(x)), Mul(qyy, Square(y)), Mul(qzz, Square(z)),
                Mul(qxy, Mul(x, y)), Mul(qxz, Mul(x, z)), Mul(qyz, Mul(y, z)),
                Mul(lx, x), Mul(ly, y), Mul(lz, z), cc);
        }

        static void QuadGrad(DInterval x, DInterval y, DInterval z, Vector4 A, Vector4 B, Vector4 C,
            out DInterval gx, out DInterval gy, out DInterval gz)
        {
            DInterval qxx = Const(A.x), qyy = Const(A.y), qzz = Const(A.z), qxy = Const(A.w);
            DInterval qxz = Const(B.x), qyz = Const(B.y), lx = Const(B.z), ly = Const(B.w), lz = Const(C.x);
            gx = Sum(MulC(Mul(qxx, x), 2.0), Mul(qxy, y), Mul(qxz, z), lx);
            gy = Sum(Mul(qxy, x), MulC(Mul(qyy, y), 2.0), Mul(qyz, z), ly);
            gz = Sum(Mul(qxz, x), Mul(qyz, y), MulC(Mul(qzz, z), 2.0), lz);
        }

        static V3E0CpuEval EvalQuadratic(DInterval px, DInterval py, DInterval pz, Vector4 A, Vector4 B, Vector4 C,
            Vector3 blo, Vector3 bhi)
        {
            var r = new V3E0CpuEval();
            double mx = 0.5 * blo.x + 0.5 * bhi.x;
            double my = 0.5 * blo.y + 0.5 * bhi.y;
            double mz = 0.5 * blo.z + 0.5 * bhi.z;
            DInterval cx = Const(mx), cy = Const(my), cz = Const(mz);
            DInterval fm = QuadValue(cx, cy, cz, A, B, C);
            DInterval gmx, gmy, gmz;
            QuadGrad(cx, cy, cz, A, B, C, out gmx, out gmy, out gmz);
            DInterval hxx = MulC(Const(A.x), 2.0), hyy = MulC(Const(A.y), 2.0), hzz = MulC(Const(A.z), 2.0);
            DInterval hxy = Const(A.w), hxz = Const(B.x), hyz = Const(B.y);
            DInterval dx = Sub(px, cx), dy = Sub(py, cy), dz = Sub(pz, cz);
            DInterval quad = Sum(
                Mul(hxx, Square(dx)), Mul(hyy, Square(dy)), Mul(hzz, Square(dz)),
                MulC(Mul(hxy, Mul(dx, dy)), 2.0),
                MulC(Mul(hxz, Mul(dx, dz)), 2.0),
                MulC(Mul(hyz, Mul(dy, dz)), 2.0));
            r.f = Sum(fm, Mul(gmx, dx), Mul(gmy, dy), Mul(gmz, dz), MulC(quad, 0.5));
            r.gx = Sum(gmx, Mul(hxx, dx), Mul(hxy, dy), Mul(hxz, dz));
            r.gy = Sum(gmy, Mul(hxy, dx), Mul(hyy, dy), Mul(hyz, dz));
            r.gz = Sum(gmz, Mul(hxz, dx), Mul(hyz, dy), Mul(hzz, dz));
            r.hxx = hxx; r.hxy = hxy; r.hxz = hxz; r.hyy = hyy; r.hyz = hyz; r.hzz = hzz;
            r.flags = 0u;
            return r;
        }

        static V3E0CpuEval EvalProduct(DInterval px, DInterval py, DInterval pz, Vector4 A, Vector4 B, Vector4 C, Vector4 D)
        {
            var r = new V3E0CpuEval();
            DInterval l1 = AffineValue(px, py, pz, A, B);
            DInterval l2 = AffineValue(px, py, pz, C, D);
            r.f = Mul(l1, l2);
            DInterval n1x = Const(B.x), n1y = Const(B.y), n1z = Const(B.z);
            DInterval n2x = Const(D.x), n2y = Const(D.y), n2z = Const(D.z);
            r.gx = Sum(Mul(l2, n1x), Mul(l1, n2x));
            r.gy = Sum(Mul(l2, n1y), Mul(l1, n2y));
            r.gz = Sum(Mul(l2, n1z), Mul(l1, n2z));
            r.hxx = MulC(Mul(n1x, n2x), 2.0);
            r.hyy = MulC(Mul(n1y, n2y), 2.0);
            r.hzz = MulC(Mul(n1z, n2z), 2.0);
            r.hxy = Sum(Mul(n1x, n2y), Mul(n2x, n1y));
            r.hxz = Sum(Mul(n1x, n2z), Mul(n2x, n1z));
            r.hyz = Sum(Mul(n1y, n2z), Mul(n2y, n1z));
            r.flags = 0u;
            return r;
        }

        static V3E0CpuEval EvalMinMax(DInterval px, DInterval py, DInterval pz, Vector4 A, Vector4 B, Vector4 C, Vector4 D, int op)
        {
            V3E0CpuEval e1 = EvalAffine(px, py, pz, A, B);
            V3E0CpuEval e2 = EvalAffine(px, py, pz, C, D);
            var r = new V3E0CpuEval();
            r.gx = r.gy = r.gz = Const(0.0);
            r.hxx = r.hxy = r.hxz = r.hyy = r.hyz = r.hzz = Const(0.0);
            r.flags = 0u;
            if (op == 0)
            {
                r.f = Min(e1.f, e2.f);
                if (e1.f.Hi < e2.f.Lo)
                {
                    r.gx = e1.gx; r.gy = e1.gy; r.gz = e1.gz;
                    r.hxx = e1.hxx; r.hxy = e1.hxy; r.hxz = e1.hxz; r.hyy = e1.hyy; r.hyz = e1.hyz; r.hzz = e1.hzz;
                }
                else if (e2.f.Hi < e1.f.Lo)
                {
                    r.gx = e2.gx; r.gy = e2.gy; r.gz = e2.gz;
                    r.hxx = e2.hxx; r.hxy = e2.hxy; r.hxz = e2.hxz; r.hyy = e2.hyy; r.hyz = e2.hyz; r.hzz = e2.hzz;
                }
                else r.flags |= V3E0LiteEvalFlags.Tie;
            }
            else
            {
                r.f = Max(e1.f, e2.f);
                if (e1.f.Lo > e2.f.Hi)
                {
                    r.gx = e1.gx; r.gy = e1.gy; r.gz = e1.gz;
                    r.hxx = e1.hxx; r.hxy = e1.hxy; r.hxz = e1.hxz; r.hyy = e1.hyy; r.hyz = e1.hyz; r.hzz = e1.hzz;
                }
                else if (e2.f.Lo > e1.f.Hi)
                {
                    r.gx = e2.gx; r.gy = e2.gy; r.gz = e2.gz;
                    r.hxx = e2.hxx; r.hxy = e2.hxy; r.hxz = e2.hxz; r.hyy = e2.hyy; r.hyz = e2.hyz; r.hzz = e2.hzz;
                }
                else r.flags |= V3E0LiteEvalFlags.Tie;
            }
            return r;
        }

        static bool Finite(DInterval a)
        {
            return a.Valid && !double.IsInfinity(a.Lo) && !double.IsInfinity(a.Hi);
        }

        public static V3E0CpuEval EvalField(V3E0Case c)
        {
            DInterval px = Make(c.blo.x, c.bhi.x);
            DInterval py = Make(c.blo.y, c.bhi.y);
            DInterval pz = Make(c.blo.z, c.bhi.z);
            V3E0CpuEval r;
            if (c.mode == 0) r = EvalAffine(px, py, pz, c.a, c.b);
            else if (c.mode == 1) r = EvalSphere(px, py, pz, c.a);
            else if (c.mode == 2) r = EvalQuadratic(px, py, pz, c.a, c.b, c.c, new Vector3(c.blo.x, c.blo.y, c.blo.z), new Vector3(c.bhi.x, c.bhi.y, c.bhi.z));
            else if (c.mode == 3) r = EvalProduct(px, py, pz, c.a, c.b, c.c, c.d);
            else if (c.mode == 4) r = EvalMinMax(px, py, pz, c.a, c.b, c.c, c.d, c.op);
            else
            {
                r = new V3E0CpuEval();
                r.f = DInterval.Invalid;
                r.gx = r.gy = r.gz = Const(0.0);
                r.hxx = r.hxy = r.hxz = r.hyy = r.hyz = r.hzz = Const(0.0);
                r.flags = V3E0LiteEvalFlags.Unsupported;
                return r;
            }
            if (!r.f.Valid || !r.gx.Valid || !r.gy.Valid || !r.gz.Valid ||
                !r.hxx.Valid || !r.hxy.Valid || !r.hxz.Valid || !r.hyy.Valid || !r.hyz.Valid || !r.hzz.Valid)
                r.flags |= V3E0LiteEvalFlags.Invalid;
            if (!Finite(r.f) || !Finite(r.gx) || !Finite(r.gy) || !Finite(r.gz) ||
                !Finite(r.hxx) || !Finite(r.hxy) || !Finite(r.hxz) || !Finite(r.hyy) || !Finite(r.hyz) || !Finite(r.hzz))
                r.flags |= V3E0LiteEvalFlags.NonFinite;
            return r;
        }

        // Direct value and one-axis derivative reference for the lightweight graph kernel.
        public static bool EvalGraphRef(V3E0Case c, out DInterval f, out DInterval deriv)
        {
            f = DInterval.Invalid;
            deriv = DInterval.Invalid;
            DInterval px = Make(c.blo.x, c.bhi.x);
            DInterval py = Make(c.blo.y, c.bhi.y);
            DInterval pz = Make(c.blo.z, c.bhi.z);
            if (c.mode == 0)
            {
                f = AffineValue(px, py, pz, c.a, c.b);
                deriv = Const(c.axis == 0 ? c.b.x : (c.axis == 1 ? c.b.y : c.b.z));
                return f.Valid && deriv.Valid;
            }
            if (c.mode == 1)
            {
                DInterval dx = Sub(px, Const(c.a.x));
                DInterval dy = Sub(py, Const(c.a.y));
                DInterval dz = Sub(pz, Const(c.a.z));
                f = Sub(Sum(Square(dx), Square(dy), Square(dz)), Square(Const(c.a.w)));
                DInterval d = c.axis == 0 ? dx : (c.axis == 1 ? dy : dz);
                deriv = MulC(d, 2.0);
                return f.Valid && deriv.Valid;
            }
            if (c.mode == 2)
            {
                f = QuadValue(px, py, pz, c.a, c.b, c.c);
                DInterval gx, gy, gz;
                QuadGrad(px, py, pz, c.a, c.b, c.c, out gx, out gy, out gz);
                deriv = c.axis == 0 ? gx : (c.axis == 1 ? gy : gz);
                return f.Valid && deriv.Valid;
            }
            if (c.mode == 3)
            {
                DInterval l1 = AffineValue(px, py, pz, c.a, c.b);
                DInterval l2 = AffineValue(px, py, pz, c.c, c.d);
                f = Mul(l1, l2);
                DInterval n1, n2;
                if (c.axis == 0) { n1 = Const(c.b.x); n2 = Const(c.d.x); }
                else if (c.axis == 1) { n1 = Const(c.b.y); n2 = Const(c.d.y); }
                else { n1 = Const(c.b.z); n2 = Const(c.d.z); }
                deriv = Sum(Mul(l2, n1), Mul(l1, n2));
                return f.Valid && deriv.Valid;
            }
            if (c.mode == 4)
            {
                DInterval f1 = AffineValue(px, py, pz, c.a, c.b);
                DInterval f2 = AffineValue(px, py, pz, c.c, c.d);
                f = c.op == 0 ? Min(f1, f2) : Max(f1, f2);
                deriv = Const(0.0);
                return f.Valid;
            }
            return false;
        }

        public static bool Contains(float gpuLo, float gpuHi, DInterval cpu)
        {
            if (float.IsNaN(gpuLo) || float.IsNaN(gpuHi) || gpuLo > gpuHi) return false;
            if (!cpu.Valid) return true;
            return (double)gpuLo <= cpu.Lo && (double)gpuHi >= cpu.Hi;
        }
    }
}
#endif
