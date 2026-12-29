using System;
using System.Collections.Generic;

namespace VoxelComponentDCProtoStage2Exp
{
    // Frozen prototype parameters and per-test analytic-field contract values.
    // Values are declared here before any acceptance run and are not changed per result.
    public sealed class CadcTestConfig
    {
        public string Name;
        public int FieldMode;
        public float FieldParam;
        public float DomainMinX, DomainMinY, DomainMinZ;
        public int FineDim;
        public int InitLevel;
        public int MaxLevel = 5;
        public int DepthCapLevel = 5;
        public bool InitialMixedT7;
        public int SheetCap = 4;
        public bool LocalAdaptive = false;
        public int LatticeLevel = 5;
        public int MaxExpLevel = 5;

        public float Lf;
        public float EpsF = 1e-5f;
        public float EpsG = 1e-5f;
        public float EpsZero = 1e-5f;
        public float Gmin;
        public float GedgeMin;
        public float KappaMax;
        public float ThetaChart = 0.52359878f; // pi/6, declared before tests
        public float ThetaNum;
        public float EMax = 0.000625f;
        public float ErootWorld = 0.00015625f;
        public float SaddleMargin = 2e-5f;
        public float ThetaMinSin2 = 1e-6f; // theta_min = 0.001 rad declared before tests

        public string ExpectedOutcome;

        public void FinishDefaults()
        {
            ThetaNum = 2f * (float)Math.Asin(Math.Min(1.0, EpsG / Math.Max(Gmin, 1e-9))) + 8f * 1.1920929e-7f;
        }
    }

    public static class CadcTestConfigs
    {
        public const float HMin = 0.03125f; // 1/32
        public const int MaxCells = 36000;
        public const int KSheetCap = 4;
        public const int MaxFine = 110592; // 48^3
        public const int AcceptMaxV = 80000;
        public const int AcceptMaxT = 160000;

        private static CadcTestConfig Base(string name, int field, float minx, float miny, float minz, int fineDim, int initLevel)
        {
            var c = new CadcTestConfig
            {
                Name = name,
                FieldMode = field,
                DomainMinX = minx,
                DomainMinY = miny,
                DomainMinZ = minz,
                FineDim = fineDim,
                InitLevel = initLevel,
                MaxLevel = 5,
                ThetaChart = 0.52359878f,
                EMax = 0.000625f,
                ErootWorld = 0.00015625f,
                EpsF = 1e-5f,
                EpsG = 1e-5f,
                EpsZero = 1e-5f,
                SaddleMargin = 2e-5f,
                ThetaMinSin2 = 1e-6f,
                SheetCap = KSheetCap
            };
            return c;
        }

