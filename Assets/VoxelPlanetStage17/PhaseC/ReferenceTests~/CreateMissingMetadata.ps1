$ErrorActionPreference='Stop'
$root=(Resolve-Path 'Assets/VoxelPlanetStage17/PhaseC').Path
$items=@(Get-Item $root)+@(Get-ChildItem $root -Recurse -Force | Where-Object {
    $_.FullName -notmatch '[/\\]ReferenceTests~([/\\]|$)' -and
    $_.Name -notlike '*.meta' -and ($_.PSIsContainer -or $_.Extension -in '.cs','.compute','.shader','.hlsl','.asmdef','.unity')
})
foreach($item in $items) {
    $path=$item.FullName+'.meta'
    if(Test-Path -LiteralPath $path){continue}
    $guid=[guid]::NewGuid().ToString('N')
    $folder=''
    if($item.PSIsContainer){$kind='DefaultImporter'; $folder="folderAsset: yes`n"}
    else {
        $kind=switch($item.Extension) {
            '.cs' {'MonoImporter'} '.compute' {'ComputeShaderImporter'} '.shader' {'ShaderImporter'}
            '.hlsl' {'ShaderIncludeImporter'} '.asmdef' {'AssemblyDefinitionImporter'} '.unity' {'DefaultImporter'}
        }
    }
    $content="fileFormatVersion: 2`nguid: $guid`n${folder}${kind}:`n  externalObjects: {}`n"
    if($kind -eq 'MonoImporter'){$content+="  serializedVersion: 2`n  defaultReferences: []`n  executionOrder: 0`n  icon: {instanceID: 0}`n"}
    $content+="  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes($content)
    $file=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$file.Write($bytes,0,$bytes.Length)}finally{$file.Dispose()}
}
