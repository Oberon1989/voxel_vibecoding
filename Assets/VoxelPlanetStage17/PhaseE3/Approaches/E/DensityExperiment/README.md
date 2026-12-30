# Stage17 PhaseE3 Approach E - Deterministic Density-Field Resolution Experiment

Branch: `feature/stage17-local-mixed-lod`
Base commit: `91ac27987c8076ec4bea4bcf74bf2be4ef923156`

This experiment adds one deterministic procedural density field to Approach E and measures the actual resolution limits of the existing GPU-native Dual Contouring pipeline. Production geometry remains GPU-native. CPU code is diagnostic only.

**Document status:** Sections 1-10 are the baseline resolution experiment. Section 11 records the follow-up local-refinement investigation, cell diagnostics, hypothesis root-cause matrix, representation comparison, GPU capacity audit and final regression results. Where Section 1-10 text says no local refinement was implemented, that statement applies to the baseline experiment only; the current prototype enables the local refinement kernel by default for density-field density/route modes (`STAGE17_PHASE_E3_REFINE=0` restores baseline).

## 1. Existing density field, units, and sampling

- Sphere evaluation in `Stage17SphereMeshE3E.compute` before this experiment: `Inside(p)` / `InsideF(p)` test `dot(d, d) < 1000000` with `d = p - 1024`, and QEF / bisection code derives the normal from the centered vector.
- Lattice coordinates: centered lattice `c = p - 1024`; 1 lattice unit = 0.5 world unit; world domain is `[-512, 512]`.
- Derived resolution formulas:
  - `Width(l) = 1 << (13 - l)` in lattice units (leaf cell width).
  - World cell size `h(l) = Width(l) * 0.5`.
  - QEF `subdiv = 2`: sample-line spacing is `max(1, Width(l) / 2) * 0.5` world units (half a cell for `Width >= 2`; one lattice at L13).
- Where density is sampled:
  - `SurfaceBox` / `SurfaceBoxKey`: interval bound over a leaf box.
  - `ClassifyCells`: `SurfaceBoxKey && HasQefSamples` in noise mode.
  - `HasQefSamples`: checks density crossing on the axis-aligned QEF sample lines on cell faces (not only cell corners).
  - `AddPlane` / `AddPlaneValue`: 24/20-step density bisection with analytic gradient normal in noise mode.
  - `FaceCandidate`: density bisection in noise mode.
  - `InsertHash`: skips cells without QEF samples in noise mode.
- Existing implementation has no filtering or anti-aliasing. The new interval bound is conservative culling only; it does not smooth or filter the field.

### Resolution model (world units)

| LOD | lattice width | `h` | QEF sample spacing | Nyquist `2h` | practical `4h` | max tested freq (λ=1.5h) | max tested A |
|---|---|---|---|---|---|---|---|
| 5 | 256 | 128 | 64 | 256 | 512 | 0.005208 | 64 |
| 6 | 128 | 64 | 32 | 128 | 256 | 0.010417 | 32 |
| 7 | 64 | 32 | 16 | 64 | 128 | 0.020833 | 16 |
| 8 | 32 | 16 | 8 | 32 | 64 | 0.041667 | 8 |
| 9 | 16 | 8 | 4 | 16 | 32 | 0.083333 | 4 |
| 10 | 8 | 4 | 2 | 8 | 16 | 0.166667 | 2 |
| 11 | 4 | 2 | 1 | 4 | 8 | 0.333333 | 1 |
| 12 | 2 | 1 | 0.5 | 2 | 4 | 0.666667 | 0.5 |
| 13 | 1 | 0.5 | 0.5 | 1 | 2 | 1.333333 | 0.25 |

The sweep tested uniform LODs 6, 8, and 10 at `lambda/h = 8, 6, 4, 3, 2, 1.5` and `A/h = 0.05, 0.2, 0.5`, plus field modes A-I. The full model is also in `resolution-model.json`.

## 2. Authoritative procedure field

