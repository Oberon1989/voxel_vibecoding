# Stage 19 — First-Person Planetary Gameplay Prototype on Stage 18

Status: implemented and validated on branch `feature/stage19-planetary-gameplay` (from Stage 18 commit `c8038f62c97d4f266ad7dd1a88fca8da5cd8f1e1`). No existing Stage 17, Stage 18, or Production file is modified.

## Play

1. Open the project in Unity `6000.6.0f1`. Play works with the built-in renderer and with URP, and with D3D11 or D3D12 (no D3D11 requirement for normal play).
2. Open `Assets/VoxelPlanetStage17/PhaseE3/Stage19/Scenes/Stage19PlanetaryGameplay.unity`.
3. Press Play. Wait for `COLLISION READY` and the player to land (about 25 s on the first run, because the Stage 18 compute shader pipeline warms up; later runs are faster).
4. Click the Game view if the cursor is not locked.

Controls:

- `W A S D` — walk along the local planetary tangent plane.
- Mouse — first-person look (yaw around local planetary up, pitch clamped to ±80°). Mouse X/Y sensitivity is 2.2 (`mouseSensitivity` on `Stage19Gameplay`).
- `Left Shift` — sprint (2.4 m/s walk, 6.0 m/s sprint, acceleration 28 m/s²).
- `Space` — jump (6.2 m/s radial impulse, gravity 18 m/s² toward planet center).
- `F3` — toggle actual triangle wireframe / shaded terrain. Wireframe is ON by default.
- `Escape` — release and show the cursor. Left click locks it again.

## Mandatory architecture inspection (actual runtime path)

- `Stage19Gameplay` creates the accepted `Stage18DynamicCapacity` with the same five `Stage18` compute shaders (`StageC4DynamicHierarchy`, `Neighbors`, `Leaves`, `Stats`, `Validation`), `Stage18CubeLodPolicy.Default()` and `Stage18PlayerLodPolicy({6400,3200,1600,800,400,200,100,50,25}, 5)`.
- `Stage19Gameplay` creates `Stage18Generator` with the same Stage 17 sphere mesh compute shader, `SetLocalRefinement(true, 5)` and `SetDensityField(null)`: the authoritative accepted pure sphere density field (radius 500 m). No density rewrite, no Marching Cubes, no CPU production geometry.
- Hierarchy update path per reference position: `tree.Begin(reference, radialSettings)` → `tree.Tick()` until `Published` → `mesh.Build(tree)` → read back `WorkVertices`, `WorkKeys`, `WorkIndices` → `mesh.Publish()`.
- LOD reference source: **`playerPosition`** (player feet world position) passed to `tree.Begin`. There is one hierarchy and one LOD path. Camera position and camera rotation are never passed to the tree or generator.
- Cubic LOD zones come from the accepted `Stage18CubeLodPolicy.Default()`: zone target 32 cells, L14 cubic zone half extent 8 m (32 × 0.25 m cells) around the reference position, 5-cell hysteresis. Active levels observed: L7–L14 including L14 everywhere tested.
- Rendering output: shaded terrain uses the accepted `Resources/Stage17SphereDrawE3.shader` (`Stage17/SphereDrawE3`, pass 0) bound to `mesh.Vertices`/`mesh.Indices`. Wireframe uses the rendering-only `Resources/Stage19/Stage19TriangleWire.shader` (`Stage19/TriangleWire`) with the exact same `_Vertices`/`_Indices` GPU buffers and the same barycentric edge formula as Stage 17 pass 1. Both are submitted with `Graphics.RenderPrimitives` (works in built-in and URP; `Camera.AddCommandBuffer` is not used). F3 only sets `_Wire` to 1 or 0; no terrain rebuild, no second mesh, no second density field.
- Stage 19 `Stage19/TriangleWire` is a single-pass rendering-only copy of the existing wire overlay because URP draws only the first pass of a multi-pass `RenderPrimitives` material. The accepted Stage 17 shader file is unchanged.
- DX12 compatibility: Stage 18 initializes its private `maxLevel` scratch buffer only for approach B. On DX12 a newly allocated buffer can contain garbage (`Invalid max surface LOD ...`). Stage 19 catches that specific mesh error, clears the private buffer through reflection, and retries the same unmodified Stage 18 `Build` call. No Stage 18 file is changed.
- Existing Stage 18 code has no movement, camera, collision, or gameplay wireframe toggle. Stage 19 adds these without editing Stage 18.
- Reused validation/diagnostics data: emitted vertex count, triangle count, active level counts, leaf counts, node count, GPU mesh geometry SHA-256 over vertices+indices, surface-hierarchy SHA-256 over vertex cell keys/levels+geometry, per-run capacity/timing metrics.

## Player and camera

- Custom planetary controller. No global Unity gravity and no `CharacterController` component. Up is radial from planet center `(0,0,0)` to the player; gravity is radial toward the center. Forward is parallel-transported as the surface normal changes. Movement uses the local tangent plane.
- First-person camera is at `playerPosition + up * 1.65 m`, rotates with yaw around local planetary up and clamped pitch, and follows the player in `LateUpdate`. No player mesh is rendered, so no body obstructs the view. The camera is never the LOD reference.
- Spawn: 2 m above the south pole at `(0, 0, -502)`. Movement is disabled until the first hierarchy, mesh, and collider are ready. Gravity drops the player onto the surface; normal movement starts grounded.

