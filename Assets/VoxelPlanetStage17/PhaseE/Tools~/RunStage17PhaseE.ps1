param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Run,
    [ValidateSet('route','uniform')][string]$Mode='route',
    [switch]$Full,
    [string]$Project='C:/unitydev/voxel',
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path $Project).Path
$version=(Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-Object -First 1).Split(':')[1].Trim()
if($Unity -notlike "*$version*"){throw 'Unity version mismatch'}
$ev="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/PhaseE_Evidence/$Run"
if(Test-Path -LiteralPath $ev){throw "Evidence already exists: $ev"}
[IO.Directory]::CreateDirectory($ev)|Out-Null
$temp=Join-Path ([IO.Path]::GetTempPath()) ('voxel-stage17-phase-e-'+[guid]::NewGuid().ToString('N'))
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
    '-executeMethod','VoxelPlanetStage17.PhaseE.Editor.Stage17PhaseERunner.Run','-logFile',('"' + "$ev/editor.log" + '"'))
$oldRun=$env:STAGE17_PHASE_E_RUN;$oldMode=$env:STAGE17_PHASE_E_MODE;$oldFull=$env:STAGE17_PHASE_E_FULL
try{
    $env:STAGE17_PHASE_E_RUN=$Run;$env:STAGE17_PHASE_E_MODE=$Mode;$env:STAGE17_PHASE_E_FULL=if($Full){'1'}else{'0'}
    $p=Start-Process -FilePath $Unity -ArgumentList $argsList -WindowStyle Hidden -PassThru
    $null=$p.Handle
    $receipt=@{pid=$p.Id;unity=$Unity;version=$version;project=$temp;arguments=($argsList -join ' ');
        startedUtc=[DateTime]::UtcNow.ToString('O');mode=$Mode;full=[bool]$Full}
    $receipt|ConvertTo-Json|Set-Content "$ev/process-start.json"
    "Started $Run mode=$Mode pid=$($p.Id) temp=$temp"
    $p.WaitForExit()
    $receipt.exitCode=$p.ExitCode;$receipt.finishedUtc=[DateTime]::UtcNow.ToString('O')
    $receipt|ConvertTo-Json|Set-Content "$ev/process-result.json"
    "$Run exit=$($p.ExitCode)"
}finally{$env:STAGE17_PHASE_E_RUN=$oldRun;$env:STAGE17_PHASE_E_MODE=$oldMode;$env:STAGE17_PHASE_E_FULL=$oldFull}
