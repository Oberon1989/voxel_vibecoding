# Approach E — GPU-native local mixed-LOD transition complex

Status: validated against the documented historical, adaptive-route, uniform, determinism, independent-validator and visual suites. This is regression and route evidence, not a mathematical proof for arbitrary octrees or density fields.

## Scope and preserved invariants

Approach E implements the validated `trans_R10.py` transition topology on the GPU in `Resources/ApproachE/Stage17SphereMeshE3E.compute`. It keeps the authoritative octree unchanged and produces genuinely mixed-LOD meshes in one surface.

- Pure QEF only; no smoothing, displacement, Marching Cubes, or arbitrary intermediate vertices.
- Production code and historical experiments are unchanged.
- The independent validator in `Stage17E3Validator.cs` is unchanged.
- `Stage17E3Generator.cs` and `Stage17PhaseE3Demo.cs` select and run the E path, record LOD histograms, transition signatures, capacities, and NearestActive counters.
- The E path supports local adaptive extraction through L13. Global uniform L11-L13 is rejected by the existing dynamic hierarchy capacity allocator; it is not silently truncated.

## GPU-compatible data representation

The shader uses only scalar fields, fixed-width vector types, bounded loops, bitmasks, and global scratch buffers. It avoids dynamically indexed local arrays and temporary indexed struct l-values that fxc could not unroll.

- Cell metadata `_Meta` packs the 24-bit fine-quadrant mask, transition flag, 8-bit active-octant mask, 3-bit reference octant, per-face representative nibbles, and octant vertex base.
- Octant QEF vertices use the same Pure QEF solver as cell vertices with `qefSubdiv=2`; octant vertices, cell vertices, keys, and owners live in the shared work buffers.
- Seam polygon vertices are staged in global `_PolyBuf` (`surfaceCapacity * 8` uints).
- Transition edges per transition cell are staged in `_TransEdges` and `_TransCounts` with stride 32.
- Cap sorting and cycle work uses global `_CapWork` plus 32-bit keep/used bitmasks.
- Seam DP uses generated scalar-register `Triangulate8`; cap DP uses scalar-field `Poly10` and generated `Triangulate10`.
- Read-only aliases (`_CellKeysRO`, `_SurfaceRO`, `_MetaRO`, `_VerticesRO`, etc.) separate read and write access so each computed kernel stays within the D3D11 UAV limit.
- Counter state slots: `0` vertices, `1` triangles, `2` error flags, `3` cells, `4` transition-cell base count, `5` active octants, `6` transition cells, `7` seam polygons, `8` seam triangles, `9` cap triangles, `10` index count, `11..15` NearestActive counters.

## Pipeline

All dispatches are synchronous in the CPU submission order; dependent stages are separated by compute dispatches and GPU readback/counters. The common extraction prefix first finds locally expanded surface cells (L5 through the current max surface LOD, up to L13) and builds cell keys and QEF vertices.

1. **PrepareMeta** — resets E counters and state slots, including fallback counters.
2. **BuildMetaCount** — classifies each surface cell: `FineQuadMaskE` checks the 6 faces × 4 quadrants against finer neighbours on the 4× lattice; `HasQefSamples` tests the 8 octants; computes the reference octant from the cell QEF vertex (or nearest active octant); counts active octants.
3. **ScanOctants** — prefix-scans octant counts; rejects capacity overflow with explicit `Error(32)`.
4. **AssignOctants** — writes octant QEF vertices, keys, and owners; computes `FaceCandidate` octant masks using 24-step double-precision edge-root bisection; selects coarse-face representatives.
5. **MarkTrans / ScanTrans / AssignTrans** — marks transition cells (`fineMask != 0`), prefix-scans them, and assigns transition indices.
6. **ClearTrans / CollectTransitions** — clears transition edge lists, then for each transition cell enumerates primal edges on its faces, checks owner/span competition, builds seam polygons, skips duplicate polygons, and records transition edges between consecutive vertices with the same transition-cell owner when at least one endpoint is an octant vertex.
7. **CountSeam / ScanSeam / EmitSeam** — counts seam triangles per cell, prefix-scans seam indices, and emits seam triangles with `Triangulate8`; overflow checks protect `_IndexCapacity` and `_TransCapacity`.
8. **CountCaps / ScanCapGroups / EmitCaps** — copies and lexicographically sorts transition edges per cell in `_CapWork`, cancels opposite edge pairs, traverses deterministic cap cycles, rejects >10-vertex/duplicate cycles, counts cap triangles, prefix-scans them, and emits cap triangles with `Triangulate10` after all seam triangles.
9. **FinishE** — sets final vertex count `cells + activeOctants`, triangle count `seamTriangles + capTriangles`, index count `3 * triangles` when no error flag is set, and writes indirect draw arguments.