## Guaranteed L14 gameplay region

- Actual L14 cube from Stage 18 policy: **±8 m on X/Y/Z around the current hierarchy reference position** (16 m cube, 64 L14 cells per axis at 0.25 m lattice).
- Stage 19 gameplay clamp: player feet stay inside **±6 m on X/Y/Z around the current hierarchy reference** (12 m cube). Nominal safety margin to the L14 boundary is **2 m**.
- A rebuild triggers when the player moves more than 3 m from the current hierarchy reference. The player can never leave the 6 m gameplay cube, so the player is always at least 2 m inside the 8 m L14 zone, including during an in-progress rebuild. No L15, no radial LOD, no global L14 override.
- HUD shows: altitude (relative to the 500 m sphere), player world position, LOD (L14), inside-guaranteed-L14 flag, distance margin to the L14 boundary, collision ready/loading, active collider count, wireframe ON/OFF, hierarchy reference position, and camera-differs-from-reference flag. Detailed diagnostics are written to the log/evidence files.

## Collision scope and update

- Collision uses **only actual Stage 18 emitted triangles** whose three vertices are all at level 14 and inside the local L14 cube around the hierarchy reference (+0.5 m filter shape margin; gameplay clamp keeps the player within ±6 m). No planet-wide collider, no per-voxel colliders, no low-resolution collision planet, no colliders for coarse LOD regions. There is exactly one active `MeshCollider` (on layer 8).
- Two reusable Unity meshes are double-buffered. The old `MeshCollider.sharedMesh` stays active until the new compact collision mesh is fully built and validated (finite bounds, non-empty, valid indices, counts match). Then `sharedMesh` is swapped and `Physics.SyncTransforms()` is called. Mesh objects are never created/destroyed per update.
- Collision is rebuilt only after a completed Stage 18 terrain rebuild (same trigger as the hierarchy); standing still causes zero rebuilds.
- Ground contact uses `Physics.Raycast` against the actual L14 `MeshCollider`; grounded state, snapping (0.45 m), slopes, jump and landing use that contact. If collision is not ready, movement is disabled.

## Automated validation

Run isolated background batchmode:

```
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'Assets/VoxelPlanetStage17/PhaseE3/Stage19/Tools~/RunStage19.ps1' -Run <run-id>
```

This copies `Assets/VoxelPlanetStage17` to a fresh temp project, uses a separate `Library`, runs `Stage19Runner.Run` in batchmode with `STAGE19_RUN=<run-id>`, opens the actual Stage 19 scene, and writes evidence to `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage19/Evidence/<run-id>`.

Final runs: built-in D3D11 `s19-l` and URP + D3D12 `s19-urp-d3d12-d`: **21/21 checks passed, exit code 0, 0 errors, 0 capacity rejections** in both. URP run used `Tools~/RunStage19Urp.ps1 -Run s19-urp-d3d12-d -D3D12`, which copies the project URP assets and packages into a temp project and forces D3D12. Both rendering paths were inspected in screenshots (HUD and wireframe visible in both). Tests: A1–A3 scene/init/camera/L14/A3 mixed levels; B1–B2 gravity and orientation at south pole, two equator positions, north/opposite side, pitch clamp; C1–C5 walk tangent/curvature, sprint speed ratio, all four directions, jump, mouse look does not move player; D1–D5 camera full yaw and horizon/surface pitch does not rebuild, player movement changes reference, multiple cubic zones, return determinism, detached evidence camera does not affect LOD; E1–E4 grounded actual contact, collider scope/validity, zero standing rebuilds, walking during collider updates without falling; F1–F2 wireframe default/toggle/no rebuild/same buffers/mixed L13–L14; D5 runs after screenshot capture.

Key measured values (`s19-h`):

- LOD follow: camera full horizontal rotation + pitch sweep: terrain version unchanged, hierarchy reference unchanged, collider rebuild count unchanged. Detached camera 20 m above and 9 m sideways: no hierarchy/LOD change.
- Player movement: hierarchy updates 29, terrain rebuilds 29, collider rebuilds 29 over the whole test sequence; 1 collider rebuild during the E4 walking interval; 0 during standing still.
- Reference assignment: on rebuild the reference equals the player feet position at the trigger; hierarchy reference changed from `(0,0,-502)` to `(5.296,-0.001,-499.972)` after movement; margin stayed 5.024 m.
- Walk 1 s = 2.368 m; sprint 1 s = 5.536 m (ratio 2.34); jump peak 1.13 m; all grounded and landed.
- Active collider: 1; L14 collision mesh 4,624 vertices / 8,978 triangles; all collision vertices L14; collision hash `971f7892d94e...`.
- Return determinism: geometry hash `b40b20f61e6d...` before and after; surface hierarchy hash `20b0e42aa4ae...` before and after; active levels `L7,L8,L9,L10,L11,L12,L13,L14`; canonical hierarchy stable on the next update at the same reference.
- Important Stage 18 tree behavior on return: the GPU leaf pool keeps **7,378 extra leaf records** (1,263,228 → 1,270,606; nodes 1,443,616 → 1,452,048) after multi-zone traversal. These leaves do not change emitted surface hierarchy or geometry. This is recorded in `summary.json` (`rawHierarchyLeafPoolDeltaOnReturn`, `surfaceHierarchyNote`).

