param([string]$Project='C:/unitydev/voxel',[string]$EvidencePath='')
$ErrorActionPreference='Stop'
$base='C:/unitydev/voxel-checkpoints'
$pre="$base/voxel-cadc-t3-stage17-c4-dynamic-capacity-prechange-20261226"
$b="$base/voxel-cadc-t3-stage17-phase-b-prechange-20261223"
foreach($a in @(
    "$pre/SHA256SUMS.txt=b172386a87820814db5a7f28f5792fd8b6938098afaecee53ab221c09e6e0146",
    "$b/SHA256SUMS.txt=11252a2a0ebd2551ed8b45dbd1402f3efc0aae848e7acbd2b5d61a96b7158889",
    "$b/PROTECTED_PROJECT_SHA256SUMS.txt=649f19a42a7002124719808e5cbd9a560574c11ea08f4cb7655bb0075fec5ac6")){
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
public static class Stage17C4DynamicProtection {
    static string Hash(string path){using(var s=File.OpenRead(path))using(var h=SHA256.Create())
        return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
    static bool NewFile(string r){
        if(r.StartsWith("Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/Stage17_PhaseC4_DynamicCapacity_",StringComparison.Ordinal))return true;
        string prefix="Assets/VoxelPlanetStage17/PhaseC/";
        if(!r.StartsWith(prefix,StringComparison.Ordinal))return false;
        string s=r.Substring(prefix.Length);
        if(s=="Runtime/StageC4DynamicCapacity.cs" || s=="Runtime/StageC4DynamicCapacity.cs.meta" ||
           s=="Editor/StageC4DynamicCapacityTests.cs" || s=="Editor/StageC4DynamicCapacityTests.cs.meta")return true;
        foreach(string n in new[]{"Hierarchy","Neighbors","Leaves","Stats","Validation"})
            if(s=="Resources/StageC4Dynamic"+n+".compute" || s=="Resources/StageC4Dynamic"+n+".compute.meta")return true;
        foreach(string n in new[]{"GenerateC4DynamicShaders.ps1","RunC4DynamicIsolated.ps1","VerifyC4DynamicProtection.ps1",
                                "VerifyC4DynamicCheckpoints.ps1","NewC4DynamicCheckpoint.ps1"})
            if(s=="ReferenceTests~/"+n)return true;
        return false;
    }
    public static string[] Check(string project,string b,string pre){
        var old=File.ReadAllLines(Path.Combine(b,"PROTECTED_PROJECT_SHA256SUMS.txt"));
        var stage=File.ReadAllLines(Path.Combine(pre,"SHA256SUMS.txt"))
            .Where(s=>s.Substring(66).StartsWith("payload/",StringComparison.Ordinal)).ToArray();
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors=new ConcurrentBag<string>();
        foreach(var line in old.Concat(stage))known.Add(line.Substring(74).Replace('\\','/'));
        Parallel.ForEach(old.Concat(stage),new ParallelOptions{MaxDegreeOfParallelism=8},line=>{
            string rel=line.Substring(74).Replace('\\','/');
            try{string f=Path.Combine(project,rel);if(!File.Exists(f))errors.Add("missing: "+rel);
                else if(Hash(f)!=line.Substring(0,64))errors.Add("modified: "+rel);}
            catch(Exception e){errors.Add("read: "+rel+" "+e.Message);}
        });
        foreach(string root in new[]{"Assets","ProjectSettings","Packages","Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext"})
        foreach(string f in Directory.EnumerateFiles(Path.Combine(project,root),"*",SearchOption.AllDirectories)){
            string r=f.Substring(project.TrimEnd('/','\\').Length+1).Replace('\\','/');
            if(!known.Contains(r) && !NewFile(r))errors.Add("unexpected: "+r);
        }
        var result=errors.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        result.Insert(0,"protectedEntries="+old.Length+" stage17Entries="+stage.Length+" errors="+result.Count);
        return result.ToArray();
    }
}
'@
$result=[Stage17C4DynamicProtection]::Check($Project.TrimEnd('/','\'),$b,$pre);$result
if($EvidencePath){
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($result -join "`n"))
    $f=[IO.File]::Open($EvidencePath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$f.Write($bytes,0,$bytes.Length)}finally{$f.Dispose()}
}
if($result.Count -ne 1){throw 'Protected workspace discrepancy'}
