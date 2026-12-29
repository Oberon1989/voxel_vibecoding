param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$RunId,
    [string[]]$Suites=@('C1','C2','C3','Scan','Recovery','Limits','Movement'),
    [string]$Project='C:/unitydev/voxel',
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe'
)
$ErrorActionPreference='Stop'
$methods=@{
    C1='StageCC1Tests.Run'; C2='StageCC2Tests.Run'; C3='StageCC3Tests.Run'
    Scan='StageC3ScanTests.Run'; Recovery='StageC3RecoveryTests.Run'; Limits='StageC3RecoveryLimitsTests.Run'
    Movement='StageCC4MovementTests.Run'; Target='StageCC4MovementTests.RunTarget'
    Interior='StageCC4MovementTests.RunTargetInterior'; Diagonal='StageCC4MovementTests.RunTargetDiagonal'
}
$root=(Resolve-Path $Project).Path
$reports="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17"
foreach($suite in $Suites){
    if(!$methods.ContainsKey($suite)){throw "Unknown suite $suite"}
    foreach($ext in @('json','log')){if(Test-Path "$reports/Stage17_PhaseC4_${RunId}_${suite}.$ext"){throw 'Evidence already exists'}}
}
$temp=Join-Path ([IO.Path]::GetTempPath()) ('voxel-stage17-c4-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory("$temp/Assets")|Out-Null
[IO.Directory]::CreateDirectory("$temp/ProjectSettings")|Out-Null
[IO.Directory]::CreateDirectory("$temp/Packages")|Out-Null
Copy-Item -LiteralPath "$root/Assets/VoxelPlanetStage17" -Destination "$temp/Assets" -Recurse
Copy-Item -LiteralPath "$root/Assets/VoxelPlanetStage17.meta" -Destination "$temp/Assets/VoxelPlanetStage17.meta"
Copy-Item -LiteralPath "$root/ProjectSettings/ProjectVersion.txt" -Destination "$temp/ProjectSettings/ProjectVersion.txt"
[IO.File]::WriteAllText("$temp/Packages/manifest.json",'{"dependencies":{}}',[Text.UTF8Encoding]::new($false))
"Isolated Unity project: $temp"
$old=$env:STAGE17_PHASEC_TEST_RESULT
try {
    foreach($suite in $Suites){
        $json="$reports/Stage17_PhaseC4_${RunId}_${suite}.json"; $log="$reports/Stage17_PhaseC4_${RunId}_${suite}.log"
        $env:STAGE17_PHASEC_TEST_RESULT=$json
        $args=@('-batchmode','-force-d3d11','-projectPath',('"'+$temp+'"'),'-executeMethod',('VoxelPlanetStage17.PhaseC.'+$methods[$suite]),'-logFile',('"'+$log+'"'))
        $p=Start-Process -FilePath $Unity -ArgumentList $args -WindowStyle Hidden -Wait -PassThru
        if($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $json)){throw "Unity $suite failed, exit $($p.ExitCode). See $log"}
        $r=Get-Content -LiteralPath $json -Raw|ConvertFrom-Json
        if(!$r.passed -or $r.device -notmatch 'AMD Radeon 780M' -or $r.api -ne 'Direct3D11'){throw "Invalid $suite result. See $json"}
        if(Select-String -LiteralPath $log -Pattern 'Shader error in|thread sync operation|synchronization.*(warning|error)' -Quiet){throw "Shader error in $log"}
        "$suite PASS device=$($r.device) api=$($r.api)"
    }
} finally {$env:STAGE17_PHASEC_TEST_RESULT=$old}
