param([Parameter(Mandatory=$true)][string]$Name,[Parameter(Mandatory=$true)][string]$Hash,[switch]$CompareProject)
$ErrorActionPreference='Stop'
if($Name -notmatch '^voxel-cadc-t3-stage17-phase-c-(prechange|hierarchy|neighbors|balance|player|integrated)-20261226$'){
    throw 'Invalid checkpoint name'
}
$dir="C:/unitydev/voxel-checkpoints/$Name"
if((Get-FileHash "$dir/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $Hash){throw 'Manifest anchor mismatch'}
$known=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$lines=Get-Content "$dir/SHA256SUMS.txt"
$missing=0; $mismatch=0; $payloadCount=0; [long]$payloadBytes=0
foreach($line in $lines) {
    $expected=$line.Substring(0,64); $rel=$line.Substring(66); [void]$known.Add($rel)
    $file=Join-Path $dir $rel
    if(!(Test-Path -LiteralPath $file)){$missing++;continue}
    if((Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant() -ne $expected){$mismatch++}
    if($rel.StartsWith('payload/')) {
        $payloadCount++; $payloadBytes+=(Get-Item -LiteralPath $file).Length
        if($CompareProject) {
            $source='C:/unitydev/voxel/'+$rel.Substring(8)
            if(!(Test-Path -LiteralPath $source)){$missing++}
            elseif((Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant() -ne $expected){$mismatch++}
        }
    }
}
$unexpected=@(Get-ChildItem $dir -File -Recurse -Force | ForEach-Object {
    $_.FullName.Substring($dir.Length+1).Replace('\','/')
} | Where-Object {$_ -ne 'SHA256SUMS.txt' -and !$known.Contains($_)})
"Checkpoint=$Name PayloadFiles=$payloadCount PayloadBytes=$payloadBytes Missing=$missing Unexpected=$($unexpected.Count) HashMismatch=$mismatch Manifest=$Hash"
if($missing -or $mismatch -or $unexpected.Count){exit 1}
