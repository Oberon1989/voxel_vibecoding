using System;
using System.Collections.Generic;

namespace VoxelComponentDCProtoStage10Exp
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
        public bool InitialSplitGrid;
        public int SplitCount = 1;
        public int SplitAX, SplitAY, SplitAZ;
        public int SplitBX, SplitBY, SplitBZ;
        public bool ReverseTraversal;
        public bool RandomTraversal;
        public int TraversalSeed = 1;
        public int SheetCap = 4;
        public bool LocalAdaptive = false;
        public int LatticeLevel = 5;
        public int MaxExpLevel = 5;
        public int S5Preset;
        public bool Region3x3;
        public int Seed; // fixed mathematical seed (0); noise phases are constants
        public bool RefineMixedRootFaces;
        public bool TrueMixedLod;
        public bool EnableWindingValidation;
        public bool InjectWindingConflict;
        public bool ProbeField;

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
            c.ExpectedOutcome = (maxExpLevel >= 6) ? "ADAPTIVE_ACCEPT_EXPECTED" : "EXPLICIT_REJECT_GEOMETRY_LIMIT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig T3Adaptive()
        {
            var c = T3Local(6);
            c.Name = "T3_MultipleComponentsInCell";
            c.ExpectedOutcome = "ADAPTIVE_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }


        private static CadcTestConfig LocalBoundary(string name, int field, int sax, int say, int saz, int sbx, int sby, int sbz, int splitCount)
        {
            var c = Base(name, field, 0f, 0f, 0f, 32, 0);
            c.FieldParam = 0.5f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = 6;
            c.InitialSplitGrid = true;
            c.SplitCount = splitCount;
            c.SplitAX = sax; c.SplitAY = say; c.SplitAZ = saz;
            c.SplitBX = sbx; c.SplitBY = sby; c.SplitBZ = sbz;
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 0f;
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig A_OneRefinedNextCoarse()
        {
            return LocalBoundary("A_OneRefinedNextCoarse", 25, 8, 8, 8, 0, 0, 0, 1);
        }

        public static CadcTestConfig B_MultipleFineNextCoarse()
        {
            var c = LocalBoundary("B_MultipleFineNextCoarse", 21, 1, 8, 8, 0, 0, 0, 1);
            c.KappaMax = 1f / (0.44f * 0.5f);
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig C_CurvedSurfaceBoundary()
        {
            var c = LocalBoundary("C_CurvedSurfaceBoundary", 21, 4, 8, 8, 0, 0, 0, 1);
            c.KappaMax = 1f / (0.44f * 0.5f);
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig D_TwoDistinctSheetsBoundary()
        {
            var c = LocalBoundary("D_TwoDistinctSheetsBoundary", 29, 8, 6, 2, 12, 11, 6, 2);
            c.KappaMax = 1f / (0.38f * 0.5f);
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig E_CaveRoofThinWallBoundary()
        {
            var c = LocalBoundary("E_CaveRoofThinWallBoundary", 20, 8, 5, 8, 0, 0, 0, 1);
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.99f; c.KappaMax = 0f;
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig F_MultipleEdgeRootsNearInterface()
        {
            var c = LocalBoundary("F_MultipleEdgeRootsNearInterface", 26, 8, 8, 8, 0, 0, 0, 1);
            c.ExpectedOutcome = "ADAPTIVE_ACCEPT_MULTIPLE_ROOTS_RESOLVED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig G_DomainBoundaryInterface()
        {
            var c = LocalBoundary("G_DomainBoundaryInterface", 23, 0, 4, 4, 0, 0, 0, 1);
            c.KappaMax = 1f / (0.44f * 0.5f);
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig H_TraversalOrderA()
        {
            var c = LocalBoundary("H_TraversalOrderA", 21, 1, 8, 8, 0, 0, 0, 1);
            c.KappaMax = 1f / (0.44f * 0.5f);
            c.ReverseTraversal = false;
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_ACCEPT_EXPECTED";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig H_TraversalOrderB()
        {
            var c = H_TraversalOrderA();
            c.Name = "H_TraversalOrderB";
            c.ReverseTraversal = true;
            c.FinishDefaults(); return c;
        }


        private static CadcTestConfig LocalBoundaryNamed(string name, int field, int sax, int say, int saz, float lf = 1f, float gmin = 0.99f, float gedge = 0.01f, float kmax = 0f)
        {
            var c = Base(name, field, 0f, 0f, 0f, 32, 0);
            c.FieldParam = 0.5f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = 6;
            c.InitialSplitGrid = true;
            c.SplitCount = 1;
            c.SplitAX = sax; c.SplitAY = say; c.SplitAZ = saz;
            c.Lf = lf; c.Gmin = gmin; c.GedgeMin = gedge; c.KappaMax = kmax;
            c.ExpectedOutcome = "ADAPTIVE_BOUNDARY_TEST_DECLARED";
            c.FinishDefaults(); return c;
        }

        private static CadcTestConfig EdgeBoundary(string name, int mode, bool reverse)
        {
            var c = Base(name, mode, 0f, 0f, 0f, 32, 0);
            c.FieldParam = 0.5f;
            c.LocalAdaptive = true; c.LatticeLevel = 6; c.MaxExpLevel = 6;
            c.InitialSplitGrid = true; c.SplitCount = 1;
            c.SplitAX = 8; c.SplitAY = 8; c.SplitAZ = 8;
            c.ReverseTraversal = reverse;
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 0f;
            c.ExpectedOutcome = (mode == 32) ? "EXPLICIT_REJECT_EXACT_FINE_NODE_BOUNDARY_ROOT" : "ACCEPT_ADAPTIVE_NEAR_BOUNDARY_ROOT_AGREEMENT";
            c.FinishDefaults(); return c;
        }

        public static CadcTestConfig SF1_EdgeRootBoundaryBelow() { return EdgeBoundary("SF1_EdgeRootBoundaryBelow", 30, false); }
        public static CadcTestConfig SF1_EdgeRootBoundaryAbove() { return EdgeBoundary("SF1_EdgeRootBoundaryAbove", 31, false); }
        public static CadcTestConfig SF1_EdgeRootBoundaryExact() { return EdgeBoundary("SF1_EdgeRootBoundaryExact", 32, false); }
        public static CadcTestConfig SF2_OneCoarseFaceMultipleFine() { var c = LocalBoundaryNamed("SF2_OneCoarseFaceMultipleFine", 25, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_ONE_COARSE_FACE_MULTIPLE_FINE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig SF3_MultipleRootsSharedFace() { var c = LocalBoundaryNamed("SF3_MultipleRootsSharedFace", 26, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_MULTIPLE_ROOTS_SHARED_FACE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig SF4_TwoSheetsSharedFace() { var c = LocalBoundaryNamed("SF4_TwoSheetsSharedFace", 29, 8, 6, 2); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_TWO_DISTINCT_SHEETS_SHARED_FACE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig SF5_ThinWallSharedFace() { var c = LocalBoundaryNamed("SF5_ThinWallSharedFace", 20, 8, 5, 8); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_THIN_WALL_SHARED_FACE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig SF6_TraversalA() { return EdgeBoundary("SF6_TraversalA", 30, false); }
        public static CadcTestConfig SF6_TraversalB() { return EdgeBoundary("SF6_TraversalB", 31, true); }
        public static CadcTestConfig SF7_DomainBoundarySharedFace() { var c = LocalBoundaryNamed("SF7_DomainBoundarySharedFace", 23, 0, 4, 4); c.KappaMax = 1f / (0.44f * 0.5f); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_DOMAIN_BOUNDARY_SHARED_FACE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig SF8_MultipleRefinementWaves() { var c = LocalBoundaryNamed("SF8_MultipleRefinementWaves", 29, 8, 6, 2); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "ACCEPT_ADAPTIVE_MULTIPLE_REFINEMENT_WAVES"; c.FinishDefaults(); return c; }

        public static CadcTestConfig N1() { var c = LocalBoundaryNamed("N1_LowFrequencyHighAmplitudeNoise", 33, 8, 8, 8, 100f, 0.001f, 0.0002f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_LOW_FREQ_HIGH_AMP_NOISE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N2() { var c = LocalBoundaryNamed("N2_FiveOctaveFBM", 34, 8, 8, 8, 300f, 0.0001f, 0.00005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_FIVE_OCTAVE_FBM"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N3() { var c = LocalBoundaryNamed("N3_HighFrequencyNearLimit", 35, 8, 8, 8, 1200f, 0.00001f, 0.00001f, 8f); c.ExpectedOutcome = "EXPLICIT_REJECT_OR_REFINED_HIGH_FREQ_NEAR_SAMPLING_LIMIT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N4() { var c = LocalBoundaryNamed("N4_MultipleZeroCrossingsOnEdge", 36, 8, 8, 8, 400f, 0.0001f, 0.00005f, 8f); c.ExpectedOutcome = "REFINE_OR_EXPLICIT_REJECT_MULTIPLE_EDGE_ZERO_CROSSINGS"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N5() { var c = LocalBoundaryNamed("N5_MultipleSheetsInCellNoise", 26, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_MULTIPLE_SHEETS_IN_CELL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N6() { var c = LocalBoundaryNamed("N6_NoisePlusThinWall", 37, 8, 8, 8, 300f, 0.001f, 0.0002f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_NOISE_PLUS_THIN_WALL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N7() { var c = LocalBoundaryNamed("N7_LargeCaveCurvedRoof", 28, 8, 8, 8, 2f, 0.02f, 0.005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_LARGE_CAVE_CURVED_ROOF"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N8() { var c = LocalBoundaryNamed("N8_InterconnectedCaveTunnelNetwork", 38, 8, 8, 8, 300f, 0.001f, 0.0002f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_INTERCONNECTED_CAVE_TUNNEL_NETWORK"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N9() { var c = LocalBoundaryNamed("N9_OverhangUndersideSurface", 28, 4, 8, 8, 2f, 0.02f, 0.005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_OVERHANG_UNDERSIDE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N10() { var c = LocalBoundaryNamed("N10_ThinShellControlledThickness", 20, 8, 5, 8); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_THIN_SHELL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N11() { var c = LocalBoundaryNamed("N11_TwoCloselySpacedSurfaces", 26, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_TWO_CLOSE_SURFACES"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N12() { var c = LocalBoundaryNamed("N12_MultipleDisconnectedComponents", 29, 8, 6, 2); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_MULTIPLE_DISCONNECTED_COMPONENTS"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N13() { var c = LocalBoundaryNamed("N13_CaveRoofOverhangIntersection", 28, 2, 8, 8, 2f, 0.02f, 0.005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_CAVE_ROOF_OVERHANG_INTERSECTION"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N14() { var c = LocalBoundaryNamed("N14_TunnelCrossingRegionBoundary", 40, 2, 8, 8, 1f, 0.01f, 0.005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_TUNNEL_CROSSING_REGION_BOUNDARY"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N15() { var c = LocalBoundaryNamed("N15_FBMCrossingL5L6", 34, 8, 8, 8, 300f, 0.0001f, 0.00005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_FBM_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N16() { var c = LocalBoundaryNamed("N16_ThinWallCrossingL5L6", 20, 8, 5, 8); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_THIN_WALL_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N17() { var c = LocalBoundaryNamed("N17_CaveRoofOverhangCrossingL5L6", 28, 2, 8, 8, 2f, 0.02f, 0.005f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_CAVE_ROOF_OVERHANG_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N18() { var c = LocalBoundaryNamed("N18_MultipleRootsNearInterface", 26, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_MULTIPLE_ROOTS_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N19() { var c = LocalBoundaryNamed("N19_TwoSheetsCrossingInterface", 29, 8, 6, 2); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_TWO_SHEETS_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N20A() { var c = LocalBoundaryNamed("N20_TraversalOrderA", 21, 1, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.ExpectedOutcome = "ACCEPT_DETERMINISTIC_TRAVERSAL_ORDER"; c.FinishDefaults(); return c; }
        public static CadcTestConfig N20B() { var c = LocalBoundaryNamed("N20_TraversalOrderB", 21, 1, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.ReverseTraversal = true; c.ExpectedOutcome = "ACCEPT_DETERMINISTIC_TRAVERSAL_ORDER"; c.FinishDefaults(); return c; }

        private static CadcTestConfig MixedLocal(string name, int field, int sax, int say, int saz, int splitCount = 1, int sbx = 0, int sby = 0, int sbz = 0)
        {
            var c = Base(name, field, 0f, 0f, 0f, 32, 0);
            c.FieldParam = 0.5f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = 6;
            c.DepthCapLevel = 6;
            c.InitialSplitGrid = true;
            c.SplitCount = splitCount;
            c.SplitAX = sax; c.SplitAY = say; c.SplitAZ = saz;
            c.SplitBX = sbx; c.SplitBY = sby; c.SplitBZ = sbz;
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 0f;
            c.TrueMixedLod = true;
            c.RefineMixedRootFaces = false;
            c.EnableWindingValidation = true;
            c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT";
            c.FinishDefaults();
            return c;
        }

        public static CadcTestConfig M1() { var c = MixedLocal("M1_SingleCoarseFineBoundary", 21, 4, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M2() { var c = MixedLocal("M2_MultipleRootsAtCoarseFineInterface", 55, 8, 8, 8); c.ExpectedOutcome = "ACCEPT_MULTIROOT_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M3() { var c = MixedLocal("M3_TwoSheetsAtCoarseFineInterface", 29, 8, 6, 2, 2, 12, 11, 6); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M4() { var c = MixedLocal("M4_ThinWallCrossingBoundary", 20, 8, 5, 8); c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M5() { var c = MixedLocal("M5_OverhangCrossingMultipleLods", 28, 2, 8, 8); c.Lf = 4f; c.Gmin = 0.02f; c.GedgeMin = 0.005f; c.KappaMax = 8f; c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M6() { var c = MixedLocal("M6_CaveRoofCrossingBoundary", 28, 8, 5, 8); c.Lf = 4f; c.Gmin = 0.02f; c.GedgeMin = 0.005f; c.KappaMax = 8f; c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M7() { var c = MixedLocal("M7_TunnelAcrossNeighborLods", 40, 2, 8, 8, 2, 8, 8, 8); c.Lf = 2f; c.Gmin = 0.01f; c.GedgeMin = 0.005f; c.KappaMax = 8f; c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M8() { var c = MixedLocal("M8_MultipleComponentsAtInterface", 29, 8, 6, 2); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M9A() { var c = MixedLocal("M9_SharedFaceTraversalForward", 21, 1, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.ExpectedOutcome = "TRUE_MIXED_LOD_TRAVERSAL_IDENTICAL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M9B() { var c = MixedLocal("M9_SharedFaceTraversalReversed", 21, 1, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.ReverseTraversal = true; c.ExpectedOutcome = "TRUE_MIXED_LOD_TRAVERSAL_IDENTICAL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M9C() { var c = MixedLocal("M9_SharedFaceTraversalRandom", 21, 1, 8, 8); c.KappaMax = 1f / (0.44f * 0.5f); c.RandomTraversal = true; c.TraversalSeed = 17; c.ExpectedOutcome = "TRUE_MIXED_LOD_TRAVERSAL_IDENTICAL"; c.FinishDefaults(); return c; }
        public static CadcTestConfig M10()
        {
            var c = Base("M10_ThreeLevelJunction", 21, 0f, 0f, 0f, 32, 0);
            c.FieldParam = 0.5f;
            c.LocalAdaptive = true; c.LatticeLevel = 6; c.MaxExpLevel = 6; c.DepthCapLevel = 6;
            c.InitLevel = 4;
            c.Lf = 1f; c.Gmin = 0.99f; c.GedgeMin = 0.01f; c.KappaMax = 1f / (0.44f * 0.5f);
            c.TrueMixedLod = true; c.RefineMixedRootFaces = false; c.EnableWindingValidation = true;
            c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT";
            c.FinishDefaults(); return c;
        }
        public static CadcTestConfig M11() { var c = MixedLocal("M11_MultipleRootsNearSubdivisionBoundary", 55, 7, 8, 8); c.ExpectedOutcome = "ACCEPT_MULTIROOT_MIXED_LOD"; c.FinishDefaults(); return c; }
        public static CadcTestConfig S7_ZeroExact() { return EdgeBoundary("S7_ZeroExact", 58, false); }
        public static CadcTestConfig S7_ZeroPositivePerturb() { return EdgeBoundary("S7_ZeroPositivePerturb", 56, false); }
        public static CadcTestConfig S7_ZeroNegativePerturb() { return EdgeBoundary("S7_ZeroNegativePerturb", 57, false); }
        public static CadcTestConfig S7_ThinWallWithNoise() { var c = LocalBoundaryNamed("S7_ThinWallWithNoise", 37, 8, 8, 8, 300f, 0.001f, 0.0002f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_COMBINED_THIN_WALL_NOISE"; c.FinishDefaults(); return c; }
        public static CadcTestConfig S7_IntersectingTunnels() { var c = LocalBoundaryNamed("S7_IntersectingTunnels", 38, 8, 8, 8, 300f, 0.001f, 0.0002f, 8f); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT_TWO_INTERSECTING_TUNNELS"; c.FinishDefaults(); return c; }
        public static CadcTestConfig S7_MultiComponentMixed() { var c = MixedLocal("S7_MultiComponentMixed", 29, 8, 6, 2, 2, 12, 11, 6); c.KappaMax = 1f / (0.38f * 0.5f); c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT_MULTI_COMPONENT"; c.FinishDefaults(); return c; }
        public static CadcTestConfig S7_TunnelMixedClone() { var c = MixedLocal("S7_TunnelMixedClone", 40, 2, 8, 8, 2, 8, 8, 8); c.Lf = 2f; c.Gmin = 0.01f; c.GedgeMin = 0.005f; c.KappaMax = 8f; c.ExpectedOutcome = "TRUE_MIXED_LOD_ACCEPT_TUNNEL"; c.FinishDefaults(); return c; }

        public static CadcTestConfig M12() { var c = Stage5Config("M12_MixedLevelComplexField", 10, "ACCEPT_OR_EXPLICIT_REJECT"); c.ExpectedOutcome = "ACCEPT_OR_EXPLICIT_REJECT"; c.FinishDefaults(); return c; }

        private static CadcTestConfig Stage5Config(string name, int preset, string expected)
        {
            var c = Base(name, 50, 0f, 0f, 0f, 48, 0);
            c.FieldParam = 0.75f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = 6;
            c.DepthCapLevel = 6;
            c.Region3x3 = true;
            c.S5Preset = preset;
            c.RefineMixedRootFaces = false;
            c.TrueMixedLod = true;
            c.EnableWindingValidation = true;
            c.Lf = 2f;
            c.Gmin = 0.02f;
            c.GedgeMin = 0.005f;
            c.KappaMax = 8f;
            c.ExpectedOutcome = expected;
            c.FinishDefaults();
            return c;
        }

        private static CadcTestConfig Stage51ReferenceConfig(string name, int preset, string expected)
        {
            var c = Base(name, 50, 0f, 0f, 0f, 48, 0);
            c.FieldParam = 0.75f;
            c.LocalAdaptive = true;
            c.LatticeLevel = 6;
            c.MaxExpLevel = 6;
            c.DepthCapLevel = 6;
            c.Region3x3 = true;
            c.S5Preset = preset;
            c.RefineMixedRootFaces = true;
            c.TrueMixedLod = false;
            c.EnableWindingValidation = true;
            c.Lf = 2f;
            c.Gmin = 0.02f;
            c.GedgeMin = 0.005f;
            c.KappaMax = 8f;
            c.ExpectedOutcome = expected;
            c.FinishDefaults();
            return c;
        }

        public static CadcTestConfig S51REF_I1() { return Stage51ReferenceConfig("S51REF_I1_PlanetBaseline", 1, "STAGE51_REFERENCE_ACCEPT"); }
        public static CadcTestConfig S51REF_I8() { return Stage51ReferenceConfig("S51REF_I8_MixedLodPlanet", 8, "STAGE51_REFERENCE_ACCEPT"); }

        public static CadcTestConfig I1() { return Stage5Config("I1_PlanetBaseline", 1, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I2() { return Stage5Config("I2_PlanetNoise", 2, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I3() { return Stage5Config("I3_HighAmplitudeTerrain", 3, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I4() { return Stage5Config("I4_CaveSystem", 4, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I5() { return Stage5Config("I5_Overhangs", 5, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I6() { return Stage5Config("I6_ThinWalls", 6, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I7() { return Stage5Config("I7_MultipleComponents", 7, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I8() { return Stage5Config("I8_MixedLodPlanet", 8, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I9() { return Stage5Config("I9_CrossRegionCave", 9, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I10() { return Stage5Config("I10_ComplexMixedLod", 10, "ACCEPT_OR_EXPLICIT_REJECT"); }
        public static CadcTestConfig I10CaveProbe() { var c = Stage5Config("I10_CaveProbe", 10, "FIELD_PROBE_CAVE_PRESENT"); c.ProbeField = true; return c; }
        public static CadcTestConfig I10NoCaveProbe() { var c = Stage5Config("I10_NoCaveProbe", 11, "FIELD_PROBE_CAVE_ABSENT"); c.ProbeField = true; return c; }
        public static CadcTestConfig NegativeWindingConflict() { var c = Stage5Config("NEG_WindingConflict", 8, "GPU_VALIDATOR_DETECTS_INJECTED_CONFLICT"); c.InjectWindingConflict = true; c.EnableWindingValidation = true; return c; }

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
