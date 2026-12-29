param([string[]]$Additional=@())
$ErrorActionPreference='Stop'
$checks=@(
 'voxel-cadc-t3-stage15-final=bb500a282ff603762124a6a367cc817ce2d92804bf24d68d2562ad8071308cf6',
 'voxel-cadc-t3-stage16-final=2d3db41f4707615bd986400e39aaa3c077ba5e69923705dbd8abd50bdabebebb',
 'voxel-cadc-t3-stage17-final-20261223=b09b655f9e88137ab63dc84ab230b94348e3a6e437ce4b9b84624e2dc7f125c2',
 'voxel-cadc-t3-stage17-phase-b-prechange-20261223=11252a2a0ebd2551ed8b45dbd1402f3efc0aae848e7acbd2b5d61a96b7158889',
 'voxel-cadc-t3-stage17-phase-b-implementation-20261223=2cca3f1131528a71834a3b8ab512b055c2c5af11c9910e3d696d126edbfce282',
 'voxel-cadc-t3-stage17-phase-b-validated-final-20261223=c69ad2d948bf4bda5abaa61d719a01a109ac3c121060feb3b578b642658c6067',
 'voxel-cadc-t3-stage17-phase-c-prechange-20261226=6e451692dda349e5493eb9c0fad3067642ef121058e7c064b7ae65b49f3e884f',
 'voxel-cadc-t3-stage17-phase-c-hierarchy-20261226=7bd45e8a82f8af0da458cb902f85df529fe855dda7dbe0f86615968af118e501',
 'voxel-cadc-t3-stage17-phase-c-neighbors-20261226=180eeaca83f985db69d127758cc154118e10e19a05b5d0b2617a8e66b900a71d',
 'voxel-cadc-t3-stage17-phase-c-balance-20261226=ab49ace55b6d1e7b96de2cb9fc6074b23b6259115508482eddf6140549181860',
 'voxel-cadc-t3-stage17-phase-c-blocked-regression-20261226=a034b84667b7f5cf6de31c48697117bfb8afc3a7fa937f320115fc7619317e71',
 'voxel-cadc-t3-stage17-phase-c3-recovery-prechange-20261226=286f3748cd7420f94de1f8cb4fe7d1746833c502e318aa6e5430371c44470092'
) + $Additional
foreach($check in $checks) {
    $name,$expected=$check.Split('=')
    if($name -notmatch '^[a-z0-9-]+$' -or $expected -notmatch '^[0-9a-f]{64}$'){throw 'Invalid checkpoint anchor'}
    $dir="C:/unitydev/voxel-checkpoints/$name"
    if((Get-FileHash "$dir/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $expected){throw "Manifest mismatch $name"}
    $known=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $lines=Get-Content "$dir/SHA256SUMS.txt";$bad=0
    foreach($line in $lines) {
        $rel=$line.Substring(66);[void]$known.Add($rel);$f=Join-Path $dir $rel
        if(!(Test-Path -LiteralPath $f) -or (Get-FileHash -LiteralPath $f).Hash.ToLowerInvariant() -ne $line.Substring(0,64)){$bad++}
    }
    $allowed=@('SHA256SUMS.txt')
    if($name -in @('voxel-cadc-t3-stage15-final','voxel-cadc-t3-stage16-final','voxel-cadc-t3-stage17-final-20261223')) {
        $allowed+=@('CHECKPOINT_SHA256.txt','CHECKPOINT_VERIFICATION.log','verification.json')
    }
    $extra=@(Get-ChildItem $dir -File -Recurse -Force|ForEach-Object {
        $_.FullName.Substring($dir.Length+1).Replace('\','/')
    }|Where-Object {!$known.Contains($_) -and $_ -notin $allowed})
    "$name entries=$($lines.Count) missingOrMismatch=$bad unexpected=$($extra.Count)"
    if($bad -or $extra.Count){$extra;exit 1}
}