## Coarse/fine transition representation

### Fine detection and octant activation

`FineQuadMaskE(lo, lv)` probes the 6 cell faces on the 4× lattice. A face quadrant is fine when its neighbour cell exists and has strictly smaller width (`Width(nb.w) < w`), i.e. a higher extraction level. The 24-bit mask drives transition-cell classification and face-fine tests in `FaceOctant`.

For a transition cell with width `w > 1` and `lv < 13`, each of its 8 octants is active when `HasQefSamples` finds surface samples on the octant lattice. Active masks and counts match the Python prototype on the checked historical and route raw meshes.

### Octant QEF representatives

Octant vertices are created by `ComputeQef(olo, lv+1, v)` using the existing Pure QEF plane samples, mass regularization, box clamp, and projected-gradient iterations. They are emitted into the same vertex buffer after the cell vertices. Every active octant has a stable key `(x, y, z, lv+1)` and owner cell.

### Coarse-face representative selection

For each non-fine face of a transition cell, `FaceCandidate` collects candidate octants from surface crossings on the face boundary using 24-step bisection. The edge root is compared against the octant midpoint in double precision to match `trans_R10` at exact lattice ties. The face representative is chosen deterministically:

1. Prefer the cell reference octant when it is a candidate.
2. Otherwise prefer the candidate shared by the most other candidate faces.
3. Break ties by Hamming distance to the reference octant, then by lowest octant index.

The stored representative is an octant index `0..7`; `8` means coarse cell vertex, `9` means the face is fine. `FaceOctant` computes bits for the primal-edge coordinate on the transition cell and maps those bits to the selected representative. When an inactive octant is requested, the defensive `NearestActive` fallback chooses the active octant with least Hamming distance; it is instrumented and was never invoked in the final historical, route, or uniform runs.

## Seam polygon construction

For each transition cell, the shader visits the 4 primal edge lines on each of its 6 faces (3 axes × 2 × 2 face lines), splitting the span when an incident cell is finer. A span is accepted only when the owner cell has the smallest incident width (ties by cell index), matching the prototype ownership rule.

`BuildSeamPoly` collects the 4 incident quadrant representatives in counter-clockwise quadrant order using `FaceOctant` for the two perpendicular planes, performs cyclic deduplication, and orients the polygon by the inside/outside state of the primal edge. Polygons with fewer than 3 vertices are skipped. Duplicate polygons are rejected by `IsDupPoly8`. `CollectTransitions` records transition edges only when consecutive polygon vertices share the same transition-cell owner and at least one vertex is an octant vertex; these are the edges closed by caps inside the transition cell.

## Opposite transition-edge cancellation

For each transition cell, `SortAndKeepCount` copies its recorded transition edges into `_CapWork`, sorts them lexicographically, and scans pairs. When `(a,b)` and `(b,a)` are both present, the pair is removed from the keep bitmask. The remaining oriented edges are the cap boundary. Counts above 32 edges or index writes beyond `_IndexCapacity` set explicit error flags; they are never silently truncated.

## Cap polygon construction

`TraverseCapsCount` and `TraverseCapsEmit` start from the first unused kept edge at the lowest edge index. From the current edge end, they choose the next unused kept edge with that start, breaking ties by the lowest edge target and then the lowest edge index. A cycle closes when the start vertex repeats. Cycles longer than 10 vertices, duplicate vertices, or open chains set explicit error flags. Each valid cycle is triangulated by scalar DP `Triangulate10`, which maximizes the minimum outward orientation score. Cap triangles are emitted after all seam triangles at index offset derived from `_State[8]`.

## Deterministic ownership and emission