Performance (`s19-h`, measured on D3D11 batchmode; **GPU execution timestamps are unavailable and were not measured**):

- Planet initialization (including first-use mesh shader warm-up and first landing): 25,927.87 ms.
- Per-rebuild recorded (last rebuild): hierarchy dispatch 56.87 ms, mesh dispatch 8.21 ms, mesh allocation 0.0008 ms.
- Totals: hierarchy build 2,244.57 ms, mesh build 30,168.83 ms (first build dominates due shader compile), collider build 453.52 ms over 29 builds.
- Memory peaks: mesh 365,716,624 bytes; hierarchy 138,511,104 bytes. Max observed mesh output 45,032 vertices / 86,556 triangles. Capacity rejections: 0.
- Mesh warm-up: first mesh build was ~23.5 s in an earlier run; subsequent builds were ~5–12 ms dispatch (0.55–0.7 s wall including hierarchy/readback frames).

## Full Stage 18 regression

Ran the existing full suite with the existing script:

```
powershell.exe -NoProfile -ExecutionPolicy Bypass -File 'Assets/VoxelPlanetStage17/PhaseE3/Stage18/Tools~/RunStage18.ps1' -Run s19-reg-stage18-a
```

Result: exit 0, all requested tests passed, 23/23 samples and 3/3 density cases validated. Compared byte-for-byte with accepted `inv-l14-final-a`: all 23 samples match geometryHash, hierarchySHA256, playerPosition, vertex/triangle counts, active levels, L14 presence, transition presence and validation; all 3 density geometry hashes and counts match (`051ec02cd833...`, `2d126782fa0a...`, `c06954edfbb3...`). `git diff c8038f6` contains only new Stage 19 files; Stage 17, Stage 18 and Production are unchanged. No force push was used.

## Visual evidence

Directory: `Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage19/Evidence/s19-h/` (and 640 px inspected copies in `small/`). All 9 shots were captured from the actual Stage 19 gameplay scene in batchmode and inspected:

1. `01-initial-firstperson-wire.png` — initial first-person view standing on terrain, actual L14 triangle wireframe, HUD visible (LOD L14, inside zone, collision ready, wire ON).
2. `02-different-orientation-firstperson-wire.png` — equatorial location `(500,0,0)`, different planetary orientation, first-person wireframe.
3. `03-shaded-firstperson.png` — shaded terrain with wire OFF and HUD.
4. `04-hud-lod14-collision-ready.png` — HUD close-up showing LOD L14, inside L14 zone, margin, collision ready, colliders 1, wire ON, hierarchy reference.
5. `05-l14-closeup-wire.png` — close-up actual L14 triangle edges.
6. `06-walking-firstperson-wire.png` — first-person view while walking.
7. `07-sprinting-firstperson-wire.png` — first-person view while sprinting with Left Shift.
8. `08-mixed-lod-wire.png` — same scene, camera above player: coarse red L12 at edges, larger magenta L13, fine dark L14 center; HUD confirms LOD did not change.
9. `09-l13-l14-transition-wire.png` — close-up of L13/L14 transition with continuous actual triangle wireframe.

Note: shot 03 shaded mode is an almost flat magenta horizon because the accepted Stage 18 shader (`Stage17/SphereDrawE3`) shades the pure sphere with its internal fixed light and no texture; this is unchanged accepted rendering, not a new terrain/material.

## Known limitations / unsupported

- No L15, no terrain editing, mining, building, inventory, crafting, weapons, enemies, survival, multiplayer, planet streaming, or second LOD manager (all out of scope).
- URP and built-in paths use the same `Graphics.RenderPrimitives` submission; URP needs the separate single-pass wire material because it does not draw the second pass of the old material. The screenshots of the URP/DX12 run were inspected and match the built-in look.
- The accepted Stage 18 hierarchy is dynamic and retains extra non-surface leaf records after long multi-zone trips (see D4 note). Emitted surface hierarchy, geometry, and collision are deterministic on return; raw leaf pool count is not equal to a fresh process at the same position.
- First run startup is slow because Stage 18 mesh compute shader compilation happens on first use.
- Collider covers only L14 triangles within ±8.5 m of the reference; movement is clamped to ±6 m so no collision is needed outside L14.
- GPU timings were not measured. HUD uses a world-space `TextMesh` with built-in `LegacyRuntime.ttf`, so it is captured by `camera.Render()` in evidence and is also visible in the real Game view.
- No audio, no save system, no controller remapping UI.

## Decision

Stage 19 completion criteria are met under the documented L14 collision scope and the documented raw-leaf-pool note: **ACCEPTED**.
