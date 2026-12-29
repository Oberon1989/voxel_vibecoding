using UnityEngine;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Runtime state of one planet: the immutable parameters, the GPU descriptor, the
    /// Stage 1 probe grid and its bounds. <see cref="Revision"/> increments whenever the
    /// planet is regenerated, which is how GPU consumers (visualiser, profiler, later the
    /// octree and collider systems) know their derived buffers are stale.
    /// </summary>
    public sealed class PlanetData
    {
        public PlanetParameters Parameters { get; private set; }
        public PlanetDescGPU Descriptor { get; private set; }
        public DensityGridDescGPU ProbeGrid { get; private set; }
        public Bounds ProbeBounds { get; private set; }
        public int Revision { get; private set; }
        public bool IsValid { get; private set; }

        /// <summary>Planet centre in double-precision planet space.</summary>
        public Double3 Center => new Double3(Parameters.CenterX, Parameters.CenterY, Parameters.CenterZ);

        /// <summary>Reference radius in metres.</summary>
        public double Radius => Parameters.Radius;

        /// <summary>Surface anchor point the probe grid is centred on.</summary>
        public Vector3 Anchor
        {
            get
            {
                Vector3 dir = PlanetGenerator.AnchorPoint(Parameters, Vector3.up);
                // AnchorPoint normalises the direction; re-derive the stored anchor here.
                Vector3 stored = PlanetGenerator.AnchorPoint(Parameters, AnchorDirection);
                return stored.sqrMagnitude > 0f ? stored : dir;
            }
        }

        /// <summary>Unit direction of the probe grid centre.</summary>
        public Vector3 AnchorDirection { get; private set; }

        public void Rebuild(in PlanetParameters parameters, in PlanetDescGPU descriptor,
            in DensityGridDescGPU grid, Vector3 anchorDirection)
        {
            Parameters = parameters;
            Descriptor = descriptor;
            ProbeGrid = grid;
            AnchorDirection = anchorDirection.sqrMagnitude > 1e-8f ? anchorDirection.normalized : Vector3.up;
            ProbeBounds = PlanetGenerator.GridBounds(grid);
            IsValid = true;
            Revision++;
        }

        /// <summary>Marks the planet as unusable without bumping the revision (used on fatal errors).</summary>
        public void Invalidate()
        {
            IsValid = false;
        }

        /// <summary>Density field value at a planet-space position using the CPU reference path.</summary>
        public float SampleDensityCpu(Vector3 planetSpacePosition)
        {
            var p = new Float3(planetSpacePosition.x, planetSpacePosition.y, planetSpacePosition.z);
            return PlanetDensityCpu.SampleDensity(Parameters, p);
        }
    }
}