- Totals and offsets use deterministic prefix scans (`_Counts`, `_Groups`) over surface cells, octants, seam cells, and transition cells.
- Cell and octant vertex IDs are assigned by cell index and octant bit order; transition indices are assigned by transition-cell scan order.
- Seam polygon order is cell order, then axis/face-line/span order; edge lists are sorted before cancellation.
- Cap cycle starts and tie breaks use indices, not atomics or unordered hashing.
- Emission order is seams first, then caps; `FinishE` publishes final counts and indirect arguments only when the error state is zero.
- Atomic operations are used only for deterministic append/count accumulation where array positions are irrelevant to topology (transition edge slots, counters).

## Pure QEF status

All cell and octant vertices are produced by the existing Pure QEF solver. No smoothing, displacement, or geometric post-processing is applied. The diagnostic smoothing path is rejected for Approach E. QEF diagnostics are disabled in the recorded evidence runs (`-NoQefDiagnostics`, `Pure`).

## D3D11 resource-binding constraints

The final shader was compiled with `D3DCompiler_47` (`cs_5_0`) and reflected with `D3DReflect`. The full 35-kernel register-slot table is in `resource-bindings.json`; source-level counts and reflection-derived counts are both recorded there. `CountSeam` differs because the source call-graph scan sees 6 UAV / 6 SRV, while the compiled reflection reports 4 UAV (`u0..u3`) and 5 SRV (`t0..t4`) because the compiler removes unused paths. All other E kernels agree between source and reflection.

Reflection-derived Approach E bindings:

| Kernel | UAV slots / resources | SRV slots | CB slots |
|---|---|---|---:|
| PrepareMeta | `u0` `_State` | none | none |
| BuildMetaCount | `u0` `_Groups`, `u1` `_Counts`, `u2` `_State`, `u3` `_Meta` | `t0..t3` | `b0` `$Globals` |
| ScanOctants | `u0` `_Counts`, `u1` `_State` | `t0` | `b0` `$Globals` |
| AssignOctants | `u0..u4`: `_State`, `_Vertices`, `_VertexKeys`, `_Meta`, `_VertexOwner` | `t0..t2` | `b0` `$Globals` |
| MarkTrans | `u0` `_Groups`, `u1` `_Counts`, `u2` `_State` | `t0` | `b0` `$Globals` |
| ScanTrans | `u0` `_Counts`, `u1` `_State` | `t0` | `b0` `$Globals` |
| AssignTrans | `u0` `_State`, `u1` `_Meta`, `u2` `_TransCells` | `t0` | `b0` `$Globals` |
| ClearTrans | `u0` `_State`, `u1` `_TransCounts` | none | `b0` `$Globals` |
| CollectTransitions | `u0..u3`: `_State`, `_TransCounts`, `_TransEdges`, `_PolyBuf` | `t0..t5` | `b0` `$Globals` |
| CountSeam | `u0..u3`: `_Groups`, `_Counts`, `_State`, `_PolyBuf` | `t0..t4` | `b0` `$Globals` |
| ScanSeam | `u0` `_Counts`, `u1` `_State` | `t0` | `b0` `$Globals` |
| EmitSeam | `u0` `_State`, `u1` `_Indices`, `u2` `_PolyBuf` | `t0..t6` | `b0` `$Globals` |
| CountCaps | `u0` `_Groups`, `u1` `_State`, `u2` `_CapCounts`, `u3` `_CapWork` | `t0..t1` | `b0` `$Globals` |
| ScanCapGroups | `u0` `_State`, `u1` `_CapCounts` | `t0` | `b0` `$Globals` |
| EmitCaps | `u0` `_State`, `u1` `_Indices` | `t0..t3` | `b0` `$Globals` |
| FinishE | `u0` `_State`, `u1` `_Args` | none | none |

- Reflection maximum over all 35 kernels: **7 UAVs**.
- Source-level maximum over all 35 kernels: **7 UAVs**.
- No kernel exceeds the D3D11 8-UAV limit. Reflection maximum for E kernels is 5 UAVs (`AssignOctants`); source-level maximum is 6 (`CountSeam`, reduced to 4 by reflection). The all-kernel maximum is 7 UAVs.
- Read-only resources are separate SRV declarations, and no resource is bound simultaneously as SRV and UAV in the E path.

