$ErrorActionPreference='Stop'
$base='C:/unitydev/voxel-checkpoints'
$checks=@(
    @('voxel-cadc-t3-stage15-final','bb500a282ff603762124a6a367cc817ce2d92804bf24d68d2562ad8071308cf6'),
    @('voxel-cadc-t3-stage16-final','2d3db41f4707615bd986400e39aaa3c077ba5e69923705dbd8abd50bdabebebb'),
    @('voxel-cadc-t3-stage17-final-20261223','b09b655f9e88137ab63dc84ab230b94348e3a6e437ce4b9b84624e2dc7f125c2'),
    @('voxel-cadc-t3-stage17-phase-b-prechange-20261223','11252a2a0ebd2551ed8b45dbd1402f3efc0aae848e7acbd2b5d61a96b7158889'),
    @('voxel-cadc-t3-stage17-phase-b-implementation-20261223','2cca3f1131528a71834a3b8ab512b055c2c5af11c9910e3d696d126edbfce282'),
    @('voxel-cadc-t3-stage17-phase-b-validated-final-20261223','c69ad2d948bf4bda5abaa61d719a01a109ac3c121060feb3b578b642658c6067'),
    @('voxel-cadc-t3-stage17-phase-c-prechange-20261226','6e451692dda349e5493eb9c0fad3067642ef121058e7c064b7ae65b49f3e884f'),
    @('voxel-cadc-t3-stage17-phase-c-hierarchy-20261226','7bd45e8a82f8af0da458cb902f85df529fe855dda7dbe0f86615968af118e501')
)
foreach($check in $checks) {
    $dir=Join-Path $base $check[0]
    if((Get-FileHash "$dir/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $check[1]){throw "Anchor mismatch $($check[0])"}
    $lines=Get-Content "$dir/SHA256SUMS.txt"; $bad=0
    foreach($line in $lines) {
        $p=Join-Path $dir $line.Substring(66)
        if(!(Test-Path -LiteralPath $p) -or (Get-FileHash -LiteralPath $p).Hash.ToLowerInvariant() -ne $line.Substring(0,64)){$bad++}
    }
    "$($check[0]) entries=$($lines.Count) missingOrMismatch=$bad"
    if($bad){exit 1}
}
