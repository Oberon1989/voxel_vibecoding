param([Parameter(Mandatory=$true)][string[]]$Anchors)
$ErrorActionPreference='Stop';$base='C:/unitydev/voxel-checkpoints'
foreach($anchor in $Anchors){
    $name,$expected=$anchor.Split('=')
    if($name -notmatch '^voxel-cadc-t3-stage17-c4-dynamic-capacity-[a-z0-9-]+$' -or $expected -notmatch '^[0-9a-f]{64}$'){throw 'Invalid anchor'}
    $dir="$base/$name"
    if((Get-FileHash -LiteralPath "$dir/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne $expected){throw "Manifest mismatch $name"}
    $known=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $missing=0;$bad=0;$bytes=0L;$files=0
    foreach($line in Get-Content -LiteralPath "$dir/SHA256SUMS.txt"){
        $rel=$line.Substring(66)
        if(!$known.Add($rel) -or $rel -match '(^/|\.\.)'){throw 'Invalid manifest entry'}
        $file="$dir/$rel"
        if(!(Test-Path -LiteralPath $file -PathType Leaf)){$missing++;continue}
        if((Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant() -ne $line.Substring(0,64)){$bad++}
        if($rel.StartsWith('payload/')){$files++;$bytes+=(Get-Item -LiteralPath $file).Length}
    }
    $extra=@(Get-ChildItem -LiteralPath $dir -Recurse -File -Force|ForEach-Object {
        $_.FullName.Substring($dir.Length+1).Replace('\','/')
    }|Where-Object {!$known.Contains($_) -and $_ -ne 'SHA256SUMS.txt'})
    $info=Get-Content -LiteralPath "$dir/CHECKPOINT_INFO.json" -Raw|ConvertFrom-Json
    if($files -ne $info.payloadFiles -or $bytes -ne $info.payloadBytes){throw 'Payload totals mismatch'}
    "$name files=$files bytes=$bytes missing=$missing unexpected=$($extra.Count) mismatches=$bad"
    if($missing -or $bad -or $extra.Count){throw 'Checkpoint verification failed'}
}
