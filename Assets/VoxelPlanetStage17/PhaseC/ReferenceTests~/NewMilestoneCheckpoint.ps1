param(
    [Parameter(Mandatory=$true)][ValidateSet('hierarchy','neighbors','balance','player','integrated')][string]$Milestone,
    [Parameter(Mandatory=$true)][string]$PreviousName,
    [Parameter(Mandatory=$true)][string]$PreviousHash
)
$ErrorActionPreference='Stop'
$root='C:/unitydev/voxel'
$base='C:/unitydev/voxel-checkpoints'
if($PreviousName -notmatch '^voxel-cadc-t3-stage17-phase-c-(prechange|hierarchy|neighbors|balance|player|integrated)-20261226$') {
    throw 'Invalid previous checkpoint name'
}
if((Get-FileHash "$base/$PreviousName/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $PreviousHash) {
    throw 'Previous checkpoint anchor mismatch'
}
$dest="$base/voxel-cadc-t3-stage17-phase-c-$Milestone-20261226"
if(Test-Path -LiteralPath $dest){throw 'Checkpoint already exists'}
$files=@(Get-ChildItem "$root/Assets/VoxelPlanetStage17","$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17" -Recurse -File -Force)
$files+=Get-Item "$root/Assets/VoxelPlanetStage17.meta"
[IO.Directory]::CreateDirectory($dest)|Out-Null
foreach($f in $files) {
    $rel=$f.FullName.Substring($root.Length+1); $target=Join-Path "$dest/payload" $rel
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))|Out-Null
    [IO.File]::Copy($f.FullName,$target,$false)
}
$info=@{phase="Phase C $Milestone"; previousCheckpoint=$PreviousName; previousManifestSHA256=$PreviousHash
    payloadFiles=$files.Count; payloadBytes=($files|Measure-Object Length -Sum).Sum}
[IO.File]::WriteAllText("$dest/CHECKPOINT_INFO.json",($info|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
$all=Get-ChildItem -LiteralPath $dest -Recurse -File -Force | Sort-Object FullName
$lines=foreach($f in $all) {
    $hash=(Get-FileHash -LiteralPath $f.FullName).Hash.ToLowerInvariant()
    "$hash  $($f.FullName.Substring($dest.Length+1).Replace('\','/'))"
}
[IO.File]::WriteAllLines("$dest/SHA256SUMS.txt",[string[]]$lines,[Text.UTF8Encoding]::new($false))
"Checkpoint=$dest PayloadFiles=$($files.Count) PayloadBytes=$($info.payloadBytes) Manifest=$((Get-FileHash "$dest/SHA256SUMS.txt").Hash.ToLowerInvariant())"
