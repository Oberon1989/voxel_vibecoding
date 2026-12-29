using UnityEngine;
using VoxelPlanetEngine.GPU;
using VoxelPlanetEngine.Generation;

namespace VoxelPlanetEngine.Core
{
    /// <summary>
    /// Turns <see cref="PlanetSettings"/> into the immutable data the GPU consumes:
    /// the planet descriptor, the Stage 1 probe grid, and render bounds. It also holds
    /// the deterministic placement maths (surface anchor, planet frame) so every system
    /// computes identical positions for the same inputs.
    /// </summary>
    public static class PlanetGenerator
    {
        /// <summary>Builds and validates the parameter block. Logs and returns false on bad input.</summary>
        public static bool TryBuildParameters(PlanetSettings settings, out PlanetParameters parameters, out string error)
        {
            parameters = default;
            error = null;
            if (settings == null)
            {
                error = "PlanetSettings is null.";
                return false;
            }

            settings.Clamp();
            parameters = settings.ToParameters();

            error = parameters.Validate();
            if (error != null)
            {
                return false;
            }
            return true;
        }

        /// <summary>Point on the reference sphere along <paramref name="direction"/>.</summary>
        public static Vector3 AnchorPoint(in PlanetParameters p, Vector3 direction)
        {
            Vector3 dir = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.up;
            return new Vector3((float)p.CenterX, (float)p.CenterY, (float)p.CenterZ) + dir * p.Radius;
        }

        /// <summary>
        /// Builds the Stage 1 probe grid: a cube of samples centred on the surface anchor,
        /// so the grid contains air above the surface, solid material, caves and overhangs.
        /// </summary>
        public static bool TryBuildSurfaceGrid(in PlanetParameters p, Vector3 direction, int resolution,
            out DensityGridDescGPU grid, out string error)
        {
            grid = default;
            error = null;

            if (resolution < 2)
            {
                error = $"SampleResolution must be >= 2 (got {resolution}).";
                return false;
            }

            Vector3 anchor = AnchorPoint(p, direction);
            float extent = p.VoxelSize * (resolution - 1);
            Vector3 origin = anchor - new Vector3(extent, extent, extent) * 0.5f;

            grid = DensityGridDescGPU.Create(origin, p.VoxelSize, resolution, resolution, resolution);
            return true;
        }

        /// <summary>Bounds used for GPU draw culling; must enclose every emitted box.</summary>
        public static Bounds GridBounds(in DensityGridDescGPU grid)
        {
            float halfExtent = (grid.SizeX - 1) * grid.VoxelSize * 0.5f + grid.VoxelSize;
            Vector3 center = grid.Origin + new Vector3(grid.SizeX - 1, grid.SizeY - 1, grid.SizeZ - 1) * grid.VoxelSize * 0.5f;
            return new Bounds(center, new Vector3(halfExtent, halfExtent, halfExtent) * 2f);
        }

        /// <summary>
        /// Builds the GPU descriptor plus the grid for the Stage 1 probe in one step.
        /// Returns false with a reason when the configuration cannot be rendered.
        /// </summary>
        public static bool TryBuildProbe(PlanetSettings settings, out PlanetParameters parameters,
            out PlanetDescGPU descriptor, out DensityGridDescGPU grid, out string error)
        {
            descriptor = default;
            grid = default;

            if (!TryBuildParameters(settings, out parameters, out error))
            {
                return false;
            }

            descriptor = PlanetDescGPU.FromParameters(parameters);
            return TryBuildSurfaceGrid(parameters, settings.SurfaceAnchorDirection, settings.SampleResolution,
                out grid, out error);
        }
    }
}