```
D_w(pw) = length(pw) - 500 - sum_i A_i * sin(dot(k_i, pw) + phase_i)
inside when D_w < 0
wavelength_i = 2*PI / length(k_i)
pw = (lattice - 1024) * 0.5
```

- A single continuous function is evaluated at all LODs. There is no separate per-LOD field.
- `_FieldMode == 0` preserves the original sphere arithmetic branch; baseline hashes match.
- Sweep field: one component, direction normalized from `(1, 0.6180339, -0.4142136)`, phase `0.37`.
- Baseline experiment: no filtering, anti-aliasing, or local refinement policy was implemented; baseline failures are reported as failures. Section 11 records the follow-up local refinement prototype and its results.
- Modes A-I at L8: A smooth sphere; B λ128 A1.6; C λ64 A1.6; D λ24 A0.8; E λ128/64/24 A1.6 each; F λ128/64/24 A3.2/1.12/0.32; G λ32 A1.6; H λ48 A1.6; I λ24 A1.6.

## 3. Accuracy and topology validation

- Production geometry: GPU-native Approach E only.
- Topology: unchanged independent `Stage17E3Validator.cs` on emitted vertices/indices; no validator edits.
- Accuracy: CPU diagnostic `Stage17E3DensityMetrics.cs` uses dense double-precision bisection of the analytical field along each emitted vertex/centroid direction, plus analytic gradient normals. It does not generate or repair production geometry.
- Accuracy tolerance used for classification: max radial error <= `0.25h`, RMS radial error <= `0.125h`, mean normal error <= 15 deg, max normal error <= 45 deg, no missed/multiple ray samples. All measured values are in `summary.json`; PASS of topology alone is never classified as RESOLVED.

## 4. Sweep results (`e3-E-dens-sweep-03`, 65 configurations)

Total classifications: **18 RESOLVED, 5 MARGINALLY_RESOLVED, 2 UNDERSAMPLED, 40 REJECTED**.

| LOD | RESOLVED | MARGINAL | UNDERSAMPLED | REJECTED |
|---|---|---|---|---|
| L6 | 6 (mode A + r8/r6/r4 a0.05, r6/r4 a0.2) | 2 (r3/r2 a0.05) | 1 (r1.5 a0.05) | 10 |
| L8 | 9 (mode A/B/C + r8 a0.05/0.2/0.5, r6 a0.05/0.2, r4 a0.05) | 3 (r3/r2 a0.05, mode H) | 1 (mode F) | 14 |
| L10 | 3 (mode A, r8 a0.2, r6 a0.05) | 0 | 0 | 16 |

L8 classification matrix (rows `lambda/h`, columns `A/h = 0.05, 0.2, 0.5`):

| lambda/h | 0.05 | 0.2 | 0.5 |
|---|---|---|---|
| 8 | RESOLVED | RESOLVED | RESOLVED |
| 6 | RESOLVED | RESOLVED | REJECTED |
| 4 | RESOLVED | REJECTED | REJECTED |
| 3 | MARGINAL | REJECTED | REJECTED |
| 2 | MARGINAL | REJECTED | REJECTED |
| 1.5 | REJECTED | REJECTED | REJECTED |

Key measurements:
- L8 r8 a0.2: max 0.340 world (`0.021h`), RMS 0.097, mean normal 0.44 deg, topology pass. r8 a0.5: max 0.675 (`0.042h`), RMS 0.182, pass.
- L8 r4 a0.05: max 0.282 (`0.018h`), pass. r4 a0.2: 1 non-manifold edge, 2 flipped triangles -> REJECTED despite max 0.800.
- L8 r3 a0.05: max 0.351 (`0.022h`), pass but in 2h..4h -> MARGINAL. r2 a0.05: max 0.425, mean normal 2.5 deg -> MARGINAL.
- L8 r1.5 a0.05: topology passes but below Nyquist -> UNDERSAMPLED (not counted as reconstruction success). Larger amplitudes fail topology.
- L6 has 10 GPU REJECTED cases with error `flags=0x4`. All 10 rejected L6 cases have possible world-domain overflow (`500 + sum|A|` = 512.8 or 532 > 512 world): e.g. r8 a0.2 (sum 12.8), r3/r2/r1.5 a0.2 and all a0.5. Not every case with the same sum fails: r6 a0.2 and r4 a0.2 (sum 12.8) pass, because no required boundary cell is missing in their actual surface placement.
- L10 has many small-amplitude topology failures even at `lambda/h >= 4` (non-manifold edges / flipped triangles, tangent-plane grid alignment). L10 r4 a0.05 fails with only 2 non-manifold edges and 3 flipped triangles (max error 0.053). L10 r8 a0.05 fails with 1 missed ray sample. L10 passes cleanly only for mode A, r8 a0.2, and r6 a0.05.
- Mode F (different amplitudes, min ratio 1.5) passes topology/accuracy tolerance but contains a component below Nyquist -> UNDERSAMPLED. Modes D/G/I/E are REJECTED; mode H is MARGINAL.

