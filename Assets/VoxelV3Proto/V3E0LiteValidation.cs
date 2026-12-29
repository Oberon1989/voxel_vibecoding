#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace VoxelV3Proto
{
    [StructLayout(LayoutKind.Sequential)]
    public struct V3E0RawCase
    {
        public uint op, a, b, c, d;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct V3E0IntervalCase
    {
        public uint op, alo, ahi, blo, bhi, clo, chi;
    }

    public sealed class V3E0LiteValidationTests
    {
        const string ShaderPath = "Assets/VoxelV3Proto/Shaders/V3E0LiteValidation.compute";

        static uint F(float f)
        {
            return BitConverter.ToUInt32(BitConverter.GetBytes(f), 0);
        }

        static float B(uint u)
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(u), 0);
        }

        static string HexU(uint u)
        {
            return "0x" + u.ToString("X8", CultureInfo.InvariantCulture);
        }

        static string HexF(float f)
        {
            return HexU(F(f));
        }

        static string Vec4Json(Vector4 v)
        {
            return "[\"" + HexF(v.x) + "\",\"" + HexF(v.y) + "\",\"" + HexF(v.z) + "\",\"" + HexF(v.w) + "\"]";
        }

        static void AddRaw(List<V3E0RawCase> cases, List<string> labels, string label, uint op, uint a, uint b = 0u, uint c = 0u, uint d = 0u)
        {
            cases.Add(new V3E0RawCase { op = op, a = a, b = b, c = c, d = d });
            labels.Add(label);
        }

        static void AddInterval(List<V3E0IntervalCase> cases, List<string> labels, string label, uint op,
            uint alo, uint ahi, uint blo = 0u, uint bhi = 0u, uint clo = 0u, uint chi = 0u)
        {
            cases.Add(new V3E0IntervalCase { op = op, alo = alo, ahi = ahi, blo = blo, bhi = bhi, clo = clo, chi = chi });
            labels.Add(label);
        }

        static void AddIntervalF(List<V3E0IntervalCase> cases, List<string> labels, string label, uint op,
            float alo, float ahi, float blo = 0f, float bhi = 0f, float clo = 0f, float chi = 0f)
        {
            AddInterval(cases, labels, label, op, F(alo), F(ahi), F(blo), F(bhi), F(clo), F(chi));
        }

        static void AppendRawJson(StringBuilder sb, List<V3E0RawCase> cases, List<string> labels, uint[] outBits)
        {
            sb.Append("[");
            for (int i = 0; i < cases.Count; i++)
            {
                if (i > 0) sb.Append(",");
                var c = cases[i];
                uint o = (uint)(i * 4);
                sb.Append("{");
                sb.Append("\"id\":").Append(i).Append(",");
                sb.Append("\"label\":\"").Append(labels[i]).Append("\",");
                sb.Append("\"op\":").Append(c.op).Append(",");
                sb.Append("\"a\":\"").Append(HexU(c.a)).Append("\",");
                sb.Append("\"b\":\"").Append(HexU(c.b)).Append("\",");
                sb.Append("\"c\":\"").Append(HexU(c.c)).Append("\",");
                sb.Append("\"d\":\"").Append(HexU(c.d)).Append("\",");
                sb.Append("\"r0\":\"").Append(HexU(outBits[o + 0])).Append("\",");
                sb.Append("\"r1\":\"").Append(HexU(outBits[o + 1])).Append("\",");
                sb.Append("\"r2\":\"").Append(HexU(outBits[o + 2])).Append("\",");
                sb.Append("\"r3\":\"").Append(HexU(outBits[o + 3])).Append("\"");
                sb.Append("}");
            }
            sb.Append("]");
        }

        static void AppendIntervalJson(StringBuilder sb, List<V3E0IntervalCase> cases, List<string> labels, uint[] outBits)
        {
            sb.Append("[");
            for (int i = 0; i < cases.Count; i++)
            {
                if (i > 0) sb.Append(",");
                var c = cases[i];
                uint o = (uint)(i * 4);
                sb.Append("{");
                sb.Append("\"id\":").Append(i).Append(",");
                sb.Append("\"label\":\"").Append(labels[i]).Append("\",");
                sb.Append("\"op\":").Append(c.op).Append(",");
                sb.Append("\"alo\":\"").Append(HexU(c.alo)).Append("\",");
                sb.Append("\"ahi\":\"").Append(HexU(c.ahi)).Append("\",");
                sb.Append("\"blo\":\"").Append(HexU(c.blo)).Append("\",");
                sb.Append("\"bhi\":\"").Append(HexU(c.bhi)).Append("\",");
                sb.Append("\"clo\":\"").Append(HexU(c.clo)).Append("\",");
                sb.Append("\"chi\":\"").Append(HexU(c.chi)).Append("\",");
                sb.Append("\"out_lo\":\"").Append(HexU(outBits[o + 0])).Append("\",");
                sb.Append("\"out_hi\":\"").Append(HexU(outBits[o + 1])).Append("\",");
                sb.Append("\"valid\":").Append(outBits[o + 2] != 0u ? "true" : "false").Append(",");
                sb.Append("\"finite\":").Append(outBits[o + 3] != 0u ? "true" : "false");
                sb.Append("}");
            }
            sb.Append("]");
        }

        static List<KeyValuePair<string, V3E0Case>> BuildGraphCases()
        {
            var list = new List<KeyValuePair<string, V3E0Case>>();
            void G(string label, V3E0Case c) { list.Add(new KeyValuePair<string, V3E0Case>(label, c)); }

            G("affine_monotone_z", V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("affine_monotone_x", V3E0Case.Make("", 0, 0, 0, new Vector4(0.8f, 0, 0, 0), new Vector4(1, 0.2f, 0.3f, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("affine_no_root", V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, -1, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("affine_endpoint_touch_zero", V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("sphere_regular_z", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)));
            G("sphere_inside", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)));
            G("sphere_outside", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(2, 2, 2), new Vector3(2.2f, 2.2f, 2.2f)));
            G("sphere_critical", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-1.1f, -1.1f, -1.1f), new Vector3(1.1f, 1.1f, 1.1f)));
            G("sphere_deriv_touches_zero", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.1f, -0.1f, 0f), new Vector3(0.1f, 0.1f, 1f)));
            G("sphere_mixed_region", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-1.1f, -1.1f, 0.5f), new Vector3(1.1f, 1.1f, 1.1f)));
            G("sphere_center_inside", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(-0.2f, -0.2f, -0.2f), new Vector3(0.2f, 0.2f, 0.2f)));
            G("product_crossing", V3E0Case.Make("", 3, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)));
            G("min_tie", V3E0Case.Make("", 4, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)));
            G("max_tie", V3E0Case.Make("", 4, 0, 1, Vector4.zero, new Vector4(1, 0, 0, 0), Vector4.zero, new Vector4(0, 1, 0, 0), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f)));
            G("min_dominant", V3E0Case.Make("", 4, 0, 0, Vector4.zero, new Vector4(1, 0, 0, 0), new Vector4(0, 0, 5, 0), new Vector4(0, 1, 0, 0), new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)));
            G("quadratic_regular", V3E0Case.Make("", 2, 2, 0, new Vector4(1, 1, 1, 0), new Vector4(0, 0, 0, 0), new Vector4(0, -1, 0, 0), Vector4.zero, new Vector3(-0.1f, -0.1f, 0.9f), new Vector3(0.1f, 0.1f, 1.1f)));
            G("invalid_axis_negative", V3E0Case.Make("", 0, -1, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("invalid_axis_three", V3E0Case.Make("", 0, 3, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("invalid_axis_99", V3E0Case.Make("", 0, 99, 0, new Vector4(0, 0, 0.5f, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            G("invalid_bounds_nan", V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(0, 0, float.NaN), new Vector3(1, 1, 1)));
            G("invalid_bounds_inf", V3E0Case.Make("", 1, 2, 0, new Vector4(0, 0, 0, 1), Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity), new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity)));
            G("invalid_bounds_reversed", V3E0Case.Make("", 0, 2, 0, new Vector4(0, 0, 0, 0), new Vector4(0, 0, 1, 0), Vector4.zero, Vector4.zero, new Vector3(1, 1, 1), new Vector3(0, 0, 0)));
            G("unsupported_mode", V3E0Case.Make("", 99, 2, 0, Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(0, 0, 0), new Vector3(1, 1, 1)));
            return list;
        }

        static void AppendGraphJson(StringBuilder sb, List<KeyValuePair<string, V3E0Case>> graphCases, V3E0LiteBatchResult gpu)
        {
            sb.Append("[");
            for (int i = 0; i < graphCases.Count; i++)
            {
                if (i > 0) sb.Append(",");
                var label = graphCases[i].Key;
                var c = graphCases[i].Value;
                sb.Append("{");
                sb.Append("\"id\":").Append(i).Append(",");
                sb.Append("\"label\":\"").Append(label).Append("\",");
                sb.Append("\"mode\":").Append(c.mode).Append(",");
                sb.Append("\"axis\":").Append(c.axis).Append(",");
                sb.Append("\"op\":").Append(c.op).Append(",");
                sb.Append("\"a\":").Append(Vec4Json(c.a)).Append(",");
                sb.Append("\"b\":").Append(Vec4Json(c.b)).Append(",");
                sb.Append("\"c\":").Append(Vec4Json(c.c)).Append(",");
                sb.Append("\"d\":").Append(Vec4Json(c.d)).Append(",");
                sb.Append("\"blo\":").Append(Vec4Json(c.blo)).Append(",");
                sb.Append("\"bhi\":").Append(Vec4Json(c.bhi)).Append(",");
                sb.Append("\"f_lo\":\"").Append(HexF(gpu.F(i, 0))).Append("\",");
                sb.Append("\"f_hi\":\"").Append(HexF(gpu.F(i, 1))).Append("\",");
                sb.Append("\"deriv_lo\":\"").Append(HexF(gpu.F(i, 20))).Append("\",");
                sb.Append("\"deriv_hi\":\"").Append(HexF(gpu.F(i, 21))).Append("\",");
                sb.Append("\"flags\":").Append(gpu.Flags(i)).Append(",");
                sb.Append("\"status\":").Append(gpu.Status(i)).Append(",");
                sb.Append("\"reason\":").Append(gpu.Reason(i)).Append(",");
                sb.Append("\"sub_one\":").Append(gpu.SubOne(i)).Append(",");
                sb.Append("\"sub_none\":").Append(gpu.SubNone(i)).Append(",");
                sb.Append("\"sub_unres\":").Append(gpu.SubUnres(i));
                sb.Append("}");
            }
            sb.Append("]");
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator V3E0LiteValidationHarness()
        {
            var rawCases = new List<V3E0RawCase>();
            var rawLabels = new List<string>();
            var intervalCases = new List<V3E0IntervalCase>();
            var intervalLabels = new List<string>();

            // ---- Raw rounding primitives ----
            AddRaw(rawCases, rawLabels, "nextup_negzero", 0, 0x80000000u);
            AddRaw(rawCases, rawLabels, "nextdown_poszero", 1, 0x00000000u);
            AddRaw(rawCases, rawLabels, "nextup_poszero", 0, 0x00000000u);
            AddRaw(rawCases, rawLabels, "nextdown_negzero", 1, 0x80000000u);
            AddRaw(rawCases, rawLabels, "nextup_pos1", 0, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "nextdown_pos1", 1, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "nextup_neg1", 0, 0xBF800000u);
            AddRaw(rawCases, rawLabels, "nextdown_neg1", 1, 0xBF800000u);
            AddRaw(rawCases, rawLabels, "nextup_fltmin", 0, 0x00800000u);
            AddRaw(rawCases, rawLabels, "nextdown_fltmin", 1, 0x00800000u);
            AddRaw(rawCases, rawLabels, "nextup_max_subnormal", 0, 0x007FFFFFu);
            AddRaw(rawCases, rawLabels, "nextdown_next_normal", 1, 0x00800001u);
            AddRaw(rawCases, rawLabels, "nextup_fltmax", 0, 0x7F7FFFFFu);
            AddRaw(rawCases, rawLabels, "nextdown_fltmax", 1, 0x7F7FFFFFu);
            AddRaw(rawCases, rawLabels, "nextup_neg_fltmax", 0, 0xFF7FFFFFu);
            AddRaw(rawCases, rawLabels, "nextdown_neg_fltmax", 1, 0xFF7FFFFFu);
            AddRaw(rawCases, rawLabels, "nextup_posinf", 0, 0x7F800000u);
            AddRaw(rawCases, rawLabels, "nextdown_posinf", 1, 0x7F800000u);
            AddRaw(rawCases, rawLabels, "nextup_neginf", 0, 0xFF800000u);
            AddRaw(rawCases, rawLabels, "nextdown_neginf", 1, 0xFF800000u);
            AddRaw(rawCases, rawLabels, "nextup_nan", 0, 0x7FC00000u);
            AddRaw(rawCases, rawLabels, "nextdown_nan", 1, 0x7FC00000u);

            // ---- Raw add/sub ----
            AddRaw(rawCases, rawLabels, "add_tie_1_plus_2m24", 2, 0x3F800000u, 0x33800000u);
            AddRaw(rawCases, rawLabels, "sub_1_minus_2m24", 3, 0x3F800000u, 0x33800000u);
            AddRaw(rawCases, rawLabels, "add_cancel_1ulp", 2, 0x3F800001u, 0xBF800000u);
            AddRaw(rawCases, rawLabels, "sub_cancel_1ulp", 3, 0x3F800001u, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "add_fltmin_fltmin", 2, 0x00800000u, 0x00800000u);
            AddRaw(rawCases, rawLabels, "add_fltmin_maxsub", 2, 0x00800000u, 0x007FFFFFu);
            AddRaw(rawCases, rawLabels, "add_maxsub_maxsub", 2, 0x007FFFFFu, 0x007FFFFFu);
            AddRaw(rawCases, rawLabels, "add_poszero_negzero", 2, 0x00000000u, 0x80000000u);
            AddRaw(rawCases, rawLabels, "sub_poszero_negzero", 3, 0x00000000u, 0x80000000u);
            AddRaw(rawCases, rawLabels, "sub_negzero_poszero", 3, 0x80000000u, 0x00000000u);
            AddRaw(rawCases, rawLabels, "add_large_cancel", 2, F(1e8f), F(-1e8f));
            AddRaw(rawCases, rawLabels, "sub_large_small_diff", 3, F(1e8f), F(8f));
            AddRaw(rawCases, rawLabels, "add_1e20_small", 2, F(1e20f), F(1.0f));
            AddRaw(rawCases, rawLabels, "sub_1e20_small", 3, F(1e20f), F(1.0f));

            // ---- Raw mul/square ----
            AddRaw(rawCases, rawLabels, "mul_1e-20_square", 4, F(1e-20f), F(1e-20f));
            AddRaw(rawCases, rawLabels, "mul_1e-10_square", 4, F(1e-10f), F(1e-10f));
            AddRaw(rawCases, rawLabels, "mul_small_large", 4, F(1e-30f), F(1e30f));
            AddRaw(rawCases, rawLabels, "mul_small_large_near_fltmin", 4, F(1e-38f), F(1e38f));
            AddRaw(rawCases, rawLabels, "mul_sign_mixed", 4, 0xC0000000u, 0x40400000u);
            AddRaw(rawCases, rawLabels, "mul_fltmin_half", 4, 0x00800000u, 0x3F000000u);
            AddRaw(rawCases, rawLabels, "mul_fltmin_one", 4, 0x00800000u, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "mul_1ulp_square", 4, 0x3F800001u, 0x3F800001u);
            AddRaw(rawCases, rawLabels, "mul_overflow_1e30", 4, F(1e30f), F(1e30f));
            AddRaw(rawCases, rawLabels, "mul_zero_inf", 4, 0x00000000u, 0x7F800000u);
            AddRaw(rawCases, rawLabels, "mul_nan", 4, 0x7FC00000u, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "square_1e-20", 6, F(1e-20f));
            AddRaw(rawCases, rawLabels, "square_fltmin", 6, 0x00800000u);
            AddRaw(rawCases, rawLabels, "square_maxsub", 6, 0x007FFFFFu);

            // ---- Raw division ----
            AddRaw(rawCases, rawLabels, "div_1_3", 5, F(1.0f), F(3.0f));
            AddRaw(rawCases, rawLabels, "div_1_7", 5, F(1.0f), F(7.0f));
            AddRaw(rawCases, rawLabels, "div_2_3", 5, F(2.0f), F(3.0f));
            AddRaw(rawCases, rawLabels, "div_neg_1_3", 5, F(-1.0f), F(3.0f));
            AddRaw(rawCases, rawLabels, "div_3_neg2", 5, F(3.0f), F(-2.0f));
            AddRaw(rawCases, rawLabels, "div_1_fltmin", 5, F(1.0f), 0x00800000u);
            AddRaw(rawCases, rawLabels, "div_1_fltmax", 5, F(1.0f), 0x7F7FFFFFu);
            AddRaw(rawCases, rawLabels, "div_1e-20_1e20", 5, F(1e-20f), F(1e20f));
            AddRaw(rawCases, rawLabels, "div_zero_3", 5, F(0.0f), F(3.0f));
            AddRaw(rawCases, rawLabels, "div_zero_zero", 5, F(0.0f), F(0.0f));
            AddRaw(rawCases, rawLabels, "div_one_zero", 5, F(1.0f), F(0.0f));
            AddRaw(rawCases, rawLabels, "div_overflow", 5, F(1e30f), F(1e-30f));
            AddRaw(rawCases, rawLabels, "div_1_maxsub", 5, F(1.0f), 0x007FFFFFu);

            // ---- Compiler transformation probes ----
            AddRaw(rawCases, rawLabels, "fma_probe_sep_vs_fused_a", 7, 0x3F800001u, 0x3F800001u, 0xBF800002u);
            AddRaw(rawCases, rawLabels, "fma_probe_mad_a", 8, 0x3F800001u, 0x3F800001u, 0xBF800002u);
            AddRaw(rawCases, rawLabels, "fma_probe_sep_vs_fused_b", 7, 0x3F800001u, 0x3F800001u, 0xBF800001u);
            AddRaw(rawCases, rawLabels, "fma_probe_mad_b", 8, 0x3F800001u, 0x3F800001u, 0xBF800001u);
            AddRaw(rawCases, rawLabels, "reassoc_probe", 9, 0x3F800000u, 0x33800000u, 0x33800000u);
            AddRaw(rawCases, rawLabels, "fma2_probe", 10, 0x3F800001u, 0x3F800001u, 0xBF800002u, 0x3F800000u);
            AddRaw(rawCases, rawLabels, "move_probe", 11, 0u, 0u, 0u, 0x3F800001u);

            // ---- Interval primitive cases ----
            AddInterval(intervalCases, intervalLabels, "int_add_cancel_1ulp", 1, 0x3F800001u, 0x3F800001u, 0x3F800000u, 0x3F800000u);
            AddInterval(intervalCases, intervalLabels, "int_add_cancel_neg", 1, 0x3F800000u, 0x3F800000u, 0x3F800001u, 0x3F800001u);
            AddInterval(intervalCases, intervalLabels, "int_add_maxsub_zero", 0, 0x007FFFFFu, 0x007FFFFFu, 0x00000000u, 0x00000000u);
            AddInterval(intervalCases, intervalLabels, "int_add_fltmin_zero", 0, 0x00800000u, 0x00800000u, 0x00000000u, 0x00000000u);
            AddInterval(intervalCases, intervalLabels, "int_add_mixed_signs", 0, F(-5f), F(2f), F(1f), F(3f));
            AddInterval(intervalCases, intervalLabels, "int_sub_large_small", 1, F(1e8f), F(1e8f), F(8f), F(8f));
            AddInterval(intervalCases, intervalLabels, "int_mul_1e-20_square", 2, F(1e-20f), F(1e-20f), F(1e-20f), F(1e-20f));
            AddInterval(intervalCases, intervalLabels, "int_mul_small_large", 2, F(1e-30f), F(1e-30f), F(1e30f), F(1e30f));
            AddInterval(intervalCases, intervalLabels, "int_mul_small_large_near_min", 2, F(1e-38f), F(1e-38f), F(1e38f), F(1e38f));
            AddInterval(intervalCases, intervalLabels, "int_mul_pos_neg", 2, F(-2f), F(-1f), F(3f), F(4f));
            AddInterval(intervalCases, intervalLabels, "int_mul_cross_zero", 2, F(-1f), F(2f), F(-3f), F(4f));
            AddInterval(intervalCases, intervalLabels, "int_mul_fltmin_half", 2, 0x00800000u, 0x00800000u, 0x3F000000u, 0x3F000000u);
            AddInterval(intervalCases, intervalLabels, "int_mul_fltmin_one", 2, 0x00800000u, 0x00800000u, 0x3F800000u, 0x3F800000u);
            AddInterval(intervalCases, intervalLabels, "int_mul_near_fltmin_above", 2, F(1.2e-20f), F(1.2e-20f), F(1e-18f), F(1e-18f));
            AddInterval(intervalCases, intervalLabels, "int_mul_overflow", 2, F(1e30f), F(1e30f), F(1e30f), F(1e30f));
            AddInterval(intervalCases, intervalLabels, "int_mul_zero_inf", 2, F(0f), F(0f), 0x7F800000u, 0x7F800000u);
            AddInterval(intervalCases, intervalLabels, "int_square_small", 3, F(1e-20f), F(2e-20f));
            AddInterval(intervalCases, intervalLabels, "int_square_cross_zero", 3, F(-1e-20f), F(2e-20f));
            AddInterval(intervalCases, intervalLabels, "int_square_neg", 3, F(-2f), F(-1f));
            AddInterval(intervalCases, intervalLabels, "int_repeated_square", 9, F(1e-10f), F(1e-10f));
            AddInterval(intervalCases, intervalLabels, "int_repeated_mul", 10, F(1e-10f), F(1e-10f), F(1e-10f), F(1e-10f), F(1e-20f), F(1e-20f));
            AddInterval(intervalCases, intervalLabels, "int_cancel_then_mul_zero", 8, F(1f), F(1f), F(1f), F(1f), F(1e20f), F(1e20f));
            AddInterval(intervalCases, intervalLabels, "int_cancel_then_mul_small", 8, F(1e-20f), F(1e-20f), F(1e-20f), F(1e-20f), F(1e20f), F(1e20f));
            AddInterval(intervalCases, intervalLabels, "int_mul_sub_chain", 7, F(1e-20f), F(1e-20f), F(1e20f), F(1e20f), F(1f), F(1f));
            AddInterval(intervalCases, intervalLabels, "int_div_positive", 4, F(1f), F(2f), F(2f), F(4f));
            AddInterval(intervalCases, intervalLabels, "int_div_neg_num", 4, F(-2f), F(1f), F(2f), F(4f));
            AddInterval(intervalCases, intervalLabels, "int_div_neg_den", 4, F(1f), F(2f), F(-4f), F(-2f));
            AddInterval(intervalCases, intervalLabels, "int_div_den_fltmin", 4, F(1f), F(1f), 0x00800000u, 0x00800000u);
            AddInterval(intervalCases, intervalLabels, "int_div_den_neg_fltmin", 4, F(1f), F(1f), 0x80800000u, 0x80800000u);
            AddInterval(intervalCases, intervalLabels, "int_div_subnormal_quot", 4, F(1e-20f), F(1e-20f), F(1e20f), F(1e20f));
            AddInterval(intervalCases, intervalLabels, "int_div_overflow", 4, F(1e30f), F(1e30f), F(1e-30f), F(1e-30f));
            AddInterval(intervalCases, intervalLabels, "int_div_den_contains_zero", 4, F(1f), F(1f), F(-1f), F(1f));
            AddInterval(intervalCases, intervalLabels, "int_div_den_zero_point", 4, F(1f), F(1f), 0x00000000u, 0x00000000u);
            AddInterval(intervalCases, intervalLabels, "int_div_den_zero_subnormal", 4, F(1f), F(1f), F(-1e-40f), F(1e-40f));
            AddInterval(intervalCases, intervalLabels, "int_min_mixed", 5, F(-5f), F(2f), F(1f), F(3f));
            AddInterval(intervalCases, intervalLabels, "int_max_mixed", 6, F(-5f), F(2f), F(1f), F(3f));
            AddInterval(intervalCases, intervalLabels, "int_sanitize_pos_subnormal", 11, F(1e-40f), F(2e-40f));
            AddInterval(intervalCases, intervalLabels, "int_sanitize_neg_subnormal", 11, F(-2e-40f), F(-1e-40f));
            AddInterval(intervalCases, intervalLabels, "int_sanitize_cross_subnormal", 11, F(-1e-40f), F(1e-40f));
            AddInterval(intervalCases, intervalLabels, "int_mul_sanitized_near_min", 12, F(1e-38f), F(1e-38f), F(1e38f), F(1e38f));

            var rawArr = rawCases.ToArray();
            var intArr = intervalCases.ToArray();
            uint[] rawOutBits = new uint[rawArr.Length * 4];
            uint[] intOutBits = new uint[intArr.Length * 4];

            var swTotal = Stopwatch.StartNew();
            var sw = Stopwatch.StartNew();
            var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            double loadShaderMs = sw.Elapsed.TotalMilliseconds; sw.Restart();
            Assert.IsNotNull(shader, "Validation shader not found: " + ShaderPath);
            int rawKernel = shader.FindKernel("CSE0RawProbe");
            int intKernel = shader.FindKernel("CSE0IntervalProbe");
            double findKernelMs = sw.Elapsed.TotalMilliseconds; sw.Restart();
            double setupMs, coldDispatchMs, coldReadbackMs, coldTotalMs;
            var warmRawDispatch = new List<double>();
            var warmRawReadback = new List<double>();
            var warmIntDispatch = new List<double>();
            var warmIntReadback = new List<double>();

            using (var rawIn = new ComputeBuffer(rawArr.Length, 20))
            using (var rawOut = new ComputeBuffer(rawOutBits.Length, 4))
            using (var intIn = new ComputeBuffer(intArr.Length, 28))
            using (var intOut = new ComputeBuffer(intOutBits.Length, 4))
            {
                rawIn.SetData(rawArr);
                intIn.SetData(intArr);
                shader.SetInt("RawCaseCount", rawArr.Length);
                shader.SetInt("IntervalCaseCount", intArr.Length);
                shader.SetBuffer(rawKernel, "RawCases", rawIn);
                shader.SetBuffer(rawKernel, "RawOut", rawOut);
                shader.SetBuffer(intKernel, "IntervalCases", intIn);
                shader.SetBuffer(intKernel, "IntervalOut", intOut);
                setupMs = sw.Elapsed.TotalMilliseconds; sw.Restart();

                shader.Dispatch(rawKernel, (rawArr.Length + 63) / 64, 1, 1);
                shader.Dispatch(intKernel, (intArr.Length + 63) / 64, 1, 1);
                coldDispatchMs = sw.Elapsed.TotalMilliseconds; sw.Restart();
                rawOut.GetData(rawOutBits);
                intOut.GetData(intOutBits);
                coldReadbackMs = sw.Elapsed.TotalMilliseconds;
                coldTotalMs = swTotal.Elapsed.TotalMilliseconds;

                for (int it = 0; it < 10; it++)
                {
                    sw.Restart();
                    shader.Dispatch(rawKernel, (rawArr.Length + 63) / 64, 1, 1);
                    warmRawDispatch.Add(sw.Elapsed.TotalMilliseconds); sw.Restart();
                    rawOut.GetData(rawOutBits);
                    warmRawReadback.Add(sw.Elapsed.TotalMilliseconds);

                    sw.Restart();
                    shader.Dispatch(intKernel, (intArr.Length + 63) / 64, 1, 1);
                    warmIntDispatch.Add(sw.Elapsed.TotalMilliseconds); sw.Restart();
                    intOut.GetData(intOutBits);
                    warmIntReadback.Add(sw.Elapsed.TotalMilliseconds);
                }
            }

            var graphCases = BuildGraphCases();
            var graphArray = new V3E0Case[graphCases.Count];
            for (int i = 0; i < graphCases.Count; i++) graphArray[i] = graphCases[i].Value;
            V3E0LiteBatchResult graphResult;
            double sessionConstructMs, sessionGraphRunMs;
            var swSession = Stopwatch.StartNew();
            using (var session = new V3E0LiteSession(1024))
            {
                sessionConstructMs = swSession.Elapsed.TotalMilliseconds; swSession.Restart();
                graphResult = session.RunGraphCert(graphArray);
                sessionGraphRunMs = swSession.Elapsed.TotalMilliseconds;
            }

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("\"meta\":{");
            sb.Append("\"unity_version\":\"").Append(Application.unityVersion).Append("\",");
            sb.Append("\"graphics_device_name\":\"").Append(Escape(SystemInfo.graphicsDeviceName)).Append("\",");
            sb.Append("\"graphics_device_version\":\"").Append(Escape(SystemInfo.graphicsDeviceVersion)).Append("\",");
            sb.Append("\"graphics_device_vendor\":\"").Append(Escape(SystemInfo.graphicsDeviceVendor)).Append("\",");
            sb.Append("\"graphics_device_type\":\"").Append(SystemInfo.graphicsDeviceType.ToString()).Append("\",");
            sb.Append("\"graphics_shader_level\":").Append(SystemInfo.graphicsShaderLevel).Append(",");
            sb.Append("\"supports_compute_shaders\":").Append(SystemInfo.supportsComputeShaders ? "true" : "false").Append(",");
            sb.Append("\"generated_utc\":\"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\"");
            sb.Append("},\n");
            sb.Append("\"raw_cases\":");
            AppendRawJson(sb, rawCases, rawLabels, rawOutBits);
            sb.Append(",\n\"interval_cases\":");
            AppendIntervalJson(sb, intervalCases, intervalLabels, intOutBits);
            sb.Append(",\n\"graph_cases\":");
            AppendGraphJson(sb, graphCases, graphResult);
            sb.Append("\n}\n");

            string root = Path.GetDirectoryName(Application.dataPath);
            string outDir = Path.Combine(root, "Logs", "E0LiteValidation");
            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "gpu_raw.json");
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            var t = new StringBuilder();
            t.Append("{\n");
            t.Append("  \"meta\":{\"generated_utc\":\"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\"},\n");
            t.Append("  \"cold\":{\n");
            t.Append("    \"load_shader_ms\":").Append(loadShaderMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"find_kernel_ms\":").Append(findKernelMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"setup_ms\":").Append(setupMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"dispatch_submit_ms\":").Append(coldDispatchMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"getdata_readback_block_ms\":").Append(coldReadbackMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"total_from_shader_load_to_first_readback_ms\":").Append(coldTotalMs.ToString("R", CultureInfo.InvariantCulture)).Append("\n");
            t.Append("  },\n");
            t.Append("  \"note\":\"Dispatch is asynchronous command submission; GetData blocks and can include pending shader/pipeline creation, driver cache work, GPU execution and readback. These phases are not isolated by this harness.\",\n");
            t.Append("  \"warm_iterations\":10,\n");
            Func<List<double>, string> arr = list => "[" + string.Join(",", list.ConvertAll(x => x.ToString("R", CultureInfo.InvariantCulture))) + "]";
            t.Append("  \"warm\":{\n");
            t.Append("    \"raw_dispatch_submit_ms\":").Append(arr(warmRawDispatch)).Append(",\n");
            t.Append("    \"raw_readback_block_ms\":").Append(arr(warmRawReadback)).Append(",\n");
            t.Append("    \"interval_dispatch_submit_ms\":").Append(arr(warmIntDispatch)).Append(",\n");
            t.Append("    \"interval_readback_block_ms\":").Append(arr(warmIntReadback)).Append("\n");
            t.Append("  },\n");
            t.Append("  \"existing_session\":{\n");
            t.Append("    \"construct_ms\":").Append(sessionConstructMs.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            t.Append("    \"graph_run_ms\":").Append(sessionGraphRunMs.ToString("R", CultureInfo.InvariantCulture)).Append("\n");
            t.Append("  }\n");
            t.Append("}\n");
            string timingPath = Path.Combine(outDir, "timing.json");
            File.WriteAllText(timingPath, t.ToString(), new UTF8Encoding(false));
            Assert.IsTrue(File.Exists(outPath), "Validation raw output was not written: " + outPath);
            yield return null;
        }

        static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
#endif
