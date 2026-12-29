#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace VoxelV3Proto
{
    public sealed class V3E0LiteTests
    {
        static string StatusName(uint s)
        {
            switch (s)
            {
                case V3E0LiteStatus.AGraph: return "A_GRAPH";
                case V3E0LiteStatus.ANoRoot: return "A_NO_ROOT";
                case V3E0LiteStatus.BUnresolved: return "B_UNRESOLVED";
                case V3E0LiteStatus.UUnsupported: return "U_UNSUPPORTED";
                default: return "EVAL_ONLY";
            }
        }

        static string ReasonName(uint r)
        {
            switch (r)
            {
                case V3E0LiteReason.None: return "NONE";
                case V3E0LiteReason.UnsupportedMode: return "UNSUPPORTED_MODE";
                case V3E0LiteReason.InvalidInterval: return "INVALID_INTERVAL";
                case V3E0LiteReason.NonFinite: return "NONFINITE";
                case V3E0LiteReason.NonsmoothTie: return "NONSMOOTH_TIE";
                case V3E0LiteReason.DerivNotStrict: return "DERIV_NOT_STRICT";
                case V3E0LiteReason.EndpointUnresolved: return "ENDPOINT_UNRESOLVED";
                case V3E0LiteReason.MixedRootRegion: return "MIXED_ROOT_REGION";
                default: return "R" + r;
            }
        }

        static string FlagsName(uint f)
        {
            if (f == 0u) return "OK";
            var sb = new StringBuilder();
            if ((f & V3E0LiteEvalFlags.Unsupported) != 0u) sb.Append("UNSUPPORTED|");
            if ((f & V3E0LiteEvalFlags.Tie) != 0u) sb.Append("TIE|");
            if ((f & V3E0LiteEvalFlags.Invalid) != 0u) sb.Append("INVALID|");
            if ((f & V3E0LiteEvalFlags.NonFinite) != 0u) sb.Append("NONFINITE|");
            return sb.ToString().TrimEnd('|');
        }

        static string BoxStr(V3E0Case c)
        {
            return $"box=({c.blo.x:G6},{c.blo.y:G6},{c.blo.z:G6})..({c.bhi.x:G6},{c.bhi.y:G6},{c.bhi.z:G6})";
        }

        static string IntervalStr(float lo, float hi)
        {
            return $"[{lo:G9},{hi:G9}]";
        }

        static string DIntervalStr(DInterval a)
        {
            return $"[{a.Lo:G17},{a.Hi:G17}]";
        }

        static void Add(List<V3E0Case> cases, List<string> labels, string label, V3E0Case c)
        {
            cases.Add(c);
            labels.Add(label);
        }

        static float RandRange(System.Random rng, float lo, float hi)
        {
            return lo + (float)rng.NextDouble() * (hi - lo);
        }

        static V3E0Case RandomCase(System.Random rng, int mode)
        {
            Vector4 a = Vector4.zero, b = Vector4.zero, c = Vector4.zero, d = Vector4.zero;
            int op = 0;
            if (mode == 0)
            {
                a = new Vector4(RandRange(rng, -10f, 10f), RandRange(rng, -10f, 10f), RandRange(rng, -10f, 10f), 0f);
                b = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), 0f);
            }
            else if (mode == 1)
            {
                a = new Vector4(RandRange(rng, -10f, 10f), RandRange(rng, -10f, 10f), RandRange(rng, -10f, 10f), RandRange(rng, 0.2f, 5f));
            }
            else if (mode == 2)
            {
                a = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f));
                b = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f));
                c = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -5f, 5f), 0f, 0f);
            }
            else if (mode == 3)
            {
                a = new Vector4(RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), 0f);
                b = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), 0f);
                c = new Vector4(RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), 0f);
                d = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), 0f);
            }
            else
            {
                a = new Vector4(RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), 0f);
                b = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), 0f);
                c = new Vector4(RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), 0f);
                d = new Vector4(RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), RandRange(rng, -2f, 2f), 0f);
                op = rng.Next(2);
            }
            Vector3 center = new Vector3(RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f), RandRange(rng, -5f, 5f));
            Vector3 half = new Vector3(RandRange(rng, 0.01f, 1f), RandRange(rng, 0.01f, 1f), RandRange(rng, 0.01f, 1f));
            return V3E0Case.Make("", mode, 2, op, a, b, c, d, center - half, center + half);
        }

        static bool CheckContainment(V3E0LiteBatchResult r, int i, V3E0CpuEval cpu, out string why)
        {
            why = "";
            uint gflags = r.Flags(i);
            if ((gflags & V3E0LiteEvalFlags.Unsupported) != 0u)
            {
                if ((cpu.flags & V3E0LiteEvalFlags.Unsupported) == 0u) { why = "GPU unsupported but CPU supported"; return false; }
                return true;
            }
            if ((gflags & V3E0LiteEvalFlags.Invalid) != 0u)
            {
                why = "GPU invalid interval for supported case";
                return false;
            }
            if (!V3E0CpuRef.Contains(r.F(i, 0), r.F(i, 1), cpu.f))
            {
                why = $"f GPU {IntervalStr(r.F(i, 0), r.F(i, 1))} does not contain CPU {DIntervalStr(cpu.f)}";
                return false;
            }
            bool gpuTie = (gflags & V3E0LiteEvalFlags.Tie) != 0u;
            bool cpuTie = (cpu.flags & V3E0LiteEvalFlags.Tie) != 0u;
            if (!gpuTie && !cpuTie)
            {
                if (!V3E0CpuRef.Contains(r.F(i, 2), r.F(i, 3), cpu.gx) ||
                    !V3E0CpuRef.Contains(r.F(i, 4), r.F(i, 5), cpu.gy) ||
                    !V3E0CpuRef.Contains(r.F(i, 6), r.F(i, 7), cpu.gz))
                {
                    why = "gradient GPU interval does not contain CPU interval";
                    return false;
                }
                if (!V3E0CpuRef.Contains(r.F(i, 8), r.F(i, 9), cpu.hxx) ||
                    !V3E0CpuRef.Contains(r.F(i, 10), r.F(i, 11), cpu.hxy) ||
                    !V3E0CpuRef.Contains(r.F(i, 12), r.F(i, 13), cpu.hxz) ||
                    !V3E0CpuRef.Contains(r.F(i, 14), r.F(i, 15), cpu.hyy) ||
                    !V3E0CpuRef.Contains(r.F(i, 16), r.F(i, 17), cpu.hyz) ||
                    !V3E0CpuRef.Contains(r.F(i, 18), r.F(i, 19), cpu.hzz))
                {
                    why = "Hessian GPU interval does not contain CPU interval";
                    return false;
                }
            }
            return true;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3E0LiteIntervalSoundness()
        {
            var cases = new List<V3E0Case>();
            var labels = new List<string>();

            Add(cases, labels, "AffineAligned",
                V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            Add(cases, labels, "AffineNonAligned",
                V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0, 0), new Vector4(0.3f, 0.4f, 0.5f, 0), Vector4.zero, Vector4.zero, new Vector3(-0.05f, -0.05f, -0.1f), new Vector3(0.05f, 0.05f, 0.1f)));
            Add(cases, labels, "SphereRegular",
                V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)));
            Add(cases, labels, "SphereInside",
                V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)));
            Add(cases, labels, "SphereOutside",
                V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(2, 2, 2), new Vector3(2.2f, 2.2f, 2.2f)));
            Add(cases, labels, "SphereCancellationLargeCenter",
                V3E0Case.Make("", 1, 2, 0, new Vector4(10000f, 10000f, 10000f, 1f), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(9999.9f, 9999.9f, 10000.9f), new Vector3(10000.1f, 10000.1f, 10001.1f)));
            Add(cases, labels, "QuadraticRegular",
                V3E0Case.Make("", 2, 2, 0, new Vector4(1, 1, 1, 0), new Vector4(0, 0, 0, 0), new Vector4(0, -1, 0, 0), Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)));
            Add(cases, labels, "ProductCrossing",
                V3E0Case.Make("", 3, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)));
            Add(cases, labels, "MinTie",
                V3E0Case.Make("", 4, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)));
            Add(cases, labels, "MinDominant",
                V3E0Case.Make("", 4, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 5, 0), new Vector4(0, 1, 0, 0), new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)));
            Add(cases, labels, "SubnormalAffine",
                V3E0Case.Make("", 0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e-40f, -1e-40f, -1e-40f), new Vector3(1e-40f, 1e-40f, 1e-40f)));
            Add(cases, labels, "LargeAffine1e18",
                V3E0Case.Make("", 0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e18f, -1e18f, -1e18f), new Vector3(1e18f, 1e18f, 1e18f)));
            Add(cases, labels, "LargeSphere1e20Overflow",
                V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-1e20f, -1e20f, -1e20f), new Vector3(1e20f, 1e20f, 1e20f)));
            Add(cases, labels, "NearZeroAffine",
                V3E0Case.Make("", 0, 2, 0, Vector4.zero, new Vector4(1, 1, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e-7f, -1e-7f, -1e-7f), new Vector3(1e-7f, 1e-7f, 1e-7f)));

            var rng = new System.Random(20261217);
            for (int mode = 0; mode <= 4; mode++)
            {
                for (int k = 0; k < 64; k++)
                {
                    Add(cases, labels, $"RandomMode{mode}_{k}", RandomCase(rng, mode));
                }
            }

            using (var session = new V3E0LiteSession(1024))
            {
                session.Warmup();
                var gpu = session.RunEval(cases.ToArray());
                var swCpu = Stopwatch.StartNew();
                int failures = 0;
                int checkedCases = 0;
                int tieCases = 0;
                int nonFiniteCases = 0;
                double maxWidthRatio = 0.0;
                double maxGpuWidth = 0.0;
                string worstRatioLabel = "";
                string worstWidthLabel = "";
                var failureLog = new StringBuilder();
                var detailLog = new StringBuilder();
                for (int i = 0; i < cases.Count; i++)
                {
                    var cpu = V3E0CpuRef.EvalField(cases[i]);
                    string why;
                    bool ok = CheckContainment(gpu, i, cpu, out why);
                    if (!ok)
                    {
                        failures++;
                        failureLog.AppendLine($"FAIL {labels[i]} mode={cases[i].mode} {BoxStr(cases[i])} gpuF={IntervalStr(gpu.F(i, 0), gpu.F(i, 1))} cpuF={DIntervalStr(cpu.f)} gpuFlags={FlagsName(gpu.Flags(i))} cpuFlags={FlagsName(cpu.flags)} why={why}");
                    }
                    if ((gpu.Flags(i) & V3E0LiteEvalFlags.Tie) != 0u) tieCases++;
                    if ((gpu.Flags(i) & V3E0LiteEvalFlags.NonFinite) != 0u) nonFiniteCases++;
                    if (cpu.f.Valid && !double.IsInfinity(cpu.f.Lo) && !double.IsInfinity(cpu.f.Hi))
                    {
                        double gw = (double)gpu.F(i, 1) - (double)gpu.F(i, 0);
                        double cw = cpu.f.Width;
                        if (gw > maxGpuWidth) { maxGpuWidth = gw; worstWidthLabel = labels[i]; }
                        if (cw > 0.0)
                        {
                            double ratio = gw / cw;
                            if (ratio > maxWidthRatio) { maxWidthRatio = ratio; worstRatioLabel = labels[i]; }
                        }
                    }
                    if (i < 14)
                    {
                        detailLog.AppendLine($"CASE {labels[i]} mode={cases[i].mode} {BoxStr(cases[i])} gpuF={IntervalStr(gpu.F(i, 0), gpu.F(i, 1))} cpuF={DIntervalStr(cpu.f)} gpuFlags={FlagsName(gpu.Flags(i))} cpuFlags={FlagsName(cpu.flags)}");
                    }
                    checkedCases++;
                }
                swCpu.Stop();
                string summary = $"[E0Lite] IntervalSoundness cases={checkedCases} failures={failures} ties={tieCases} nonFinite={nonFiniteCases} maxGpuWidth={maxGpuWidth:G6}({worstWidthLabel}) maxWidthRatio={maxWidthRatio:G6}({worstRatioLabel}) warmupMs={session.WarmupMs:F4} dispatchMs={gpu.DispatchMs:F4} syncMs={gpu.SyncMs:F4} cpuRefMs={swCpu.Elapsed.TotalMilliseconds:F4} buffers={session.BufferCount} memoryBytes={session.MemoryBytes}";
                UnityEngine.Debug.Log(summary);
                UnityEngine.Debug.Log("[E0Lite] IntervalSoundness details\n" + detailLog);
                if (failures > 0) UnityEngine.Debug.Log("[E0Lite] IntervalSoundness failures\n" + failureLog);
                Assert.AreEqual(0, failures, "GPU interval soundness failures:\n" + failureLog);
            }
            yield return null;
        }

        static V3E0Case GraphCase(int mode, int axis, int op, Vector4 a, Vector4 b, Vector4 c, Vector4 d, Vector3 blo, Vector3 bhi)
        {
            return V3E0Case.Make("", mode, axis, op, a, b, c, d, blo, bhi);
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3E0LiteGraphCertificate()
        {
            var cases = new List<V3E0Case>();
            var labels = new List<string>();
            var expectedStatus = new List<uint>();
            var expectedReason = new List<uint>();

            void AddG(string label, V3E0Case c, uint status, uint reason)
            {
                cases.Add(c); labels.Add(label); expectedStatus.Add(status); expectedReason.Add(reason);
            }

            AddG("AffineAligned",
                GraphCase(0, 2, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("AffineNonAligned",
                GraphCase(0, 2, 0, new Vector4(0, 0, 0, 0), new Vector4(0.3f, 0.4f, 0.5f, 0), Vector4.zero, Vector4.zero, new Vector3(-0.05f, -0.05f, -0.1f), new Vector3(0.05f, 0.05f, 0.1f)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("SphereRegular",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("SphereInside",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)),
                V3E0LiteStatus.ANoRoot, V3E0LiteReason.None);
            AddG("SphereOutside",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(2, 2, 2), new Vector3(2.2f, 2.2f, 2.2f)),
                V3E0LiteStatus.ANoRoot, V3E0LiteReason.None);
            AddG("SphereCriticalBox",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-1.1f, -1.1f, -1.1f), new Vector3(1.1f, 1.1f, 1.1f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.DerivNotStrict);
            AddG("SphereCenterInsideBox",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.2f, -0.2f, -0.2f), new Vector3(0.2f, 0.2f, 0.2f)),
                V3E0LiteStatus.ANoRoot, V3E0LiteReason.None);
            AddG("SphereMixedRootRegion",
                GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-1.1f, -1.1f, 0.5f), new Vector3(1.1f, 1.1f, 1.1f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.EndpointUnresolved);
            AddG("ProductCrossing",
                GraphCase(3, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.DerivNotStrict);
            AddG("MinCrease",
                GraphCase(4, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.NonsmoothTie);
            AddG("MaxCrease",
                GraphCase(4, 0, 1, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.NonsmoothTie);
            AddG("UnsupportedMode",
                GraphCase(99, 2, 0, Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)),
                V3E0LiteStatus.UUnsupported, V3E0LiteReason.UnsupportedMode);
            AddG("QuadraticRegular",
                GraphCase(2, 2, 0, new Vector4(1, 1, 1, 0), new Vector4(0, 0, 0, 0), new Vector4(0, -1, 0, 0), Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("SmallScalePlane",
                GraphCase(0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e-20f, -1e-20f, -1e-20f), new Vector3(1e-20f, 1e-20f, 1e-20f)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("LargeScalePlane",
                GraphCase(0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e15f, -1e15f, -1e15f), new Vector3(1e15f, 1e15f, 1e15f)),
                V3E0LiteStatus.AGraph, V3E0LiteReason.None);
            AddG("SubnormalPlane",
                GraphCase(0, 2, 0, Vector4.zero, new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(-1e-40f, -1e-40f, -1e-40f), new Vector3(1e-40f, 1e-40f, 1e-40f)),
                V3E0LiteStatus.BUnresolved, V3E0LiteReason.EndpointUnresolved);

            using (var session = new V3E0LiteSession(1024))
            {
                session.Warmup();
                var gpu = session.RunGraphCert(cases.ToArray());
                var gpu2 = session.RunGraphCert(cases.ToArray());
                bool deterministic = true;
                for (int i = 0; i < gpu.FloatOut.Length; i++) if (gpu.FloatOut[i] != gpu2.FloatOut[i]) deterministic = false;
                for (int i = 0; i < gpu.UintOut.Length; i++) if (gpu.UintOut[i] != gpu2.UintOut[i]) deterministic = false;

                var swCpu = Stopwatch.StartNew();
                int failures = 0;
                int soundnessFailures = 0;
                var log = new StringBuilder();
                for (int i = 0; i < cases.Count; i++)
                {
                    var cpu = V3E0CpuRef.EvalField(cases[i]);
                    uint status = gpu.Status(i);
                    string why = "";
                    bool sound = true;
                    DInterval gref = DInterval.Invalid, dref = DInterval.Invalid;
                    if (status != V3E0LiteStatus.UUnsupported)
                    {
                        if (!V3E0CpuRef.EvalGraphRef(cases[i], out gref, out dref))
                        {
                            sound = false; why = "CPU direct graph reference unavailable";
                        }
                        else if (!V3E0CpuRef.Contains(gpu.F(i, 0), gpu.F(i, 1), gref))
                        {
                            sound = false; why = $"graph f GPU {IntervalStr(gpu.F(i, 0), gpu.F(i, 1))} does not contain CPU direct {DIntervalStr(gref)}";
                        }
                        else if (cases[i].mode != 4 && !V3E0CpuRef.Contains(gpu.F(i, 20), gpu.F(i, 21), dref))
                        {
                            sound = false; why = $"graph deriv GPU {IntervalStr(gpu.F(i, 20), gpu.F(i, 21))} does not contain CPU direct {DIntervalStr(dref)}";
                        }
                    }
                    if (!sound)
                    {
                        soundnessFailures++;
                        log.AppendLine($"SOUNDNESS_FAIL {labels[i]} {why}");
                    }
                    uint reason = gpu.Reason(i);
                    float dlo = gpu.F(i, 20), dhi = gpu.F(i, 21);
                    double margin = dlo > 0f ? dlo : (dhi < 0f ? -dhi : 0.0);
                    log.AppendLine($"GRAPH {labels[i]} mode={cases[i].mode} axis={cases[i].axis} {BoxStr(cases[i])} gpuF={IntervalStr(gpu.F(i, 0), gpu.F(i, 1))} cpuF={DIntervalStr(cpu.f)} cpuDirect={DIntervalStr(gref)} cpuDeriv={DIntervalStr(dref)} deriv={IntervalStr(dlo, dhi)} derivMargin={margin:G6} status={StatusName(status)} reason={ReasonName(reason)} subOne={gpu.SubOne(i)} subNone={gpu.SubNone(i)} subUnres={gpu.SubUnres(i)} gpuFlags={FlagsName(gpu.Flags(i))}");
                    if (status != expectedStatus[i] || reason != expectedReason[i])
                    {
                        failures++;
                        log.AppendLine($"  EXPECTED status={StatusName(expectedStatus[i])} reason={ReasonName(expectedReason[i])}");
                    }
                    if (labels[i] == "SphereCriticalBox" || labels[i] == "SphereMixedRootRegion" || labels[i] == "ProductCrossing" || labels[i] == "MinCrease" || labels[i] == "MaxCrease")
                    {
                        if (status == V3E0LiteStatus.AGraph) { failures++; log.AppendLine("  FORBIDDEN regular graph certificate"); }
                    }
                }
                swCpu.Stop();
                string summary = $"[E0Lite] GraphCertificate cases={cases.Count} failures={failures} soundnessFailures={soundnessFailures} deterministic={deterministic} warmupMs={session.WarmupMs:F4} dispatchMs={gpu.DispatchMs:F4} dispatch2Ms={gpu2.DispatchMs:F4} syncMs={gpu.SyncMs:F4} cpuRefMs={swCpu.Elapsed.TotalMilliseconds:F4} buffers={session.BufferCount} memoryBytes={session.MemoryBytes} dispatches=3";
                UnityEngine.Debug.Log(summary);
                UnityEngine.Debug.Log("[E0Lite] GraphCertificate details\n" + log);
                Assert.AreEqual(0, soundnessFailures, "Graph certificate soundness failures:\n" + log);
                Assert.AreEqual(0, failures, "Graph certificate expectation failures:\n" + log);
                Assert.IsTrue(deterministic, "E0-Lite graph certificate must be deterministic");
            }
            yield return null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3E0LiteReadOnlyBoundary()
        {
            var c = new V3ProtoCase
            {
                Label = "MixedLODSphere",
                Config = V3ProtoCases.MultiLevelMixed(),
                FieldMode = 1,
                P0 = new Vector4(4, 4, 4, 2.5f),
                P1 = Vector4.zero
            };
            uint[] beforeCounters;
            uint[] beforeHashes;
            using (var v3 = new V3ProtoSession())
            {
                var r = v3.Run(c, false);
                beforeCounters = (uint[])r.Counters.Clone();
                beforeHashes = (uint[])r.Hashes.Clone();
            }
            using (var e0 = new V3E0LiteSession(64))
            {
                var cases = new[]
                {
                    GraphCase(1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f))
                };
                e0.RunGraphCert(cases);
            }
            uint[] afterCounters;
            uint[] afterHashes;
            using (var v3 = new V3ProtoSession())
            {
                var r = v3.Run(c, false);
                afterCounters = (uint[])r.Counters.Clone();
                afterHashes = (uint[])r.Hashes.Clone();
            }
            bool same = true;
            for (int i = 0; i < beforeCounters.Length; i++) if (beforeCounters[i] != afterCounters[i]) same = false;
            for (int i = 0; i < beforeHashes.Length; i++) if (beforeHashes[i] != afterHashes[i]) same = false;
            UnityEngine.Debug.Log($"[E0Lite] ReadOnlyBoundary same={same} beforeHashes={beforeHashes[0]:X8},{beforeHashes[1]:X8},{beforeHashes[2]:X8},{beforeHashes[3]:X8},{beforeHashes[4]:X8} afterHashes={afterHashes[0]:X8},{afterHashes[1]:X8},{afterHashes[2]:X8},{afterHashes[3]:X8},{afterHashes[4]:X8}");
            Assert.IsTrue(same, "E0-Lite must not change existing V3 baseline counters or hashes");
            yield return null;
        }
    }
}
#endif