Classification policy:
- Validator or GPU failure -> REJECTED.
- ratio < 2 -> UNDERSAMPLED.
- 2 <= ratio < 4 and strict accuracy -> MARGINALLY_RESOLVED; else REJECTED or UNDERSAMPLED.
- ratio >= 4 and strict accuracy -> RESOLVED; otherwise MARGINAL/REJECTED.
- `REQUIRES_LOCAL_REFINEMENT` was not emitted: configurations that need finer cells and have material amplitude also failed independent topology validation, which triggers REJECTED.
- `FILTERED` was not emitted: no filter was implemented.

## 5. Mixed-LOD route results

Same continuous field evaluated on both sides of every transition; route zone policy unchanged.

| Run | Field (lambda world / A world) | Pass / 59 | Classification | Notes |
|---|---|---|---|---|
| `e3-E-dens-route-01` | 16/6/2, A 0.8/0.25/0.08 | 17 | REJECTED | severe multi-frequency; 42 failures |
| `e3-E-dens-route-02` | 8/3/1.25, A 0.12/0.05/0.02 | 32 | REJECTED | near-reference multi-frequency; 27 failures |
| `e3-E-dens-route-03` | 80/25/8, A 0.8/0.35/0.12 | 49 | REJECTED | 10 failures: small non-manifold/flipped defects; transition close-up step 20 failed |
| `e3-E-dens-route-04` | 80/25/8, A 0.5/0.2/0.06 | 51 | REJECTED | 8 localized failures (steps 2, 29-35) |
| `e3-E-dens-route-05` | 80/25/8, A 0.15/0.05/0.015 | 59 | MARGINALLY_RESOLVED | all topology checks pass; max local error 0.033h at L6; max transition error 0.606 world |
| `e3-E-dens-route-06` | repeat of route-05 | 59 | MARGINALLY_RESOLVED | determinism repeat and screenshot set |

- The multi-frequency fields with larger amplitudes still produce localized non-manifold edges and flipped triangles at mixed-LOD boundaries. Only very small amplitudes passed all 59 route points.
- Route-05/06 are MARGINAL, not RESOLVED, because λ8 is below Nyquist in coarse LOD bands even though absolute/local errors pass.
- `density-route-metrics.jsonl` records accuracy with an L13-reference tolerance; mixed-LOD comparison uses `perLevelMaxRadialError / h[level]` instead.

## 6. Determinism

Fresh background Unity batchmode processes in isolated temp projects/Libraries:
- Sweep `e3-E-dens-sweep-02` vs `-03` (final code): 0 differences across 65 cases (geometry hashes, vertices, triangles, LOD/capacity stats, classification, validation, accuracy excluding timing).
- Sweep `-01` vs `-02`: 0 geometry/classification/metric differences; 10 classificationReason strings gained the domain-overflow annotation in `-02`.
- Route `e3-E-dens-route-05` vs `-06`: 0 differences across 59 points excluding per-run timing fields (`analyticCPU_ms`, validation `*Ms`).
- Baseline historical `e3-E-dens-hist-04` vs `e3-E-hist-25`: 11/11 hashes identical.
- Baseline route `e3-E-dens-baseline-route-01` vs `e3-E-route-04`: 59/59 samples identical.
- Baseline uniform `e3-E-dens-baseline-uniform-01` vs `e3-E-uniform-02`: 9/9 probe statuses/hashes/counts identical.

