# Stage17 PhaseE3 Approach E - Deterministic Density-Field Resolution Experiment

Branch: `feature/stage17-local-mixed-lod`
Base commit: `91ac27987c8076ec4bea4bcf74bf2be4ef923156`

This experiment adds one deterministic procedural density field to Approach E and measures the actual resolution limits of the existing GPU-native Dual Contouring pipeline. Production geometry remains GPU-native. CPU code is diagnostic only.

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
- No filtering, anti-aliasing, or local refinement policy was implemented in this experiment. Failures are reported as failures.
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

- Compiled D3DReflect audit of the modified shader: 35 kernels, max 7 UAVs (BuildVertices and SmoothVertices), highest UAV slot `u6`, all within the 8-UAV limit. No new compute kernels were added; full bindings are in `resource-bindings.json`.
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
