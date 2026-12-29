param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$RunId,
    [string]$Project='C:/unitydev/voxel',
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path $Project).Path
$version=(Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-Object -First 1).Split(':')[1].Trim()
if($Unity -notlike "*$version*"){throw "Editor version does not match $version"}
if(!(Test-Path -LiteralPath $Unity -PathType Leaf)){throw "Editor missing: $Unity"}
$evidence="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/C4_InteractiveEvidence/$RunId"
if(Test-Path -LiteralPath $evidence){throw "Evidence already exists: $evidence"}
[IO.Directory]::CreateDirectory($evidence)|Out-Null
$temp=Join-Path ([IO.Path]::GetTempPath()) ('voxel-stage17-background-'+$RunId+'-'+[guid]::NewGuid().ToString('N'))
foreach($d in @("$temp/Assets","$temp/ProjectSettings","$temp/Packages")){[IO.Directory]::CreateDirectory($d)|Out-Null}
Copy-Item -LiteralPath "$root/Assets/VoxelPlanetStage17" -Destination "$temp/Assets" -Recurse
Copy-Item -LiteralPath "$root/Assets/VoxelPlanetStage17.meta" -Destination "$temp/Assets/VoxelPlanetStage17.meta"
Copy-Item -LiteralPath "$root/ProjectSettings/ProjectVersion.txt" -Destination "$temp/ProjectSettings/ProjectVersion.txt"
$manifest=@{dependencies=@{
    'com.unity.modules.imgui'='1.0.0';'com.unity.modules.jsonserialize'='1.0.0'
    'com.unity.modules.screencapture'='1.0.0';'com.unity.modules.physics'='1.0.0'
    'com.unity.modules.imageconversion'='1.0.0'
}}|ConvertTo-Json
[IO.File]::WriteAllText("$temp/Packages/manifest.json",$manifest,[Text.UTF8Encoding]::new($false))
$log="$evidence/editor.log"
$arguments=@('-batchmode','-force-d3d11','-projectPath',('"' + $temp + '"'),
    '-executeMethod','VoxelPlanetStage17.Interactive.Editor.Stage17BackgroundRunner.Run',
    '-logFile',('"' + $log + '"'))
$old=$env:STAGE17_INTERACTIVE_RUN
try{
    $env:STAGE17_INTERACTIVE_RUN=$RunId
    $process=Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $null=$process.Handle
    $receipt=[ordered]@{unity=$Unity;version=$version;project=$temp;pid=$process.Id;
        arguments=($arguments -join ' ');startedUtc=[DateTime]::UtcNow.ToString('O');log=$log;graphics='Direct3D11 requested';exitCode=$null}
    $receipt|ConvertTo-Json|Set-Content -LiteralPath "$evidence/process-start.json" -Encoding utf8
    "$RunId pid=$($process.Id) isolated=$temp"
    $process.WaitForExit()
    $receipt.exitCode=$process.ExitCode;$receipt['finishedUtc']=[DateTime]::UtcNow.ToString('O')
    $receipt|ConvertTo-Json|Set-Content -LiteralPath "$evidence/process-result.json" -Encoding utf8
    "$RunId exit=$($process.ExitCode)"
    if($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$evidence/result.json")){throw "Unity run failed; inspect $log"}
}finally{$env:STAGE17_INTERACTIVE_RUN=$old}
