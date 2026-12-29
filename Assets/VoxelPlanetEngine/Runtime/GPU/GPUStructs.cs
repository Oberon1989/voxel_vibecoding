using System;
using System.Runtime.InteropServices;
using UnityEngine;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.GPU
{
    /// <summary>16-byte integer vector used by the GPU structs (no Unity.Mathematics dependency).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Int4 : IEquatable<Int4>
    {
        public int X, Y, Z, W;

        public Int4(int x, int y, int z, int w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public bool Equals(Int4 other) => X == other.X && Y == other.Y && Z == other.Z && W == other.W;
        public override bool Equals(object obj) => obj is Int4 other && Equals(other);
        public override int GetHashCode() => X ^ (Y << 8) ^ (Z << 16) ^ (W << 24);
        public override string ToString() => $"({X}, {Y}, {Z}, {W})";
    }

    /// <summary>
    /// HLSL mirror: <c>struct PlanetDesc</c> in Shaders/Common/PlanetCommon.hlsl.
    /// Every member is a 16-byte block so C# and HLSL strides are unambiguous.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PlanetDescGPU
    {
        public Vector4 CenterRadius;  // xyz: planet centre (m, planet space), w: reference radius
        public Vector4 ScaleParams;   // x: voxelSize, y: seaLevel, z: surfaceHeight, w: caveAmplitude
        public Vector4 NoiseFreqs;    // x: continent, y: regional, z: local, w: warp domain scale
        public Vector4 NoiseAmps;     // x: continent, y: mountains, z: local, w: overhang (metres)
        public Vector4 NoiseShape;    // x: caveThreshold, y: caveness, z: caveScale, w: overhangScale
        public Int4 Ints;             // x: seed, y/z/w: planet/regional/local octaves
        public Int4 Flags;            // x: caves, y: oceans, z: overhangs, w: reserved
        public Vector4 Extra;         // x: warpStrength, y: snowLine, z/w reserved

        public const int StrideBytes = 128;

        public static PlanetDescGPU FromParameters(in PlanetParameters p)
        {
            PlanetDescGPU d;
            d.CenterRadius = new Vector4((float)p.CenterX, (float)p.CenterY, (float)p.CenterZ, p.Radius);
            d.ScaleParams = new Vector4(p.VoxelSize, p.SeaLevel, p.SurfaceHeight, p.CaveAmplitude);
            d.NoiseFreqs = new Vector4(p.ContinentScale, p.RegionalScale, p.LocalScale, p.WarpScale);
            d.NoiseAmps = new Vector4(p.ContinentAmplitude, p.MountainAmplitude, p.LocalAmplitude, p.OverhangAmplitude);
            d.NoiseShape = new Vector4(p.CaveThreshold, p.Caveness, p.CaveScale, p.OverhangScale);
            d.Ints = new Int4(p.Seed, p.PlanetOctaves, p.RegionalOctaves, p.LocalOctaves);
            d.Flags = new Int4(p.EnableCaves ? 1 : 0, p.EnableOceans ? 1 : 0, p.EnableOverhangs ? 1 : 0, 0);
            d.Extra = new Vector4(p.WarpStrength, p.SnowLine, 0f, 0f);
            return d;
        }
    }

    /// <summary>
    /// HLSL mirror: <c>struct DensityGridDesc</c>. Describes an axis-aligned cube of
    /// density samples in planet space.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DensityGridDescGPU
    {
        public Vector4 OriginVoxel; // xyz: grid origin (planet space, m), w: sample spacing (m)
        public Int4 Dims;           // xyz: sample counts, w: total samples (x*y*z)

        public const int StrideBytes = 32;

        public static DensityGridDescGPU Create(Vector3 origin, float voxelSize, int sizeX, int sizeY, int sizeZ)
        {
            DensityGridDescGPU g;
            g.OriginVoxel = new Vector4(origin.x, origin.y, origin.z, voxelSize);
            g.Dims = new Int4(sizeX, sizeY, sizeZ, sizeX * sizeY * sizeZ);
            return g;
        }

        public int SizeX => Dims.X;
        public int SizeY => Dims.Y;
        public int SizeZ => Dims.Z;
        public int SampleCount => Dims.W;
        public float VoxelSize => OriginVoxel.w;
        public Vector3 Origin => new Vector3(OriginVoxel.x, OriginVoxel.y, OriginVoxel.z);

        /// <summary>World position of sample (x, y, z). Must match the GPU formula exactly.</summary>
        public Vector3 SamplePosition(int x, int y, int z) =>
            Origin + new Vector3(x, y, z) * VoxelSize;

        /// <summary>Linear index used by every kernel: x + Nx * (y + Ny * z).</summary>
        public int SampleIndex(int x, int y, int z) => x + SizeX * (y + SizeY * z);
    }

    /// <summary>HLSL mirror: <c>struct VoxelInstance</c> used by the indirect surface draw.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VoxelInstanceGPU
    {
        public Vector4 PositionScale; // xyz: box centre (world m), w: box size (m)
        public Vector4 Color;         // rgb: albedo

        public const int StrideBytes = 32;
    }

    /// <summary>
    /// HLSL mirror: <c>struct OctreeNode</c> in Resources/Shaders/Octree.compute.
    /// The tree lives in one linear buffer; children indices live in a parallel
    /// <c>_Children</c> buffer at <c>Meta.y + k</c> (Meta.y = nodeIndex * 8).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct OctreeNodeGPU
    {
        public Vector4 CenterSize; // xyz: node centre (planet space m), w: node size (m)
        public Int4 Meta;          // x parent (-1 = root/free), y firstChild slot, z depth, w reserved
        public Int4 State;         // x isLeaf, y subtreeMaxDepth, z lodDesiredDepth, w balanceRequirement
        public Int4 Requests;      // x flags: 1 subdivide, 2 merge-eligible, 4 visible

        public const int StrideBytes = 64;

        public bool IsLeaf => State.X == 1;
        public bool IsAllocated => Meta.X >= 0 || (Meta.Z == 0 && CenterSize.w > 0f);
        public int Depth => Meta.Z;
        public int SubtreeMaxDepth => State.Y;
        public int DesiredDepth => State.Z;
        public int BalanceRequirement => State.W;
        public int FirstChildSlot => Meta.Y;
        public bool Visible => (Requests.X & 4) != 0;
        public bool SubdivideRequested => (Requests.X & 1) != 0;
        public Vector3 Center => new Vector3(CenterSize.x, CenterSize.y, CenterSize.z);
        public float Size => CenterSize.w;
    }

    /// <summary>GPU octree counters, read back on demand for diagnostics and tests.</summary>
    public readonly struct OctreeCounters
    {
        public readonly int FreeNodes;
        public readonly int Capacity;
        public readonly int VisibleLeaves;
        public readonly int AllocationFailures;

        public OctreeCounters(int freeNodes, int capacity, int visibleLeaves, int allocationFailures)
        {
            FreeNodes = freeNodes;
            Capacity = capacity;
            VisibleLeaves = visibleLeaves;
            AllocationFailures = allocationFailures;
        }

        public int AllocatedNodes => Capacity - FreeNodes;
    }

    /// <summary>
    /// Compile-time-safe verification that every C# GPU struct matches its HLSL
    /// counterpart. Called at startup and by the EditMode test suite; a mismatch is
    /// a hard error because a silent stride mismatch corrupts GPU reads.
    /// </summary>
    public static class GPUStructLayouts
    {
        public static int PlanetDescSize => Marshal.SizeOf<PlanetDescGPU>();
        public static int DensityGridDescSize => Marshal.SizeOf<DensityGridDescGPU>();
        public static int VoxelInstanceSize => Marshal.SizeOf<VoxelInstanceGPU>();
        public static int OctreeNodeSize => Marshal.SizeOf<OctreeNodeGPU>();
        public static int Int4Size => Marshal.SizeOf<Int4>();

        public static string Validate()
        {
            if (PlanetDescSize != PlanetDescGPU.StrideBytes)
                return $"PlanetDesc stride mismatch: C#={PlanetDescSize}, HLSL={PlanetDescGPU.StrideBytes}.";
            if (DensityGridDescSize != DensityGridDescGPU.StrideBytes)
                return $"DensityGridDesc stride mismatch: C#={DensityGridDescSize}, HLSL={DensityGridDescGPU.StrideBytes}.";
            if (VoxelInstanceSize != VoxelInstanceGPU.StrideBytes)
                return $"VoxelInstance stride mismatch: C#={VoxelInstanceSize}, HLSL={VoxelInstanceGPU.StrideBytes}.";
            if (Marshal.SizeOf<OctreeNodeGPU>() != OctreeNodeGPU.StrideBytes)
                return $"OctreeNode stride mismatch: C#={Marshal.SizeOf<OctreeNodeGPU>()}, HLSL={OctreeNodeGPU.StrideBytes}.";
            if (Int4Size != 16)
                return $"Int4 must be 16 bytes (got {Int4Size}).";
            return null;
        }
    }
}
