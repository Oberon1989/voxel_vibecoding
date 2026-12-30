param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Run,
    [ValidateSet('route','uniform','historical','density','cell','cube')][string]$Mode='route',
    [ValidateSet('pure','smooth')][string]$Surface='pure',
    [switch]$NoQefDiagnostics,
    [switch]$Full,
    [ValidateRange(2,8)][int]$QefDiv=2,
    [ValidateSet('baseline','B','D','E')][string]$Approach='baseline',
    [switch]$Continue,
    [string]$Project='C:/unitydev/voxel',
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path $Project).Path
$version=(Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-Object -First 1).Split(':')[1].Trim()
if($Unity -notlike "*$version*"){throw 'Unity version mismatch'}
$ev="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE3_Evidence/$Run"
if(Test-Path -LiteralPath $ev){throw "Evidence already exists: $ev"}
[IO.Directory]::CreateDirectory($ev)|Out-Null
$temp=Join-Path ([IO.Path]::GetTempPath()) ('voxel-stage17-phase-e1-'+[guid]::NewGuid().ToString('N'))
foreach($d in @("$temp/Assets","$temp/ProjectSettings","$temp/Packages")){[IO.Directory]::CreateDirectory($d)|Out-Null}
Copy-Item "$root/Assets/VoxelPlanetStage17" "$temp/Assets" -Recurse
Copy-Item "$root/Assets/VoxelPlanetStage17.meta" "$temp/Assets/VoxelPlanetStage17.meta"
Copy-Item "$root/ProjectSettings/ProjectVersion.txt" "$temp/ProjectSettings/ProjectVersion.txt"
$manifest=@{dependencies=@{
    'com.unity.modules.imgui'='1.0.0';'com.unity.modules.jsonserialize'='1.0.0'
    'com.unity.modules.physics'='1.0.0';'com.unity.modules.imageconversion'='1.0.0'
    'com.unity.modules.screencapture'='1.0.0'
}}|ConvertTo-Json
[IO.File]::WriteAllText("$temp/Packages/manifest.json",$manifest,[Text.UTF8Encoding]::new($false))
$argsList=@('-batchmode','-force-d3d11','-projectPath',('"' + $temp + '"'),
    '-executeMethod','VoxelPlanetStage17.PhaseE3.Editor.Stage17PhaseE3Runner.Run','-logFile',('"' + "$ev/editor.log" + '"'))
$oldRun=$env:STAGE17_PHASE_E3_RUN;$oldMode=$env:STAGE17_PHASE_E3_MODE;$oldFull=$env:STAGE17_PHASE_E3_FULL
$oldSmooth=$env:STAGE17_PHASE_E3_SMOOTH;$oldDiag=$env:STAGE17_PHASE_E3_QEFDIAG
$oldDiv=$env:STAGE17_PHASE_E3_QEFDIV;$oldCont=$env:STAGE17_PHASE_E3_CONTINUE;$oldApp=$env:STAGE17_PHASE_E3_APPROACH
try{
    $env:STAGE17_PHASE_E3_RUN=$Run;$env:STAGE17_PHASE_E3_MODE=$Mode;$env:STAGE17_PHASE_E3_FULL=if($Full){'1'}else{'0'}
    $env:STAGE17_PHASE_E3_SMOOTH=if($Surface -eq 'smooth'){'1'}else{'0'}
    $env:STAGE17_PHASE_E3_QEFDIAG=if($NoQefDiagnostics){'0'}else{'1'}
    $env:STAGE17_PHASE_E3_QEFDIV="$QefDiv"
    $env:STAGE17_PHASE_E3_CONTINUE=if($Continue){'1'}else{'0'}
    $env:STAGE17_PHASE_E3_APPROACH=$Approach
    $p=Start-Process -FilePath $Unity -ArgumentList $argsList -WindowStyle Hidden -PassThru
    $null=$p.Handle
    $receipt=@{pid=$p.Id;unity=$Unity;version=$version;project=$temp;arguments=($argsList -join ' ');
        startedUtc=[DateTime]::UtcNow.ToString('O');mode=$Mode;surface=$Surface;qefDiagnostics=(-not [bool]$NoQefDiagnostics);full=[bool]$Full;qefDiv=$QefDiv;approach=$Approach;continueOnFailure=[bool]$Continue}
    $receipt|ConvertTo-Json|Set-Content "$ev/process-start.json"
    "Started $Run mode=$Mode surface=$Surface pid=$($p.Id) temp=$temp"
    $p.WaitForExit()
    $receipt.exitCode=$p.ExitCode;$receipt.finishedUtc=[DateTime]::UtcNow.ToString('O')
    $receipt|ConvertTo-Json|Set-Content "$ev/process-result.json"
    "$Run exit=$($p.ExitCode)"
}finally{$env:STAGE17_PHASE_E3_RUN=$oldRun;$env:STAGE17_PHASE_E3_MODE=$oldMode;$env:STAGE17_PHASE_E3_FULL=$oldFull;$env:STAGE17_PHASE_E3_SMOOTH=$oldSmooth;$env:STAGE17_PHASE_E3_QEFDIAG=$oldDiag;$env:STAGE17_PHASE_E3_QEFDIV=$oldDiv;$env:STAGE17_PHASE_E3_CONTINUE=$oldCont;$env:STAGE17_PHASE_E3_APPROACH=$oldApp}