## 7. GPU binding and capacity audit

- Baseline D3DReflect audit before refinement had 35 kernels, max 7 UAVs. The final shader after the Section 11 refinement work has 42 kernels (seven refinement kernels added), max 7 UAVs (BuildVertices and SmoothVertices), highest UAV slot `u6`, all within the 8-UAV limit; full bindings are in `resource-bindings.json`.
- Sweep capacity: max node high-water 19,173,888 (cap 19,202,048); max leaf high-water 16,777,216 (cap 16,777,216); max peak hierarchy 881,961,600 B; max mesh peak 480,511,088 B; budget 5,368,709,120 B; max growths 3; 0 capacity rejections; 0 nearest-active fallbacks; 10 GPU errors, all L6 world-domain overflow.
- Route capacity: max nodes 17,467,936; leaves 15,284,508 of 18,022,400; growths 3; max vertices 213,108; max triangles 420,096; budget not exceeded. No L14/L15 claim.

## 8. Visual evidence

Evidence root: `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/`
- Sweep: `e3-E-dens-sweep-03` (48 screenshots: full, medium, close-up shaded, close-up actual triangle-edge wireframe; plus `contact-sheet-sweep-closeup-wire.png`).
- Mixed route: `e3-E-dens-route-06` (13 screenshots including L13-L12, L12-L11 transition and mixed-LOD boundary close-ups; plus `contact-sheet-route.png`).
- Stronger-field route: `e3-E-dens-route-03` (10 screenshots).
- The evidence draw shader shaded pass uses geometric fragment normal from screen derivatives of world position so noise displacement is visible; wire pass draws actual emitted triangle edges over the same geometry buffers. There is no fake grid.
- Inspected: sweep L8 full/medium/close-up wire show lumpy displaced silhouette and actual faceted triangles; route-06 full/medium/close-up/transition frames show clean transition strips, continuous shading, visible multi-frequency undulation, no visible cracks in passing frames; route-03 stronger field shows deeper undulations. Route-04/05 screenshot files were removed because their captures used a broken intermediate evidence draw shader and came out black; their topology and metrics logs are retained.
- L10 close-ups show coarser faceting and small defects in rejected configurations; no claim that screenshots prove topology.

## 9. Files and reproduction

- Field/uniforms: `Assets/VoxelPlanetStage17/PhaseE3/Resources/ApproachE/Stage17SphereMeshE3E.compute`
- Generator: `Assets/VoxelPlanetStage17/PhaseE3/Stage17E3Generator.cs`
- CPU diagnostic: `Assets/VoxelPlanetStage17/PhaseE3/Stage17E3DensityMetrics.cs`
- Harness/modes/sweep/routes/captures: `Assets/VoxelPlanetStage17/PhaseE3/Stage17PhaseE3Demo.cs`
- Runner: `Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1`
- Evidence draw shader: `Assets/VoxelPlanetStage17/PhaseE3/Resources/Stage17SphereDrawE3.shader`
- This folder: `summary.json`, `resolution-model.json`, `resource-bindings.json`, `README.md`

Commands:
```
powershell -NoProfile -ExecutionPolicy Bypass -File Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1 -Run <id> -Mode density -Surface pure -Approach E -QefDiv 2 -Continue -NoQefDiagnostics
powershell -NoProfile -ExecutionPolicy Bypass -File Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1 -Run <id> -Mode route -Surface pure -Approach E -QefDiv 2 -Continue -NoQefDiagnostics
```
Custom fields use `STAGE17_PHASE_E3_FIELD_MODE=noise`, `STAGE17_PHASE_E3_NOISE_COUNT`, `STAGE17_PHASE_E3_NOISE_AMPi`, `_Ki=x,y,z`, `_PHASEi`.

## 10. Limitations

