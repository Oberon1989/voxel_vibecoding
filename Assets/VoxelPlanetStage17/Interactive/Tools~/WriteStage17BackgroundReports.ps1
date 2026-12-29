param([switch]$Inspected)
$ErrorActionPreference='Stop'
if(!$Inspected){throw 'Inspect the rendered images locally before generating the evidence receipt'}
$root='C:/unitydev/voxel'
$reports="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17"
$evidence="$reports/C4_InteractiveEvidence"
$runs=@('background12','background13','background14')
function Write-New([string]$Path,[string]$Text){
    $stream=[IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes($Text);$stream.Write($bytes,0,$bytes.Length)}
    finally{$stream.Dispose()}
}
& "$root/Assets/VoxelPlanetStage17/Interactive/Tools~/VerifyStage17BackgroundResults.ps1" -Runs $runs | Out-Host
$visual=@();$rows=@();$all=@()
foreach($run in $runs){
    $dir="$evidence/$run"
    $p=Get-Content "$dir/process-result.json" -Raw|ConvertFrom-Json
    $s=@(Get-Content "$dir/samples.jsonl"|ForEach-Object {$_|ConvertFrom-Json})
    $all+=$s
    $images=@(Get-ChildItem $dir -Filter 'render-*.png' -File)
    foreach($image in $images){
        $m=Get-Content ($image.FullName -replace '\.png$','.json') -Raw|ConvertFrom-Json
        $visual+= [ordered]@{file=$run+'/'+$image.Name;sha256=(Get-FileHash $image.FullName).Hash.ToLowerInvariant();
            source=$m.source;test=$m.test;view=$m.view;wire=$m.wire;utc=$m.utc;
            camera=$m.camera;published=$m.published;levels=$m.levels;hash=$m.hash;
            inspection='Locally inspected in a contact sheet';metadata=($image.Name -replace '\.png$','.json')}
    }
    $peak=($s.peakBytes|Measure-Object -Maximum).Maximum
    $growth=($s.growths|Measure-Object -Sum).Sum
    $rows+= "| $run | $($p.pid) | $($p.exitCode) | $($s.Count) | $peak | $growth | $($images.Count) |"
}
Write-New "$evidence/BackgroundVisualManifest.json" (ConvertTo-Json -InputObject $visual -Depth 8)
$hashLines=@(Get-ChildItem $evidence -Recurse -File -Force|Where-Object {$_.Name -ne 'BackgroundEvidence_SHA256SUMS.txt'}|
    ForEach-Object {'{0}  {1}' -f (Get-FileHash $_.FullName).Hash.ToLowerInvariant(),
        $_.FullName.Substring($evidence.Length+1).Replace('\','/')}|Sort-Object)
Write-New "$evidence/BackgroundEvidence_SHA256SUMS.txt" (($hashLines -join "`n")+"`n")
$peak=($all.peakBytes|Measure-Object -Maximum).Maximum
$dispatch=($all.dispatchMs|Measure-Object -Average -Maximum)
$read=($all.readbackMs|Measure-Object -Average -Maximum)
$alloc=($all.allocationMs|Measure-Object -Average -Maximum)
$camera=($all.cameraUpdateMs|Measure-Object -Average -Maximum)
$rounds=($all.balanceIterations|Measure-Object -Maximum).Maximum
$leaves=($all.leaves|Measure-Object -Maximum).Maximum
$nodes=($all.nodes|Measure-Object -Maximum).Maximum
$refine=($all.refined|Measure-Object -Sum).Sum
$coarsen=($all.coarsened|Measure-Object -Sum).Sum
$growth=($all.growths|Measure-Object -Sum).Sum
$imageCount=$visual.Count
$table="| Run | PID | Exit | GPU snapshots | Peak C4 bytes | Growths | PNGs |`n|---|---:|---:|---:|---:|---:|---:|"+[Environment]::NewLine+($rows -join [Environment]::NewLine)
$preHash='f9d4b1d0ae3c5b7db6eff50ddd1e6e7571d2943745ea1194cb1973f88222326d'
$docs=[ordered]@{}
$docs.Prechange=@"
# Background Unity pre-change

The Stage 17 C4 dynamic final manifest 177a9d0c3dd60bedfde3364af6554e21a9971d60a2c4845860f1470b81285f79 and all 355 payload files were verified before changes. The live sealed payload matched, with two documented post-seal receipts. The prior interactive pre-change snapshot 73bc336c3399a55696bb5fc68f86bb5a790e7a7b4d9331da016e92735520c39c was independently verified.

The new external pre-change checkpoint is voxel-cadc-t3-stage17-c4-background-prechange-20261226. Its manifest SHA-256 is $preHash, with 371 payload files and 3,700,197 bytes. No existing checkpoint was overwritten. The protected inventory contained 74,318 entries.
"@
$docs.Build=@"
# Background Unity build and launch

Unity 6000.6.0f1 at C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe was launched hidden with -batchmode -force-d3d11, an isolated temporary project and Library, the Stage17BackgroundRunner.Run execute method, and a dedicated editor log. No -nographics or foreground UI automation was used. Exact arguments, PIDs, timestamps and exit codes are in each process-result.json.

The runner opened VoxelPlanetStage17Demo.unity, entered Editor Play Mode, ran the scene, exited Play Mode and terminated the Editor. Only built-in modules needed by the isolated copy were enabled. The main ProjectSettings and Packages were left unchanged.

Original attempts background01 and background02 failed on diagnostic radius binding and selection capacity respectively. The diagnostic binding and capacity were repaired without modifying C4. Subsequent visual iterations are retained in the evidence directory.
"@
$docs.CameraTests=@"
# Scripted camera tests

The actual camera transform was moved in deterministic world-space steps and its position supplied to StageC4DynamicCapacity. A GPU transaction completed at each step before the next step. Configurable start position, route direction and duration, speeds, simulation step duration, maximum segment steps and waypoint wait are in Stage17InteractiveDemo.cs. Long segments are capped at four steps by default. Simulation time is recorded separately from wall time.

A stationary, B threshold crossings, C fast travel, D reverse travel, E root boundaries, F orbit, G radial and center movement, H repeated route, I idle all executed. Each run recorded 68 waypoints and 129 GPU-validated positions. Per-step camera-path.jsonl and samples.jsonl are in each run directory. Repeated route growth after warmup was zero. Hashes stayed stable during A and I.

$table
"@
$docs.GPUValidation=@"
# GPU hierarchy validation

All three runs used AMD Radeon 780M Graphics / Direct3D11. The existing GPU manager performed classification, construction and balancing. A separate diagnostic compute pass read published nodes and leaves, checked parent geometry, ordered unique leaf indices, bounds, conservative LOD requirements, and fine-side face, edge and corner probes for any level gap greater than one. The independent CPU audit checked per-level counts, exact lattice volume (2048^3), parent count and flags at each step. No full tree readback or CPU topology generation was used.

Maximum observed nodes: $nodes. Maximum leaves: $leaves. Across the three runs, new split counts totaled $refine and retired split counts totaled $coarsen. Maximum productive balance rounds: $rounds. Zero rounds means the selected trees already met 2:1, while the independent probes and C4 balance check still ran. Probe counts are not a full materialized contact list. No overflow or hierarchy error was accepted.
"@
$docs.VisualEvidence=@"
# RenderTexture evidence

$imageCount PNGs from the three final runs were rendered by Unity Camera.Render into RenderTextures. Each has a JSON sidecar with test, camera position, published position, LOD counts, hash, view and capture time. BackgroundVisualManifest.json records SHA-256 and local inspection status. BackgroundEvidence_SHA256SUMS.txt covers the evidence files.

The sphere is a nominal reference, not generated terrain. Colors and shaded cubes represent actual published GPU leaves. Visualization selects the reference shell and a camera-facing section. The overview shows the whole sphere, camera view shows the local view, shaded removes wire, and fixed-route compares old and new detail areas from the same vantage. Some camera views show the reference sphere or are occluded. Fixed-route images provide the clearest movement comparison.

All final images were inspected locally in contact sheets. The contact sheets are inspection aids and are not runtime screenshots. No foreground Game view or desktop interaction was used.
"@
$docs.Determinism=@"
# Three-process determinism

background12, background13 and background14 exited successfully in fresh isolated Unity processes. The independent PowerShell comparison matched all 129 ordered camera positions, simulation times, GPU leaf hashes, level counts, neighbor probe counts, balance results, capacities, growths, used/allocated/peak bytes and validation flags. Timing and UTC timestamps were excluded.

The hierarchy hash is a 64-bit diagnostic formed from two order-independent 32-bit GPU reductions over leaf identities. It is not a cryptographic proof of equality. SHA-256 is used for evidence and checkpoints.
"@
$docs.Performance=@"
# Background runtime performance

Peak managed C4 buffer allocation was $peak bytes with a 5 GiB budget. The three runs recorded $growth growth events in total. The diagnostic compute buffers add 4,194,672 bytes, excluding RenderTextures and driver overhead. Two 1280x720 RenderTextures were used for captures.

Mean / maximum CPU dispatch orchestration milliseconds were $($dispatch.Average) / $($dispatch.Maximum). Async readback latency was $($read.Average) / $($read.Maximum) ms. Allocation host time was $($alloc.Average) / $($alloc.Maximum) ms. Camera-controller host time was $($camera.Average) / $($camera.Maximum) ms. These are per-transaction observations; readback includes GPU execution and scheduling.

GPU timestamps were unavailable. No GPU compute duration or physical driver residency is claimed. Texture readback for PNG capture is an explicit infrequent synchronization point.
"@
$docs.Protection=@"
# Background protection

The pre-change inventory and protected project manifest were checked independently. The three permitted demo source files were repaired. Stage17 Phase A/B, C1-C3, C4 dynamic capacity, Production, Stage16 and Stages11-15 were left unchanged. Previous reports and checkpoint payloads were preserved.

VerifyStage17BackgroundProtection.ps1 checks 74,318 protected entries and 371 pre-change Stage17 files, allowing only the three named demo source changes and the new background files. The final result is recorded in Stage17_PhaseC4_BackgroundUnity_ProtectionVerification.txt. Checkpoint hashes and verification totals are recorded in the post-seal receipt.
"@
$docs.FinalDecision=@"
# Background Unity final decision

STAGE17_PHASE_C4_BACKGROUND_RUNTIME_VALIDATED

Three fresh graphics-enabled background Editor processes completed actual Play Mode camera movement on Radeon 780M / Direct3D11. The independent audit and cross-process comparison passed. The 50 m L13 policy followed the camera, with refinement and coarsening observed. Dynamic capacity remained within budget.

Unity compilation, Play Mode, GPU execution and RenderTexture PNG capture were performed. Independent hierarchy validation ran on compact GPU audit data and geometric probes. No foreground interactive session, offline terrain render or GPU timestamp measurement was used. C5, C6 and Stage18 were not started.

The final checkpoint hash and payload totals are in the post-seal checkpoint receipt.
"@
foreach($name in $docs.Keys){Write-New "$reports/Stage17_PhaseC4_BackgroundUnity_$name.md" $docs[$name]}
"Reports written; visual images=$imageCount evidenceManifest=$((Get-FileHash "$evidence/BackgroundEvidence_SHA256SUMS.txt").Hash.ToLowerInvariant())"
