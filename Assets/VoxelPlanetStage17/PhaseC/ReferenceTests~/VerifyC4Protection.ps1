param([string]$Project='C:/unitydev/voxel',[string]$EvidencePath='')
$ErrorActionPreference='Stop'
$base='C:/unitydev/voxel-checkpoints'
$pre="$base/voxel-cadc-t3-stage17-phase-c4-prechange-20261226"
$b="$base/voxel-cadc-t3-stage17-phase-b-prechange-20261223"
foreach($a in @(
    "$pre/SHA256SUMS.txt=96ae1717f10c633f2366d3f6400948f839cc52478a310ed822707887fcf58264",
    "$b/SHA256SUMS.txt=11252a2a0ebd2551ed8b45dbd1402f3efc0aae848e7acbd2b5d61a96b7158889",
    "$b/PROTECTED_PROJECT_SHA256SUMS.txt=649f19a42a7002124719808e5cbd9a560574c11ea08f4cb7655bb0075fec5ac6")) {
    $path,$hash=$a.Split('=');if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -ne $hash){throw "Anchor mismatch $path"}
}
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Tasks;
public static class Stage17C4Protection {
    static string Hash(string path) {
        using(var s=File.OpenRead(path))using(var h=SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    static bool NewFile(string r) {
        string log="Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/Stage17_PhaseC4_";
        if(r.StartsWith(log,StringComparison.Ordinal))return true;
        if(r=="Assets/VoxelPlanetStage17/Scenes.meta" || r=="Assets/VoxelPlanetStage17/Scenes/VoxelPlanetStage17Demo.unity" ||
           r=="Assets/VoxelPlanetStage17/Scenes/VoxelPlanetStage17Demo.unity.meta")return true;
        string p="Assets/VoxelPlanetStage17/PhaseC/";
        if(!r.StartsWith(p,StringComparison.Ordinal))return false;
        string s=r.Substring(p.Length);
        return (s.StartsWith("Runtime/StageC4",StringComparison.Ordinal) || s.StartsWith("Resources/StageC4",StringComparison.Ordinal) ||
                s.StartsWith("Editor/StageCC4",StringComparison.Ordinal) || s.StartsWith("ReferenceTests~/",StringComparison.Ordinal) &&
                (s.EndsWith("/RunC4Isolated.ps1",StringComparison.Ordinal) || s.EndsWith("/VerifyC4Protection.ps1",StringComparison.Ordinal) ||
                 s.EndsWith("/VerifyC4Checkpoints.ps1",StringComparison.Ordinal) || s.EndsWith("/NewC4Checkpoint.ps1",StringComparison.Ordinal) ||
                 s.EndsWith("/RunC4Visual.ps1",StringComparison.Ordinal)));
    }
    public static string[] Check(string project,string b,string pre) {
        var old=File.ReadAllLines(Path.Combine(b,"PROTECTED_PROJECT_SHA256SUMS.txt"));
        var stage=File.ReadAllLines(Path.Combine(pre,"SHA256SUMS.txt"))
            .Where(s=>s.Substring(66).StartsWith("payload/",StringComparison.Ordinal)).ToArray();
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors=new ConcurrentBag<string>();
        foreach(var line in old.Concat(stage))known.Add(line.Substring(74).Replace('\\','/'));
        Parallel.ForEach(old.Concat(stage),new ParallelOptions{MaxDegreeOfParallelism=8},line=>{
            string r=line.Substring(74).Replace('\\','/');
            if(r=="Assets/VoxelPlanetStage17/PhaseC/Runtime/PlayerLodPolicy.cs")return;
            try {string f=Path.Combine(project,r);if(!File.Exists(f))errors.Add("missing: "+r);
                 else if(Hash(f)!=line.Substring(0,64))errors.Add("modified: "+r);}
            catch(Exception e){errors.Add("read: "+r+" "+e.Message);}
        });
        foreach(string root in new[]{"Assets","ProjectSettings","Packages","Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext"})
        foreach(string f in Directory.EnumerateFiles(Path.Combine(project,root),"*",SearchOption.AllDirectories)) {
            string r=f.Substring(project.TrimEnd('/','\\').Length+1).Replace('\\','/');
            if(!known.Contains(r) && !NewFile(r))errors.Add("unexpected: "+r);
        }
        var result=errors.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        result.Insert(0,"protectedEntries="+old.Length+" stage17Entries="+stage.Length+" errors="+result.Count);
        return result.ToArray();
    }
}
'@
$result=[Stage17C4Protection]::Check($Project.TrimEnd('/','\'),$b,$pre)
$result
if($EvidencePath){
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($result -join "`n"))
    $f=[IO.File]::Open($EvidencePath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$f.Write($bytes,0,$bytes.Length)}finally{$f.Dispose()}
}
if($result.Count -ne 1){throw 'Protected workspace discrepancy'}