- No filtering or local-refinement policy was implemented; all undersampled/defective configurations are reported as such.
- Multi-frequency fields with larger amplitudes still cause localized mixed-LOD topology defects.
- L6 large amplitudes overflow the Phase B world domain; L10 often fails tangent-plane topology checks.
- Uniform L11-L13 capacity rejection is pre-existing and untouched. No L14/L15 support claimed.
- This finite sweep is an evidence-based characterization, not proof for arbitrary density fields.

## 11. Local GPU refinement investigation (final)

### 11.1 Policy and implementation

- `STAGE17_PHASE_E3_REFINE`: density modes default ON; route mode default OFF to preserve baseline local mixed-LOD transition topology; set `=1` to force ON in route mode; `=0` disables in all modes. `STAGE17_PHASE_E3_REFINE_PASSES` defaults to 3.
- `STAGE17_PHASE_E3_REFINE=0` baseline toggle: verified on `sweep-L8-r4-a0p2` (`e3-E-refine-off-test2-L8-r4a0p2`): 18807 vertices, 37576 triangles, geometry hash `5ac70cb839d6b175242e7237cdcf4b1b4d1656e66d9662d725e635d352464661`, identical to baseline.
- GPU only change: `Stage17SphereMeshE3E.compute` kernels `MarkRefine`, `PropagateRefine`, `RecountRefine`, `CopyRefineBackup`, `RestoreRefineState`, `ScanRefine`, `ScatterRefine`. Generator loop and backup buffers in `Stage17E3Generator.cs`. No CPU production geometry, no smoothing default, no Marching Cubes, `Stage17E3Validator.cs` unchanged.
- `MarkRefine` independently samples a 3x3x3 sign grid per cell and a 5-point edge-crossing filter. Complex cells split into 8 children. `PropagateRefine` enforces 2:1 balance: it propagates from marked-8 cells to coarser hash-visible neighbors and scans only tagged non-QEF SurfaceBox cells (mark 2) because non-QEF cells are absent from `HasQefSamples` hash. `RecountRefine` recomputes group counts after propagation. Tagged non-QEF cells keep their cell without adding QEF vertices; Scatter counts them as weight 1. Capacity guard uses 75% of `surfaceCapacity`, backs up original keys and restores baseline state and hash on rejection.
- Bug fixes during investigation: (1) two-pass data loss: balance propagation changed marks after group sums; added `RecountRefine`; (2) dropped coarse non-QEF neighbors; kept all SurfaceBox cells with mark 2 and propagated them; (3) slow uniform propagation; reverse propagation from marked cells plus a single tagged non-QEF scan per pass keeps exact geometry hashes (verified r6 and mode-E-L8) while reducing dense L10 sweep time.

### 11.2 CPU-only cell diagnostics

`Stage17E3CellDiagnostics.cs` is independent CPU-only dense sampling, exact Hermite edge replay, double-precision QEF analysis and optional read-only mesh binding. It never generates or repairs production geometry. Run with `-Mode cell`, `STAGE17_PHASE_E3_CELL_KEYS`, or `STAGE17_PHASE_E3_CELL_DIAG=1` on density/route runs; output `cell-diagnostics*.json/jsonl`.

Route-03b cell diagnostics (`e3-E-dens-repro-route-03b/cell-diagnostics-route.jsonl`, 21 cells): 6 cells have multiple inside components, 2 multiple outside components, 8 have surface patch lower bound >= 2, 3 have multi-crossed edges (max 2 crossings per edge, max 7 total crossings), 2 have boundary-clamped QEF, max QEF condition number 377266.8, max plane residual RMS 0.2923, max normal spread 12.07 deg, 10 cells participate in mixed-LOD transitions, and emitted vertices can be up to 0.308 cell units from the unconstrained QEF solution. These diagnostics show representation limits, not just numerical QEF failure.

### 11.3 Root causes H1-H6 (machine-readable: `root-cause-matrix.json`)

