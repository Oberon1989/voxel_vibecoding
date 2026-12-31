# Stage 18 — Local L14 (0.25 m) surface resolution

## Baseline

- Branch: `feature/stage18-l14-surface-resolution`
- Frozen Stage 17 baseline: `feature/stage17-local-mixed-lod` at `e332683` (`origin` matched, clean tree before branching).
- Stage 17 branch, Production and all pre-existing Stage 17/PhaseB/PhaseC files were not modified. Stage 18 is additive:
  - `Assets/VoxelPlanetStage17/PhaseE3/Stage18/`
  - `Assets/VoxelPlanetStage17/PhaseE3/Resources/Stage18/`
  - `Assets/VoxelPlanetStage17/PhaseE3/Editor/Stage18Runner.cs`

## Coordinate and cell-width model

- Lattice unit is 0.25 m (Stage 17 used 0.5 m).
- Domain: 4096 lattice units = 1024 m; center 2048; planet sphere radius 2000 lattice units = 500 m.
- `Width(l) = 1 << (14 - l)` lattice units:
  - L14 = 1 unit = **0.25 m**
  - L13 = 2 units = **0.5 m**
  - L12 = 4 units = 1.0 m, ... L5 = 512 units = 128 m.
- World coordinate: `world = lattice * 0.25 - 512`.
- Centered fixed-point ownership: centered lattice * 1024 (1/1024 lattice ≈ 0.000244 m); negative coordinates, exact zone boundaries and ties use the same integer rules as Stage 17.
- `Stage18CubeLodPolicy.VerifyLevelRepresentation` asserts L13=0.5 m and L14=0.25 m; `Stage18CubeLodPolicy.Uniform(15)` throws `L15 is out of scope`.

## Architecture

- Existing cubic-zone nested optical policy extended to L5..L14, default cubic half-extent 32 cells per level:
  - L14 zone ≈ 8 m local half-extent around the player, L13 ≈ 16 m, L12 ≈ 32 m, ..., L6 ≈ 256 m.
- New separate namespace `VoxelPlanetStage17.Stage18` and copied/adapted compute shaders under `Resources/Stage18`; Stage 17 engine and shaders remain byte-for-byte untouched.
- Same GPU-native density evaluation, Dual Contouring, pure QEF, 2:1 balanced octree, fixed-point node ownership, local refinement/coarsening, Approach E transition topology, CellComplexRefine polish and independent CPU validator (max level raised to 14 only).
- All 24-word stats and 96-word cube diagnostics adapted for L5..L14; diagnostics now also report direct L12/L13 and L13/L14 contact-pair counts (`l12L13Pairs`, `l13L14Pairs`), validated against CPU tree traversal.
- L14 QEF sampling uses fractional sub-cell positions (`h = w / subdiv`) for density fields so width-1 L14 cells keep the same 2×2×2 face-grid QEF sampling as coarser levels. This only changes GPU sampling locations, not topology, ownership or an arbitrary post-process on vertices.
- `SetLocalRefinement(false, ...)` now actually disables density local refinement in the Stage 18 generator.

## L13/L14 transition design

- A L13 leaf adjacent (face, edge or corner) to a L14 leaf remains an untouched authoritative octal L13 node. `FineQuadMaskE` marks the fine faces on the L13 cell.
- The existing unified Approach E GPU topology path (`AssignOctants`, seam polygons, caps, `CellComplexRefine` polish) subdivides the transition cell into L14 octants and emits the seam/cap triangles against the neighboring L14 cell vertices.
- No secondary mesher, no CPU geometry, no Marching Cubes, no triangle welding/deletion.
- Stage 18 final samples report direct L13/L14 contact pairs (`l13L14Pairs` ~58,802–61,208 per adaptive sample) and zero topology errors. `l12-l13-no-l14` control has L13 present, L14 absent and no L13/L14 pairs.

## Validation results

### Fresh-process Stage 18 suite (`inv-l14-final-a`, `inv-l14-final-b`)

- Branch suite: 23/23 samples passed independent validation; 3/3 L14 density cases passed.
- Samples cover: adaptive L14 at angles 0/20/40/60; forward and reverse movement; 3 repeated-position updates; L12/L13 no-L14 control; lateral traversal across the L14 cubic-zone boundary at 0/4/8/12/16 m; L14 density low-frequency, multifrequency, high-amplitude.
- Levels present per adaptive sample: `L7,L8,L9,L10,L11,L12,L13,L14`; L14 vertex fraction 12.8–16.1 % (local adaptive, not globally uniform).
- Validation fields per sample: boundary edges 0, non-manifold edges 0, winding conflicts 0, flipped triangles 0, degenerate triangles 0, duplicate triangles 0, invalid vertex indices 0, missing ray samples 0, connected components 1, Euler characteristic 2.
- Direct repeated positions: 3/3 identical geometry and hierarchy hashes; leave/re-enter position hashes reproduce the original at angle 0.
- 2:1 balance: GPU neighbor stats and CPU tree validation agree (`balanced2to1=true`, CPU executed); no capacity overflow or silent fallback.
- L15 rejection: `unsupported Stage18 LOD level L15; supported L5..L14, L15 is out of scope`.
- Cell widths: L14=0.25 m, L13=0.5 m verified in-process.