## NearestActive fallback instrumentation

The fallback is retained defensively for inactive octant references. GPU counters in `_State[11..15]` record actual fallback invocations (requested octant inactive and active mask nonempty), the reason (`11` total, `12` internal plane, `13` fine face, `14` face representative), and unresolved references with an empty active mask (`15`). Counters are reset by `PrepareMeta` and recorded in every sample and uniform probe.

Observed result on final code:

- Historical `e3-E-hist-25`: all five counters zero for all 11 samples.
- Route `e3-E-route-04`: all five counters zero for all 59 samples.
- Uniform `e3-E-uniform-02`: all five counters zero for all 9 probes.
- Across 79 final-code samples: **0 legitimate fallback invocations, 0 reason-specific fallbacks, 0 unresolved inactive references**. No active-octant reference relied on the fallback in the recorded suites.

## Exact validation results

### Historical suite

Final-code run `e3-E-hist-25` (PID 18868, exit 0): **11/11 passed**. All validator counters zero; components 1; Euler 2.

| Step | Test | V | T | Levels | Transition triangles | Geometry hash prefix |
|---:|---|---:|---:|---|---:|---|
| 0 | uniform-L5 | 272 | 540 | L5 | 0 | `cbd9c0ba5560` |
| 1 | uniform-L6 | 1160 | 2316 | L6 | 0 | `396744f4b077` |
| 2 | A-far | 272 | 540 | L5 | 0 | `cbd9c0ba5560` |
| 3 | A-far | 1160 | 2316 | L6 | 0 | `396744f4b077` |
| 4 | A-far | 4198 | 8184 | L6,L7 | 143 | `5f3cb567cbbb` |
| 5 | A-far | 4616 | 9228 | L7 | 0 | `dcfd4dcb4005` |
| 6 | B-approach | 8560 | 16542 | L7,L8 | 339 | `19918b58359e` |
| 7 | B-approach | 13240 | 25994 | L7,L8 | 385 | `c5cdb465aa15` |
| 8 | B-approach | 25276 | 49816 | L7,L8,L9 | 532 | `c70d7d667534` |
| 9 | B-approach | 51776 | 102388 | L8,L9,L10 | 1533 | `504210f33639` |
| 10 | B-approach | 61348 | 121396 | L8,L9,L10 | 1629 | `14557e88baf2` |

### Full adaptive route

Final-code run `e3-E-route-04` (PID 25296, exit 0): **59/59 passed**, zero rejection records, all validator counters zero, components 1, Euler 2. Largest sample: V=213050, T=420016. Distinct output levels reach 6; close samples use `L8,L9,L10,L11,L12,L13`, with transition triangles up to 6202. Earlier failures at steps 24, 25, 31, 33, 34 all pass; step 24 produces V=192636, T=379542.

### Uniform LOD

Run `e3-E-uniform-02` (PID 24108, exit 0):

- L5: V=272, T=540, PASS
- L6: V=1160, T=2316, PASS
- L7: V=4616, T=9228, PASS
- L8: V=18416, T=36828, PASS
- L9: V=73688, T=147372, PASS
- L10: V=294296, T=588588, PASS
- L11, L12, L13: `UNSUPPORTED_CAPACITY_REJECTED` with `Capacity 153391616 exceeds 67108863 at stride 32`; no partial geometry emitted.

### Determinism

- Historical: four fresh processes (`e3-E-hist-22..25`, PIDs 18412, 16712, 23152, 18868); all 11 geometry hashes and full deterministic signatures equal.
- Route: three fresh processes (`e3-E-route-02..04`, PIDs 16420, 16832, 25296); all 59 geometry hashes and full deterministic signatures equal.
- Uniform: two fresh processes (`e3-E-uniform-01..02`, PIDs 25140, 24108); L5-L10 geometry hashes equal.

### Independent validator counters

Across all 79 final-code validated samples: zero flipped triangles, boundary edges, unexplained internal boundary edges, non-manifold edges, winding conflicts, degenerate/zero-area triangles, duplicate triangles, invalid vertex/triangle indices or positions, unsupported configurations, missing rays, cracks, and multiple ray hits. All validated meshes have 1 connected component and Euler characteristic 2.

## LOD and capacity measurements