- H1 multiple components/crossings in one cell: SUPPORTED. 3x3x3 sign-grid finds complex cells; refinement repairs them.
- H2 one QEF vertex per cell: SUPPORTED as representation limit; constrained QEF may be inside the cell but one vertex cannot encode multiple patches or edge/face interior crossings.
- H3 face-interior crossings without QEF edge samples: SUPPORTED; independent interior/edge sampling catches crossings missed by QEF face tiers.
- H4 mixed-LOD transition interaction: SUPPORTED, handled by balance propagation and keeping non-QEF neighbors; route-05 passes, strong field route-03 remains limited.
- H5 sampling/aliasing/undersampling: SUPPORTED for lambda/h < 4 and high amplitudes; refinement repair does not change MARGINAL/UNDERSAMPLED classification when below target band.
- H6 finite world domain: SUPPORTED for all 10 L6 GPU flags=0x4 cases (`500+sum|A| > 512`); unchanged by local refinement.

Representation options compared: A single improved representative (rejected: cannot encode disconnected patches); B multiple representatives per cell (not selected: needs new ownership/transition schemas); C local GPU subdivision (SELECTED: minimal change, reuses E transition pipeline, repairable with capacity guard); D explicit face/edge topology per crossing (not selected: larger rewrite, existing E seam/cap topology already covers transitions); E separate transition solution (not selected: balance propagation integrates with existing transitions).

### 11.4 Final 65-case sweep

Baseline `e3-E-dens-repro-sweep-01`: 18 RESOLVED, 5 MARGINALLY_RESOLVED, 2 UNDERSAMPLED, 40 REJECTED.
Refined `e3-E-refine6-sweep-01` (density default ON, 3 passes): **24 RESOLVED, 7 MARGINALLY_RESOLVED, 3 UNDERSAMPLED, 31 REJECTED**.

Transitions: 25 preserved pass, 31 preserved REJECTED, 6 REJECTED->RESOLVED, 2 REJECTED->MARGINALLY_RESOLVED, 1 REJECTED->UNDERSAMPLED. Default policy: density ON; route default OFF preserves baseline route topology; `=0` restores baseline all modes; `=1` forces refinement in route mode. All 10 L6 domain-overflow cases stay REJECTED with flags=0x4. Two dense L10 cases hit capacity guard and restore baseline exactly (`sweep-L10-r2-a0p5` 75429 candidates/refined 0; `sweep-L10-r1p5-a0p5` 170736 candidates/refined 0; vertices 377977/751856 and 400545/799432; no GPU fault). One dense above-resolution case `sweep-L10-r1p5-a0p2` returns GPU rejection flags=0x20 (no silent drop).

Improved cases: `sweep-L8-r6-a0p5` (20103 V/39614 T, 69 candidates/94 splits/25 balance) RESOLVED; `sweep-L8-r4-a0p2` (19924/39126, 95/107/12) RESOLVED; `sweep-L8-r4-a0p5` (25442/47066, 393/462/69) RESOLVED; `mode-E-L8` (30174/53110, 931/1236/305) -> UNDERSAMPLED (topology and accuracy pass, lambda below Nyquist); `mode-G-L8` (22006/42008, 267/376/109) -> MARGINALLY_RESOLVED; `sweep-L10-r8-a0p5` (306549/610460, 394/470/76) RESOLVED; `sweep-L10-r4-a0p05` (295751/591008, 85/99/14) RESOLVED; `sweep-L10-r4-a0p2` (312607/616914, 1136/1357/221) RESOLVED; `sweep-L10-r3-a0p05` (297873/594256, 259/326/67) -> MARGINALLY_RESOLVED.

All 25 baseline-pass configurations remain in the same passing classification; noise-field passing cases may have improved geometry, while smooth mode A L6/L8/L10 hashes are identical. Remaining 19 unchanged rejected noise cases are undersampled/high-amplitude limits (or dense refinement limitation); all details are per case in `root-cause-matrix.json`.

### 11.5 Regressions and determinism (fresh batchmode processes)

