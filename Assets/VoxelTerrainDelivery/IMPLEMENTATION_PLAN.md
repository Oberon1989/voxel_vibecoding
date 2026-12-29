# Voxel Terrain Delivery — Implementation Plan (1 page)

## Goal
Render one deterministic spherical terrain region with surface noise, enclosed cave/tunnel, overhang, and two LOD resolutions in an isolated prototype under `Assets/VoxelTerrainDelivery/`.

## Field
One scalar field `density = Density(worldPosition)` (negative = solid rock, nonnegative = air):
- Sphere radius around (0,0,0), north-pole patch: base radius 25 plus two octaves of 3D value noise.
- Tunnel along Z under the surface with raised mouths near z = -4.6 and +4.6, plus a front ellipsoid mouth chamber and a side pocket, combined with `max(base, carve)`. The tunnel is enclosed in the middle and has a rock roof at the mouth (overhang). All geometry uses this same density function at every LOD.

## GPU-native topology (no Marching Cubes)
Use **adaptive surface nets / dual contouring**:
- Fine grid on `x < 0`: sample step `h = 0.25`, 32 x 48 x 64 cells.
- Coarse grid on `x >= 0`: sample step `2h = 0.5`, 16 x 24 x 32 cells, aligned 2:1 at the plane `x = 0`.
- Fixed deterministic vertex slot per cell (`110,592` slots). `CSBuildCells` evaluates the density at the 8 cell corners, classifies active cells GPU-side, places each vertex at the average of sign-changing cell-edge crossings, and computes a GPU normal from the density gradient.
- `CSBuildFineEdges` emits polygons around all fine-grid sign-changing edges, including the **fine edges on the shared plane x = 0**. On that plane, 2 fine cells meet 2 coarse cells (4-vertex quad) or 1 coarse cell (3-vertex triangle). `CSBuildCoarseEdges` emits polygons around coarse-grid edges away from the transition. `CSBuildIndirectArgs` converts the GPU index counter into indirect draw arguments.
- All topology (density classification, vertex generation, index generation, LOD connectivity) stays in compute shaders. No CPU mesh or topology readback is used for rendering.

## LOD / crack strategy
The plane x = 0 is sampled by the fine grid. Polygons crossing it connect fine cell vertices to coarse cell vertices, with duplicate coarse cells collapsed to triangles. This is one shared dual-cell ownership strategy; no separate seam patch pass is added.

## Rendering
`VoxelTerrainGpu.shader` fetches `_VertexPositions[_Indices[SV_VertexID]]` and `_VertexNormals`, shades rock/grass/cave interior with a directional light, and draws with `Graphics.RenderPrimitivesIndirect`. A small runtime component dispatches once on enable and draws each frame. An editor builder saves the demo scene and a PlayMode capture test saves PNG screenshots and runs targeted mesh checks (readback only for diagnostics, never for topology).

## Safety
All work is in the new directory. Existing V2, V3, VoxelPlanetEngine, ProjectSettings, and Packages stay untouched. Pre-task checkpoint: `C:/unitydev/voxel-checkpoints/voxel-terrain-delivery-20261218`.