- Historical mixed steps: step 4 uses L6,L7; steps 6–7 use L7,L8; steps 8–10 use two or three levels up to L10.
- Route uses up to 6 distinct output levels; active level sets range from `L6`/`L7` through `L8..L13`.
- Route maximum node high-water: 17,467,936; node capacity 19,791,872.
- Route maximum leaf high-water: 15,284,508; leaf capacity 18,022,400.
- Total route growth events: 26.
- Maximum mesh allocation / peak: 480,792,688 bytes; budget 5,368,709,120 bytes.
- Surface capacity 1,048,576; index capacity 16,777,216; active/transition/cap scratch capacities use `_TransCapacity=65536` and `_EdgeStride=32` with explicit overflow flags.

## Visual validation

All 13 screenshots from route-02 were inspected as downscaled copies (`Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/e3-E-route-02/*.png`): entire planet, medium-distance surface, close-up shaded wireframe, L13 fine mesh, L13/L12 and L12/L11 transitions, mixed-LOD boundary, camera approach, camera crossing, and registered refinement/coarsening pairs. The shaded rendering and actual emitted triangle wireframe are coherent, the surface is closed and continuous, LOD bands are visible, and no cracks, holes, or broken transition caps are visible.

Route-04 has sample-for-sample identical geometry hashes to route-02, so the inspected geometry matches the final route output; final route-04 screenshots are also preserved in `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/e3-E-route-04/`.

## Known limitations

- Uniform L11-L13 cannot be allocated by the existing dynamic hierarchy capacity limit; only local adaptive extraction to L13 is supported and validated.
- `NearestActive` is retained as a defensive fallback and was not invoked in the recorded suites; it is not a proof that arbitrary future octree configurations cannot reference an inactive octant.
- Vertex positions are float32 QEF; seam/cap DP diagonal choices can differ from double-precision Python on near-ties even when representative/cell/seam/cap counts and validated topological invariants match.
- The validator checks closed topology, orientation, indices, cracks, components, Euler characteristic, and radial direction on the documented sphere suites; it is not a formal proof for arbitrary octrees or density fields.
- GPU timestamps are reported unavailable by the harness; capacity and dispatch checks rely on counters, readback, and reflection.

## Evidence paths

- Machine-readable final evidence: `Assets/VoxelPlanetStage17/PhaseE3/Approaches/E/final-evidence.json`
- Reflection/source resource table: `Assets/VoxelPlanetStage17/PhaseE3/Approaches/E/resource-bindings.json`
- Final historical run: `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/e3-E-hist-25`
- Final route run: `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/e3-E-route-04`
- Final uniform run: `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/e3-E-uniform-02`
- Determinism runs: `e3-E-hist-22..25`, `e3-E-route-02..04`, `e3-E-uniform-01..02` under `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/`
## 14. Final coarse/fine transition topology resolution (route-03/route-05)

Status: **ACCEPTED against the documented L5-L13 suites**; L14/L15 remain unsupported. Base accepted commit: `c44df4b` on `feature/stage17-local-mixed-lod`.

### 14.1 Root causes

1. **Coincident/folded seam polygon near a coarse/fine transition.** At route-03 step 32, a shared four-vertex seam chain `G-C-B-A` produced duplicate/inward/non-manifold seam triangles. Coarse face representatives selected high-z octants on a low-z primal edge, so polygon2 had no all-outward triangulation and folded against the seam.
2. **Ambiguous checkerboard primal face plus folded multi-octant seam polygons.** With refinement off, route-03 failures combined primal faces whose four boundary edges all cross (checkerboard ambiguity) with folded multi-octant transition seam polygons around complex coarse cells.

### 14.2 Shared cause

Both defects occur when a coarse transition cell is too complex for the single-level octant/seam transition complex: folded or coincident seam polygons and ambiguous primal faces cannot be consistently oriented by the existing triangulation alone. The fix therefore increases local resolution of the coarse host cell, not the seam triangulator heuristics.

### 14.3 Evidence

- Python replay of the step-32 work state reproduced the GPU seam count exactly (`81175`) and the cap count exactly (`1885`), confirming the folded seam mechanism rather than a validator artifact.
- Previous cubic route-03 baseline: 55/59 refine-on (failures at steps 32-35) and 53/59 refine-off. Previous route-05 was 59/59.
- Work-state dumps (`STAGE17_PHASE_E3_DUMP_TRANS`) and independent cell/seam analysis are preserved under the PhaseE3 evidence directory.