- Historical regression `e3-E-refine6-historical-01`: 11/11 geometry hashes identical to `e3-E-hist-25` and `e3-E-refine-hist-regression-final`.
- Uniform probes `e3-E-refine6-uniform-01`: 9/9 statuses, hashes, vertices and triangles identical to `e3-E-dens-baseline-uniform-01`.
- Smooth mode A hashes L6/L8/L10 identical between baseline and refined sweep.
- Local refinement determinism in separate fresh processes: `mode-E-L8` (`e3-E-refine3-mode-E-L8` vs `e3-E-refine6-mode-E-L8`) exact same classification, vertices (30174), triangles (53110), hash and refinement counters (931/1236/305/9888); `sweep-L8-r6-a0p5` (`e3-E-refine6-r6-a0p5` vs sweep case) exact same hash, counts and refinement counters.
- `STAGE17_PHASE_E3_REFINE=0` baseline toggle verified exact on `sweep-L8-r4-a0p2` (18807/37576/hash identical).
- `PURE_QEF` baseline remains default; diagnostic smoothing is still opt-in only.

### 11.6 Mixed-LOD route results

- Final default route policy preserves baseline because route refinement is opt-in OFF: `e3-E-refine-final-route-05-default` matches baseline `e3-E-dens-route-05` 59/59 geometry hashes and validation; 59 validation pass, max local error 0.03266h, max transition error 0.6057 world; classification MARGINAL (lambda 8 below Nyquist in coarse bands).
- Opt-in refinement (`STAGE17_PHASE_E3_REFINE=1`, `e3-E-refine6-route-05`): all 59/59 validation pass, 0 failure samples, 13 screenshots; same max local error 0.03266h and transition error 0.6057 world; geometry has 23109 vertices/45336 triangles vs baseline 22878/44992. No new topology defects in the gentle mixed-LOD route.
- Strong field route-03 baseline reference `e3-E-dens-repro-route-03b`: 59 samples, 10 topology-failing samples (steps 13-15,20,27-29,32-34). Final default run `e3-E-refine-final-route-03-default` matches this baseline: 59/59 geometry hashes and validation results identical (49 validation pass, same 10 failing steps).
- Strong field route-03 opt-in refinement final `e3-E-refine6-route-03`: 59 samples, 20 topology-failing samples (steps 16-30,36,46,47,52,56); 6 baseline failing steps repaired (13-15,32-34) but 14 previously passing steps now have localized non-manifold/flipped defects. This is an unresolved limitation, not hidden or dropped; default route refinement is therefore OFF.

### 11.7 GPU resource audit

Final D3DReflect audit (`Assets/VoxelPlanetStage17/PhaseE3/Approaches/E/DensityExperiment/resource-bindings.json`): 42 kernels, max 7 UAVs (`BuildVertices`, `SmoothVertices`), highest UAV slot `u6`, all kernels within limit 8. The 7 refinement kernels were added; no kernel exceeds UAV limit. Capacity: 2 sweep cases restore pre-refinement keys; no capacity overflow remains silently.

### 11.8 Visual evidence

- Sweep `e3-E-refine6-sweep-01`: 48 screenshots plus `contact-sheet-sweep-closeup-wire.png` (12 close-up actual-triangle wireframes inspected; faceted displaced geometry visible, including repaired L8/L10 and still-rejected mode-E/L10 cases).
- Route-05 opt-in `e3-E-refine6-route-05`: 13 screenshots including full planet, L13, L13-L12, L12-L11, mixed boundary and registered before/after refinement/coarsening, plus `contact-sheet-route.png` (inspected previews). Default route-05 also has 13 screenshots.
- Screenshots are visual evidence only; topology conclusions come from unchanged validator and accuracy diagnostics.

### 11.9 Files

- `Assets/VoxelPlanetStage17/PhaseE3/Stage17E3CellDiagnostics.cs` (new CPU diagnostic)
- `Assets/VoxelPlanetStage17/PhaseE3/Resources/ApproachE/Stage17SphereMeshE3E.compute` (refinement kernels)
- `Assets/VoxelPlanetStage17/PhaseE3/Stage17E3Generator.cs` (refinement loop, capacity backup/restore, stats)
- `Assets/VoxelPlanetStage17/PhaseE3/Stage17PhaseE3Demo.cs` (cell mode/env, refinement reporting)
- `Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1` (cell mode)
- `DensityExperiment/refinement-summary.json`, `root-cause-matrix.json`, `resource-bindings.json`, `summary.json`, this README

