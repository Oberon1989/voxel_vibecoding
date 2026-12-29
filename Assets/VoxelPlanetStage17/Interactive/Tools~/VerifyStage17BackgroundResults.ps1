param([string[]]$Runs=@('background12','background13','background14'),
      [string]$Project='C:/unitydev/voxel')
$ErrorActionPreference='Stop'
$root="$Project/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/C4_InteractiveEvidence"
$reference=$null;$referencePath=$null;$results=@()
foreach($run in $Runs){
    if($run -notmatch '^[A-Za-z0-9_-]+$'){throw 'Invalid run ID'}
    $dir="$root/$run"
    $process=Get-Content "$dir/process-result.json" -Raw|ConvertFrom-Json
    $result=Get-Content "$dir/result.json" -Raw|ConvertFrom-Json
    if($process.exitCode -ne 0 -or !$result.passed -or !$result.refinementObserved -or !$result.coarseningObserved -or
       $result.gpu -notmatch 'AMD Radeon 780M' -or $result.api -ne 'Direct3D11'){throw "Failed process $run"}
    $samples=@(Get-Content "$dir/samples.jsonl"|ForEach-Object {$_|ConvertFrom-Json})
    $paths=@(Get-Content "$dir/camera-path.jsonl"|ForEach-Object {$_|ConvertFrom-Json})
    if($samples.Count -ne $paths.Count -or $samples.Count -ne $result.samples){throw "Sample count $run"}
    $tests=@($samples|ForEach-Object {$_.test}|Sort-Object -Unique)
    if(($tests -join '') -ne 'ABCDEFGHI'){throw "Missing tests $run"}
    $canonical=@();$pathCanonical=@();$peak=0L;$growth=0;$refine=0L;$coarsen=0L
    for($i=0;$i -lt $samples.Count;$i++){
        $s=$samples[$i];$p=$paths[$i]
        if($s.index -ne $i -or $s.waypoint -ne $p.waypoint -or $s.test -ne $p.test -or
           $s.treeErrors -or $s.validationErrors -or $s.selectionErrors -or
           $s.flags -ne 'tree=0,validation=0,selection=0,balanced=1,lod=0'){throw "Invalid sample $run $i"}
        $cam=('{0:R},{1:R},{2:R}' -f [double]$s.camera.x,[double]$s.camera.y,[double]$s.camera.z)
        $pub=('{0:R},{1:R},{2:R}' -f [double]$s.published.x,[double]$s.published.y,[double]$s.published.z)
        $pathCam=('{0:R},{1:R},{2:R}' -f [double]$p.camera.x,[double]$p.camera.y,[double]$p.camera.z)
        if($cam -ne $pub -or $cam -ne $pathCam){throw "Camera submission mismatch $run $i"}
        $volume=0L;$leaves=0L
        for($j=0;$j -lt 9;$j++){$w=1L -shl (8-$j);$n=[long]$s.levels[$j];$volume+=$n*$w*$w*$w;$leaves+=$n}
        if($volume -ne 8589934592L -or $leaves -ne $s.leaves){throw "Coverage mismatch $run $i"}
        $peak=[Math]::Max($peak,[long]$s.peakBytes);$growth+=$s.growths;$refine+=$s.refined;$coarsen+=$s.coarsened
        $canonical+=(@($s.test,$s.waypoint,$cam,$pub,$s.hash,($s.levels -join ','),$s.nodes,$s.leaves,
            ($s.neighborProbes -join ','),$s.balanceIterations,$s.refined,$s.coarsened,$s.nodeCapacity,
            $s.leafCapacity,$s.growths,$s.allocatedBytes,$s.usedBytes,$s.peakBytes,$s.flags) -join '|')
        $pathCanonical+=(@($p.test,$p.waypoint,$pathCam,$p.simulationSeconds) -join '|')
    }
    if(!$refine -or !$coarsen){throw "No refinement or coarsening $run"}
    $h=@($samples|Where-Object {$_.test -eq 'H'})
    if(!$h.Count -or @($h|Where-Object {$_.waypoint -ge ($result.points-6) -and $_.growths -gt 0}).Count){
        throw "Repeated route grew capacity $run"
    }
    if($null -eq $reference){$reference=$canonical;$referencePath=$pathCanonical}
    else{
        if($reference.Count -ne $canonical.Count){throw "Different sample count $run"}
        for($i=0;$i -lt $canonical.Count;$i++){
            if($reference[$i] -ne $canonical[$i] -or $referencePath[$i] -ne $pathCanonical[$i]){
                throw "Nondeterministic sample $run $i"
            }
        }
    }
    $png=@(Get-ChildItem -LiteralPath $dir -Filter 'render-*.png' -File)
    if($png.Count -lt 14){throw "Insufficient render evidence $run"}
    $results+= [pscustomobject]@{run=$run;processId=$process.pid;exitCode=$process.exitCode;
        samples=$samples.Count;waypoints=$result.points;peakBytes=$peak;growthEvents=$growth;
        refinementOperations=$refine;coarseningOperations=$coarsen;images=$png.Count}
}
$results|Format-Table -AutoSize
'All camera positions, leaf hashes, counts, balance probes, capacities and flags match.'