### 14.4 Correction

- Use the existing GPU `CellComplexRefine` complexity detector and the existing GPU refinement/coarsening + 2:1 balance pipeline as a topology-driven local subdivision pass for Approach E noisy fields.
- Bounded default: **5 passes in route mode** (3 passes for density/uniform/historical/cube modes to preserve accepted density behavior); activate topology polishing for Approach E noise even when `STAGE17_PHASE_E3_REFINE=0`.
- The compute shader `Stage17SphereMeshE3E.compute` is unchanged from `c44df4b`; all geometry/topology/QEF/polygon/index/LOD work remains GPU-native. No Marching Cubes, CPU production mesh, smoothing, arbitrary vertex movement, triangle deletion, validator weakening, global smooth fallback, or capacity increase was added.
- Diagnostics added: work-state dump in the failure branch (`STAGE17_PHASE_E3_DUMP_TRANS`) and env-gated transition screenshots (`STAGE17_PHASE_E3_TRANSITION_SHOTS=1`); neither changes default production geometry.

### 14.5 Topological validity

Final route-03 and route-05 runs: **59/59 each, refine OFF and ON**, independent validator `Stage17E3Validator` unchanged; boundary edges 0, non-manifold edges 0, winding conflicts 0, flipped triangles 0, degenerate 0, duplicate 0, invalid indices 0, components 1, Euler 2 on every sample; `NearestActive` fallback total 0.

### 14.6 Files changed

- `Assets/VoxelPlanetStage17/PhaseE3/Stage17E3Generator.cs`: topology refinement policy for Approach E noise (`_RefineMode` / `refEligible`), bounded pass handling, diagnostic work-state dump.
- `Assets/VoxelPlanetStage17/PhaseE3/Stage17PhaseE3Demo.cs`: route default refine passes 5 (others 3), diagnostic dump hook, env-gated transition shot capture.
- `Assets/VoxelPlanetStage17/PhaseE3/Approaches/E/DensityExperiment/cube-lod-summary.json` and this section: final evidence/report.
- Shader and validator are unchanged from `c44df4b`.

### 14.7 Regression

- Historical cubic: **11/11 passed**, all 11 hashes/counts exactly equal to `cube-historical-cubic-10`.
- Uniform: L5-L10 **VALIDATED**; L11-L13 remain explicitly capacity-rejected (`Capacity 153391616 exceeds 67108863 at stride 32`), not silently truncated.
- Density: **65 classified cases**; all 64 previously recorded cases have identical geometry hashes and classification; the additional `sweep-L10-r1p5-a0p5` is recorded as `REJECTED` (previously GPU-rejected without a result row). Counts: RESOLVED 24, MARGINALLY_RESOLVED 7, UNDERSAMPLED 3, REJECTED 31.
- Movement: **71/71 passed**, 0 errors, all 71 geometry and hierarchy hashes equal to `cube-move-03`, cubic policy.

### 14.8 Route comparisons

- Route-03 cubic refine OFF (`inv-r03-off-final1`) and refine ON (`inv-r03-on-final2` and final-code repeat `inv-r03-det-final1/2`): **59/59 each**, all geometry, vertex/triangle counts and hierarchy hashes identical between modes. Geometry hash at step 31 `fbf053ee1f05…`, step 32 `1e2f7bfff2d0…`, step 33 `8400027c586f…`, step 34 `8eecfe09cf6c…`, step 35 `e1ba1cb43bd9…`.
- Route-05 field: cubic refine OFF (`inv-r05-off-final1`) **59/59**, ON (`inv-r05-on-final1`) **59/59**, identical geometry, max 43,952 vertices / 83,982 triangles.
- Note: because topology polish is intentionally active in both refine modes, OFF/ON equality is expected and is not an independent test of the refinement toggle.

### 14.9 Movement

Cubic movement suite `inv-move-final1`: 71/71 mesh validations passed, 0 errors; exact equality with accepted `cube-move-03`; max 40,766 vertices / 78,188 triangles; memory/capacity within budget.