Reproduce refinement:
```
powershell -NoProfile -ExecutionPolicy Bypass -File Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1 -Run <id> -Mode density -Surface pure -Approach E -QefDiv 2 -Continue -NoQefDiagnostics
STAGE17_PHASE_E3_REFINE=1 powershell ... -Mode route ...
```

### 11.10 Final limitations

- Strong mixed-LOD field route-03 remains REJECTED under both baseline and opt-in refinement; opt-in refinement changes the localized failure set and increases failing samples from 10 to 20. Default route refinement is OFF to preserve baseline transition topology.
- Dense high-amplitude L10 refinement is capacity-limited: two cases restore baseline via guard; one dense case returns flags=0x20 GPU rejection; no silent drops.
- L6 large amplitudes overflow the finite world domain and remain rejected with flags=0x4.
- No filtering/anti-aliasing, no Marching Cubes, no CPU production mesh, no mandatory smoothing, no validator changes, no L14/L15 claim.
- `root-cause-matrix.json` gives the per-case classification, counters and H1-H6 evidence for all 65 configurations.

## 12. Final engineering questions (7 answers)

1. **What caused the failures?** One QEF vertex per cell fails when a cell has multiple disconnected surface components, multiple edge crossings, or face-interior crossings without QEF edge samples (H1-H3). Mixed-LOD adds transition interaction (H4), wavelengths below 4h add undersampling (H5), and L6 large amplitudes overflow the finite world domain (H6).
2. **What did independent cell diagnostics show?** In 21 route-03b cells, 6 had multiple inside components, 8 had surface-patch lower bound >=2, 3 had multi-crossed edges, max condition number 377266.8, max residual RMS 0.2923, max normal spread 12.07 deg, and vertices were inside the cell but up to 0.308 cell units from the unconstrained QEF; this is a representation limit.
3. **Which representation was selected?** Local GPU subdivision of complex cells (option C). Options A (single representative), B (multiple representatives), D (explicit face/edge topology) and E (separate transition solution) were rejected or deferred for reasons in `root-cause-matrix.json`.
4. **What is the minimal GPU-native change?** 3x3x3 sign-grid components plus 5-point edge filter in GPU kernels, 8-child split, tagged non-QEF retention, 2:1 balance propagation, 3 iterative passes, and a 75% capacity guard that restores pre-refinement keys. No production CPU geometry, no smoothing default, no validator edits.
5. **What improved and what is preserved?** Sweep changed from 18/5/2/40 (resolved/marginal/undersampled/rejected) to 24/7/3/31: 9 previously rejected cases improved (6 resolved, 2 marginal, 1 undersampled). 25 baseline passes preserved; 10 L6 domain-overflow and 19 other limits unchanged; 2 dense L10 cases restored by capacity guard. Historical 11/11 hashes, uniform 9/9, and smooth mode A hashes are identical. Default route-03/05 match baseline; opt-in route-05 passes 59/59.
6. **Is it deterministic and within GPU limits?** Yes for fresh-process repeats: mode-E-L8 and L8 r6 match classification, counts, hashes and refinement counters exactly. D3DReflect reports 42 kernels, max 7 UAVs, highest slot u6, all <=8. Capacity guard restores baseline in 2 sweep cases; one dense above-resolution case returns flags=0x20 without crashing or silent drop.
7. **What remains unresolved?** Strong mixed-LOD route-03 is still rejected; with opt-in refinement its failing samples increase from 10 to 20 because 6 baseline failures are repaired while 14 previously passing steps gain localized defects. Default route refinement is therefore OFF. Dense L10 high-amplitude refinement is capacity-limited, L6 domain overflow is not fixed, and no L14/L15 or arbitrary-field guarantee is claimed.