        public static CadcTestConfig T1()
        {
            var c = Base("T1_ThinWallTwoSheets", 0, -0.5f, -0.5f, -0.5f, 32, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.99f; c.KappaMax = 0f;
            c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T2()
        {
            var c = Base("T2_RimOneLoopMultiSheet", 1, -0.5f, -0.5f, 0f, 32, 2);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / 0.32f;
            c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T3()
        {
            var c = Base("T3_MultipleComponentsInCell", 2, 0f, 0f, 0f, 32, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / 0.38f;
            c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T4a()
        {
            var c = Base("T4a_MultipleRootsOnEdge", 3, -0.5f, -0.5f, -0.5f, 32, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.99f; c.KappaMax = 0f;
            c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T4b()
        {
            var c = Base("T4b_MultiRootCapacity", 4, -0.5f, -0.5f, -0.5f, 32, 0);
            c.Lf = 10f * (float)Math.PI; c.Gmin = 9.9f * (float)Math.PI; c.GedgeMin = 9.9f * (float)Math.PI; c.KappaMax = 0f;
            c.ExpectedOutcome = "REFINE_THEN_EXPLICIT_REJECT_OR_ACCEPT_PARTIAL";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T5Stable()
        {
            var c = Base("T5_SaddleStable", 5, -0.5f, -0.5f, -0.5f, 32, 0);
            c.FieldParam = 0.15f;
            c.Lf = 1f; c.Gmin = 0.5f; c.GedgeMin = 0.25f; c.KappaMax = 2.0f;
            c.ExpectedOutcome = "ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T5Ambiguous()
        {
            var c = Base("T5_SaddleAmbiguous", 5, -0.5f, -0.5f, -0.5f, 32, 0);
            c.FieldParam = 0.0f;
            c.Lf = 1f; c.Gmin = 0.5f; c.GedgeMin = 0.25f; c.KappaMax = 2.0f;
            c.ExpectedOutcome = "EXPLICIT_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T6a()
        {
            var c = Base("T6a_GrazingTangent", 6, 0f, 0f, -0.5f, 32, 2);
            c.Lf = 1f; c.Gmin = 0.5f; c.GedgeMin = 0.5f; c.KappaMax = 2f;
            c.ExpectedOutcome = "EXPLICIT_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T6b()
        {
            var c = Base("T6b_GrazingNearTangent", 7, 0f, 0f, -0.5f, 32, 2);
            c.Lf = 1f; c.Gmin = 0.5f; c.GedgeMin = 0.5f; c.KappaMax = 2f;
            c.ExpectedOutcome = "EXPLICIT_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T7()
        {
            var c = Base("T7_LodTransitionThinFeature", 8, -0.5f, -0.5f, -0.5f, 32, 2);
            c.InitialMixedT7 = true;
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.5f; c.KappaMax = 0f;
            c.ExpectedOutcome = "REFINE_TO_UNIFORM_THEN_ACCEPT_OR_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T8()
        {
            var c = Base("T8_CaveRoofOverhang", 9, -0.375f, 0.375f, -0.375f, 24, 3);
            c.Lf = 2f; c.Gmin = 0.1f; c.GedgeMin = 0.05f; c.KappaMax = 4f;
            c.ExpectedOutcome = "ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T9()
        {
            var c = Base("T9_RefinementRequiredSphere", 10, -0.5f, -0.5f, -0.5f, 32, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / 0.12f;
            c.ExpectedOutcome = "REFINE_THEN_ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T10a()
        {
            var c = Base("T10a_CriticalTangentZeroSet", 11, -0.5f, -0.5f, -0.5f, 32, 2);
            c.Lf = 2f; c.Gmin = 0.001f; c.GedgeMin = 0.001f; c.KappaMax = 1000f;
            c.ExpectedOutcome = "EXPLICIT_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T10b()
        {
            var c = Base("T10b_UndersampledCapacity", 12, -0.125f, -0.125f, -0.125f, 8, 3);
            c.Lf = 110f * (float)Math.PI; c.Gmin = 109f * (float)Math.PI; c.GedgeMin = 109f * (float)Math.PI; c.KappaMax = 0f;
            c.ExpectedOutcome = "EXPLICIT_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T10cSheetOverflow()
        {
            var c = Base("T10c_SheetCapacityOverflow", 2, 0f, 0f, 0f, 32, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / 0.38f;
            c.DepthCapLevel = 0;
            c.SheetCap = 1;
            c.ExpectedOutcome = "CAPACITY_OVERFLOW_REJECT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T3Local(int maxExpLevel)
        {
            var c = Base("T3_LocalRefine_L" + maxExpLevel, 2, 0f, 0f, 0f, 64, 0);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / 0.38f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = maxExpLevel;
            c.ExpectedOutcome = "EXPLICIT_CROSS_LOD_REJECT_ON_MIXED_GRID";
            c.FinishDefaults(); return c;
        }

        public static IEnumerable<CadcTestConfig> All()
        {
            yield return T1();
            yield return T2();
            yield return T3();
            yield return T4a();
            yield return T4b();
            yield return T5Stable();
            yield return T5Ambiguous();
            yield return T6a();
            yield return T6b();
            yield return T7();
            yield return T8();
            yield return T9();
            yield return T10a();
            yield return T10b();
            yield return T10cSheetOverflow();
        }
    }
}
