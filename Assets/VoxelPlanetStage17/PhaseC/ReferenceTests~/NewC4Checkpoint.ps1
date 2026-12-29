param(
    [Parameter(Mandatory=$true)][ValidateSet('classification','refinement','hysteresis','movement','final')][string]$Milestone,
    [Parameter(Mandatory=$true)][ValidatePattern('^voxel-cadc-t3-stage17-phase-c4-[a-z0-9-]+$')][string]$Previous,
    [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-f]{64}$')][string]$PreviousHash
)
$ErrorActionPreference='Stop'
$root='C:/unitydev/voxel';$base='C:/unitydev/voxel-checkpoints'
if((Get-FileHash "$base/$Previous/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $PreviousHash){throw 'Previous anchor mismatch'}
$name="voxel-cadc-t3-stage17-phase-c4-$Milestone-20261226";$dest="$base/$name"
if(Test-Path -LiteralPath $dest){throw 'Checkpoint already exists'}
$files=@(Get-ChildItem -LiteralPath "$root/Assets/VoxelPlanetStage17","$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17" -Recurse -File -Force)+@(Get-Item "$root/Assets/VoxelPlanetStage17.meta")
[IO.Directory]::CreateDirectory($dest)|Out-Null;$bytes=0L
foreach($f in $files){
    $rel=$f.FullName.Substring($root.Length+1).Replace('\','/');$out="$dest/payload/$rel"
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($out))|Out-Null
    [IO.File]::Copy($f.FullName,$out,$false);$bytes+=$f.Length
}
$status=if($Milestone -in @('movement','final')){'BLOCKED_FULL_DOMAIN_CAPACITY'}else{'SCALED_TESTS_PASSED_FULL_DOMAIN_BLOCKED'}
$info=[ordered]@{checkpoint=$name;status=$status;previous=$Previous;previousManifestSHA256=$PreviousHash;payloadFiles=$files.Count;payloadBytes=$bytes}
[IO.File]::WriteAllText("$dest/CHECKPOINT_INFO.json",($info|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
$lines=@(Get-ChildItem -LiteralPath $dest -Recurse -File -Force | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant(),$_.FullName.Substring($dest.Length+1).Replace('\','/')
} | Sort-Object)
[IO.File]::WriteAllLines("$dest/SHA256SUMS.txt",[string[]]$lines,[Text.UTF8Encoding]::new($false))
"checkpoint=$name payloadFiles=$($files.Count) payloadBytes=$bytes manifest=$((Get-FileHash "$dest/SHA256SUMS.txt").Hash.ToLowerInvariant())"
