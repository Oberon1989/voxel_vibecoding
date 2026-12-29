param(
    [string]$Project = 'C:/unitydev/voxel',
    [string]$Prechange = 'C:/unitydev/voxel-checkpoints/voxel-cadc-t3-stage17-phase-b-prechange-20261223'
)
$ErrorActionPreference = 'Stop'
if ((Get-FileHash "$Prechange/PROTECTED_PROJECT_SHA256SUMS.txt").Hash.ToLowerInvariant() -ne
    '649f19a42a7002124719808e5cbd9a560574c11ea08f4cb7655bb0075fec5ac6') {
    throw 'Protected inventory anchor mismatch'
}
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Tasks;
public static class Stage17BProtectedCheck {
    static string Hash(string path) {
        using(var stream=File.OpenRead(path)) using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    public static string[] Run(string project,string prechange) {
        var errors=new ConcurrentBag<string>();
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries=File.ReadAllLines(Path.Combine(prechange,"PROTECTED_PROJECT_SHA256SUMS.txt"));
        foreach(var line in entries) {
            string rel=line.Substring(66);
            if(!rel.StartsWith("payload/",StringComparison.Ordinal))throw new Exception("Invalid inventory");
            paths.Add(rel.Substring(8).Replace('\\','/'));
        }
        Parallel.ForEach(entries,new ParallelOptions { MaxDegreeOfParallelism=8 },line=>{
            string rel=line.Substring(74).Replace('\\','/');
            try { string p=Path.Combine(project,rel); if(!File.Exists(p)||Hash(p)!=line.Substring(0,64))errors.Add("changed: "+rel); }
            catch(Exception e) { errors.Add("read: "+rel+" "+e.Message); }
        });
        string stage17="Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/";
        string[] roots={"Assets","ProjectSettings","Packages","Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext"};
        foreach(string root in roots)foreach(string p in Directory.EnumerateFiles(Path.Combine(project,root),"*",SearchOption.AllDirectories)) {
            string rel=p.Substring(project.TrimEnd('/','\\').Length+1).Replace('\\','/');
            if(rel.StartsWith("Assets/VoxelPlanetStage17/",StringComparison.OrdinalIgnoreCase) ||
               rel.Equals("Assets/VoxelPlanetStage17.meta",StringComparison.OrdinalIgnoreCase) ||
               rel.StartsWith(stage17,StringComparison.OrdinalIgnoreCase))continue;
            if(!paths.Contains(rel))errors.Add("new: "+rel);
        }
        var sealedFiles=File.ReadAllLines(Path.Combine(prechange,"SHA256SUMS.txt"));
        var originalReports=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in sealedFiles) {
            string rel=line.Substring(66);
            if(!rel.StartsWith("payload/",StringComparison.Ordinal))continue;
            rel=rel.Substring(8);
            string src=Path.Combine(project,rel);
            try { if(!File.Exists(src)||Hash(src)!=line.Substring(0,64))errors.Add("prechange differs: "+rel); }
            catch(Exception e) { errors.Add("read: "+rel+" "+e.Message); }
            if(rel.StartsWith(stage17,StringComparison.OrdinalIgnoreCase))originalReports.Add(rel);
        }
        foreach(string p in Directory.EnumerateFiles(Path.Combine(project,stage17),"*",SearchOption.AllDirectories)) {
            string rel=p.Substring(project.TrimEnd('/','\\').Length+1).Replace('\\','/');
            if(!originalReports.Contains(rel) && !rel.StartsWith(stage17+"Stage17_PhaseB_",StringComparison.Ordinal))
                errors.Add("new stage17: "+rel);
        }
        var result=errors.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        result.Insert(0,"protected entries="+entries.Length+"; prechange entries="+sealedFiles.Length+"; errors="+result.Count);
        return result.ToArray();
    }
}
'@
$result=[Stage17BProtectedCheck]::Run($Project.TrimEnd('/','\'),$Prechange)
$result
if($result.Count -ne 1){exit 1}