### Cross-process determinism

- `inv-l14-final-a` (pid 23884) vs `inv-l14-final-b` (pid 7348), separate temp Unity projects/Libraries:
  - 23/23 sample `geometryHash` identical and 23/23 `hierarchySHA256` identical.
  - 3/3 density `geometryHash` identical and 3/3 `hierarchySHA256` identical.

### Stage 17 regressions (unchanged acceptance criteria)

| Suite | Result |
|---|---|
| Historical cubic (11 cases) | 11/11 passed; 11/11 geometry hashes match `cube-historical-cubic-10` |
| Route 03 refinement OFF (59 samples) | 59/59 passed; 59/59 geometry + hierarchy hashes match `inv-r03-off-final1` |
| Route 03 refinement ON (59 samples) | 59/59 passed; 59/59 geometry + hierarchy hashes match `inv-r03-on-final2` |
| Route 05 refinement OFF (59 samples) | 59/59 passed; 59/59 geometry + hierarchy hashes match `inv-r05-off-final1` |
| Route 05 refinement ON (59 samples) | 59/59 passed; 59/59 geometry + hierarchy hashes match `inv-r05-on-final1` |
| Uniform L5..L10 + L11..L13 capacity probes | L5..L10 validated; L11..L13 rejected `Capacity 153391616 exceeds 67108863 at stride 32` |
| Cube movement (71 samples) | 71/71 passed; 71/71 geometry hashes match `inv-move-final1` |
| Density sweep (65 cases) | Classified unchanged: RESOLVED 24, MARGINALLY_RESOLVED 7, UNDERSAMPLED 3, REJECTED 31; 34 validator-passed resolved/marginal cases, 11 GPU-rejected capacity/limit cases, 0 capacity overflows outside guaranteed guards |

### L14 density cases

- Low-frequency: λ/h=128, A/h=0.32; passed validator; local refinement active (8 candidates/8 cells).
- Multifrequency: λ/h=128/64/32, A/h=0.32/0.16/0.08; passed validator.
- High-amplitude: A/h=0.8 at λ/h=64; passed validator; local refinement active (91/121).
- Existing 65-case Stage17 density suite covers undersampling/rejection classification at L6/L8/L10 unchanged.

## GPU resources and timings

From `inv-l14-final-a` (same in `final-b`; `gpuTimestampsAvailable=false`):

- Budget per mesh/hierarchy: 5,368,709,120 bytes (5 GiB).
- Max total peak: 576,640,912 bytes (~550 MiB):
  - max mesh peak 372,020,368 bytes; max hierarchy peak 204,620,544 bytes.
- Node capacity high-water 1,820,352 / capacity 2,359,296; leaf high-water 1,592,872 / capacity 2,359,296; growths max 2.
- Max sample mesh: 56,478 vertices / 107,810 triangles (box sampled; density maximum 50,396 vertices / 96,200 triangles in final suite).
- Refinement capacity rejections 0; restore count 0; max refine candidates 91 / refined cells 121 in final suite.
- CPU dispatch-submission timings are recorded per sample (`treeDispatchMs`, `meshDispatchMs`) separately from allocation/readback sizes. GPU timestamps are not available; no GPU execution speedup is claimed.

## Visual inspection

Captured and inspected from `inv-l14-final-a` (shaded per-LOD color material and actual emitted triangle wireframe):

- `01/02-l14-closeup-*`: L14 surface close-up; continuous coverage, no holes.
- `03/04-l13-l14-transition-*`: L13/L14 boundary; wireframe shows continuous crack-free seam between coarser L13 and finer L14 triangles.
- `05/06-mixed-l12-l13-l14-*`: wide mixed L12/L13/L14 view; concentric cubic LOD zones, continuous triangulation.
- `07..12-l14-density-*`: low-frequency, multifrequency and high-amplitude L14 density noise; wireframes show resolved wavy/complex surfaces without visible holes or cracks.
- Note: the capture material is a flat per-LOD color fill plus wireframe (same diagnostic style as Stage17 captures), so visual checks cover coverage/cracks/topology, not PBR lighting.

## Known limitations

- L15 is not implemented and is explicitly rejected.
- GPU timestamps are unavailable; only CPU dispatch-submission timing, allocation sizes and readbacks are recorded.
- High-frequency L14 fields with slopes near the QEF resolution limit (exploratory λ/h≈4–8, A/h≥0.2) produced orientation-flip/sliver rejects near lattice-tangent planes and are classified as undersampled/out of scope for this stage; accepted L14 density cases use the Stage17 route-noise slope family (λ≥32h) or the unchanged 65-case sweep classification.
- Visual material is diagnostic flat LOD color (no PBR lighting). No production renderer changes.

## Decision

**ACCEPTED** — all Stage 18 acceptance criteria passed: Stage 17 baseline unchanged and reproducible; local adaptive L14 (0.25 m) generated through cubic-zone octree; L13/L14 transition topology independently validated; full Stage 17 regression hashes unchanged; movement/hysteresis stable; cross-process hashes match; no capacity overflow or silent fallback; shaded + actual wireframe inspections show no cracks/holes; production density and GPU architecture intact. Known limitations above are documented and do not affect the accepted criteria.
