using System;

namespace VoxelTerrainDelivery.MultiRegion
{
    /// <summary>One 3x3 LOD configuration. Region index = rx + 3 * rz.</summary>
    public sealed class MultiRegionConfig
    {
        public string id;
        public string name;
        public string description;
        public int[] lods;
        public bool supported;
        public string rejectionReason;
    }

    public static class MultiRegionConfigurations
    {
        public const int Grid = 3;
        public const int RegionCount = 9;
        public const int Center = 4;
        public const int South = 1;
        public const int North = 7;
        public const int West = 3;
        public const int East = 5;

        public static readonly MultiRegionConfig[] All =
        {
            new MultiRegionConfig
            {
                id = "A",
                name = "A — Uniform LOD",
                description = "All nine regions use fine LOD0 (h = 0.25).",
                lods = new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0 },
                supported = true
            },
            new MultiRegionConfig
            {
                id = "B",
                name = "B — One coarser region",
                description = "Center region uses medium LOD1 (h = 0.5); all eight neighbors are fine LOD0 (h = 0.25). 2:1 face difference.",
                lods = new[] { 0, 0, 0, 0, 1, 0, 0, 0, 0 },
                supported = true
            },
            new MultiRegionConfig
            {
                id = "C",
                name = "C — Two adjacent coarser regions",
                description = "Center and north-center regions use medium LOD1 (h = 0.5); the other seven regions are fine LOD0 (h = 0.25). 2:1 face difference.",
                lods = new[] { 0, 0, 0, 0, 1, 0, 0, 1, 0 },
                supported = true
            },
            new MultiRegionConfig
            {
                id = "D",
                name = "D — Mixed LOD cross",
                description = "Coarse center LOD2 (h = 1.0), medium edge regions LOD1 (h = 0.5), fine corner regions LOD0 (h = 0.25). Every shared face is 2:1; the four shared corner lines have levels 0/1/1/2.",
                lods = new[] { 0, 1, 0, 1, 2, 1, 0, 1, 0 },
                supported = true
            },
            new MultiRegionConfig
            {
                id = "E",
                name = "E — Maximum supported 2:1 difference",
                description = "Coarse center LOD2 (h = 1.0) with all eight neighbors at medium LOD1 (h = 0.5). Every shared face is the maximum supported 2:1 difference; no face exceeds 2:1.",
                lods = new[] { 1, 1, 1, 1, 2, 1, 1, 1, 1 },
                supported = true
            }
        };

        /// <summary>Explicitly unsupported probe: center LOD2 with fine LOD0 neighbors (4:1 face difference).</summary>
        public static readonly MultiRegionConfig Unsupported4To1 = new MultiRegionConfig
        {
            id = "E_unsupported_4to1",
            name = "Unsupported probe — 4:1 face difference",
            description = "Center coarse LOD2 (h = 1.0) with all eight neighbors fine LOD0 (h = 0.25). This exceeds the 2:1 face balance rule and is rejected before any GPU dispatch.",
            lods = new[] { 0, 0, 0, 0, 2, 0, 0, 0, 0 },
            supported = false,
            rejectionReason = "Center LOD2 (h=1.0) shares faces with LOD0 (h=0.25): 4:1 face difference exceeds the supported 2:1 balance rule."
        };

        public static string LodName(int lod)
        {
            switch (lod)
            {
                case 0: return "Fine LOD0 (h=0.25)";
                case 1: return "Medium LOD1 (h=0.50)";
                case 2: return "Coarse LOD2 (h=1.00)";
                default: return "LOD" + lod;
            }
        }

        public static string LodShort(int lod)
        {
            switch (lod)
            {
                case 0: return "L0 fine";
                case 1: return "L1 medium";
                case 2: return "L2 coarse";
                default: return "L" + lod;
            }
        }

        public static float LodStep(int lod)
        {
            return 0.25f * (1 << lod);
        }

        public static int RegionRx(int region) { return region % Grid; }
        public static int RegionRz(int region) { return region / Grid; }
        public static int RegionIndex(int rx, int rz) { return rx + Grid * rz; }

        /// <summary>Checks the 2:1 face balance rule. Diagonal corner differences are handled by the finest-owner line rule.</summary>
        public static bool Validate(int[] lods, out string reason)
        {
            reason = null;
            if (lods == null || lods.Length != RegionCount)
            {
                reason = "Expected exactly 9 region LOD levels.";
                return false;
            }
            for (int i = 0; i < RegionCount; i++)
            {
                if (lods[i] < 0 || lods[i] > 2)
                {
                    reason = "Region " + i + " has unsupported LOD level " + lods[i] + ".";
                    return false;
                }
            }
            for (int rz = 0; rz < Grid; rz++)
            {
                for (int rx = 0; rx < Grid; rx++)
                {
                    int r = RegionIndex(rx, rz);
                    if (rx + 1 < Grid)
                    {
                        int n = RegionIndex(rx + 1, rz);
                        if (Math.Abs(lods[r] - lods[n]) > 1)
                        {
                            reason = "Face between region " + r + " (LOD" + lods[r] + ") and region " + n + " (LOD" + lods[n] + ") has " + (1 << Math.Abs(lods[r] - lods[n])) + ":1 difference; supported maximum is 2:1.";
                            return false;
                        }
                    }
                    if (rz + 1 < Grid)
                    {
                        int n = RegionIndex(rx, rz + 1);
                        if (Math.Abs(lods[r] - lods[n]) > 1)
                        {
                            reason = "Face between region " + r + " (LOD" + lods[r] + ") and region " + n + " (LOD" + lods[n] + ") has " + (1 << Math.Abs(lods[r] - lods[n])) + ":1 difference; supported maximum is 2:1.";
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        public static int[] CloneLods(int[] lods)
        {
            var copy = new int[lods.Length];
            Array.Copy(lods, copy, lods.Length);
            return copy;
        }
    }
}