### 14.10 Density

`inv-dens-final2` exit 0, all 65 cases classified; existing 64 geometry hashes unchanged from `cube-density-sweep-01`, classification counts preserved, one formerly unrecorded GPU-rejected case now has explicit `REJECTED` result. High-frequency L10 cases remain rejected as before; no density acceptance was weakened.

### 14.11 Determinism

Fresh processes on final code: `inv-r03-visual1` (PID 23904), `inv-r03-visual2` (PID 25096), `inv-r03-det-final1` (PID 27000), `inv-r03-det-final2` (PID 23508); plus earlier `inv-r03-on-final2` (PID reported in evidence) — all 59 geometry hashes, vertex/triangle counts and hierarchy hashes per step identical; standard runs (`on-final2`, `det-final1`, `det-final2`) also identical in all non-timing diagnostic counters. (Extra screenshot captures can add a small diagnostic refine-counter delta at step 32; geometry/hierarchy hashes remain identical.)

### 14.12 Capacity and memory

- Route-03 max: 45,045 vertices / 85,652 triangles; surface capacity 1,048,576 (**1,003,531 vertex headroom**), index capacity 16,777,216 (**16,520,260 index headroom**); mesh peak 365,716,624 B, hierarchy peak 138,510,976 B, total peak 504,227,600 B vs budget 5,368,709,120 B (headroom ~4.86 GB); 0 refine-capacity rejections, 0 restores, max 41 balance splits.
- Route-05 max: 43,952 vertices / 83,982 triangles; same capacities; 0 refine-capacity rejections; budget respected.
- Historical cubic max: 11,284 vertices / 21,600 triangles; movement max 40,766 / 78,188; all within capacity/budget.
- GPU timestamps are unavailable; no GPU speedup is claimed.

### 14.13 Visual validation

Captured `inv-r03-visual2` shots 14-25 (shaded and actual emitted triangle wireframe `shaded+wire`) at former failures and neighbors: step 31 D-surface 60°, steps 32-35 F-roots 75°/90°/105°/120°, step 36 G-retreat 120°; plus standard shots 03 close-up and 07 mixed-LOD boundary. Inspected downscaled copies of all 14 images: closed continuous surface, visible mixed-LOD facets, no cracks, holes or open boundaries in shaded or wireframe views. Step 33 shows a localized sharp star-like facet cluster on the noisy density boundary; it is finite, closed and passes all independent validation counters (boundary 0, non-manifold 0, flips 0, Euler 2). Step 36 full-planet neighbor view is closed. This is a visual inspection of rendered output, not a new numeric proof.

### 14.14 Limitations

- Topology polish runs for Approach E noise even when `STAGE17_PHASE_E3_REFINE=0`; route OFF/ON outputs are identical by design. Route mode defaults to 5 passes; other modes default to 3 passes to preserve density/uniform behavior.
- A complex cell already at L13 cannot be subdivided further; L14/L15 remain outside the current dyadic lattice and unsupported.
- Step-33 sharp facet cluster is noise-field geometry, not smoothed; smoothing is forbidden.
- Density L10 high-frequency cases still reject where field resolution/accuracy criteria fail, as before.
- GPU timestamps unavailable; validator is not a universal proof; hysteresis forward/reverse inside exit band can differ; cubic is selectable via `STAGE17_PHASE_E3_SPATIAL_POLICY=cubic`, radial remains historical control.

### 14.15 Decision

- LOD-management architecture (cubic-zone GPU-native octree LOD): **ACCEPTED**.
- Coarse/fine transition topology on documented route-03/route-05/historical/uniform/density/movement/visual/determinism/capacity suites: **ACCEPTED** (L5-L13).
- Overall against documented acceptance criteria with the listed limitations: **ACCEPTED**; L14/L15 remain unsupported and are explicitly not claimed.

Evidence runs under `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/`: `inv-r03-off-final1`, `inv-r03-on-final2`, `inv-r03-det-final1`, `inv-r03-det-final2`, `inv-r03-visual1`, `inv-r03-visual2`, `inv-r05-off-final1`, `inv-r05-on-final1`, `inv-hist-cubic-final`, `inv-unif-final2`, `inv-dens-final2`, `inv-move-final1`.
