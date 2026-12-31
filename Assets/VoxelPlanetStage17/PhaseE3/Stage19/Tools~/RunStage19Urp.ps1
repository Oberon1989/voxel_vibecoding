param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Run,
    [string]$Project='C:/unitydev/voxel',
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.6.0f1/Editor/Unity.exe',
    [switch]$D3D12,
    [string]$ReuseTemp=''
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path $Project).Path
$version=(Get-Content "$root/ProjectSettings/ProjectVersion.txt" | Select-Object -First 1).Split(':')[1].Trim()
if($Unity -notlike "*$version*"){throw 'Unity version mismatch'}
$ev="$root/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage19/Evidence/$Run"
if(Test-Path -LiteralPath $ev){throw "Evidence already exists: $ev"}
[IO.Directory]::CreateDirectory($ev)|Out-Null
if($ReuseTemp -ne ''){
    $temp=$ReuseTemp
    Copy-Item "$root/Assets/VoxelPlanetStage17" "$temp/Assets" -Recurse -Force
}else{
    $temp=Join-Path ([IO.Path]::GetTempPath()) ('voxel-stage19-urp-'+[guid]::NewGuid().ToString('N'))
    foreach($d in @("$temp/Assets","$temp/ProjectSettings","$temp/Packages")){[IO.Directory]::CreateDirectory($d)|Out-Null}
    Copy-Item "$root/Assets/VoxelPlanetStage17" "$temp/Assets" -Recurse
    Copy-Item "$root/Assets/VoxelPlanetStage17.meta" "$temp/Assets/VoxelPlanetStage17.meta"
    Copy-Item "$root/Assets/Settings" "$temp/Assets/Settings" -Recurse
    if(Test-Path "$root/Assets/Settings.meta"){Copy-Item "$root/Assets/Settings.meta" "$temp/Assets/Settings.meta"}
    Copy-Item "$root/ProjectSettings/*" "$temp/ProjectSettings" -Recurse
    Copy-Item "$root/Packages/manifest.json" "$temp/Packages/manifest.json"
    if(Test-Path "$root/Packages/packages-lock.json"){Copy-Item "$root/Packages/packages-lock.json" "$temp/Packages/packages-lock.json"}
}
$force=@()
if($D3D12){$force=@('-force-d3d12')}
$argsList=@('-batchmode')+$force+@('-projectPath',('"' + $temp + '"'),
    '-executeMethod','VoxelPlanetStage17.PhaseE3.Editor.Stage19Runner.Run','-logFile',('"' + "$ev/editor.log" + '"'))
$oldRun=$env:STAGE19_RUN
try{
    $env:STAGE19_RUN=$Run
    $p=Start-Process -FilePath $Unity -ArgumentList $argsList -WindowStyle Hidden -PassThru
    $null=$p.Handle
    $receipt=@{pid=$p.Id;unity=$Unity;version=$version;project=$temp;arguments=($argsList -join ' ');
        startedUtc=[DateTime]::UtcNow.ToString('O');run=$Run;urp=$true;d3d12=[bool]$D3D12}
    $receipt|ConvertTo-Json|Set-Content "$ev/process-start.json"
    "Started $Run pid=$($p.Id) temp=$temp"
    $p.WaitForExit()
    $receipt.exitCode=$p.ExitCode;$receipt.finishedUtc=[DateTime]::UtcNow.ToString('O')
    $receipt|ConvertTo-Json|Set-Content "$ev/process-result.json"
    "$Run exit=$($p.ExitCode)"
}finally{$env:STAGE19_RUN=$oldRun}
