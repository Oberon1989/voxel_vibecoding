param([string]$Project='C:/unitydev/voxel',[string]$EvidencePath='')
$ErrorActionPreference='Stop'
$base='C:/unitydev/voxel-checkpoints'
$b=Join-Path $base 'voxel-cadc-t3-stage17-phase-b-prechange-20261223'
$c=Join-Path $base 'voxel-cadc-t3-stage17-phase-c-prechange-20261226'
if((Get-FileHash "$b/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne
   '11252a2a0ebd2551ed8b45dbd1402f3efc0aae848e7acbd2b5d61a96b7158889') { throw 'Phase B prechange anchor mismatch' }
if((Get-FileHash "$b/PROTECTED_PROJECT_SHA256SUMS.txt").Hash.ToLowerInvariant() -ne
   '649f19a42a7002124719808e5cbd9a560574c11ea08f4cb7655bb0075fec5ac6') { throw 'Protected inventory anchor mismatch' }
if((Get-FileHash "$c/SHA256SUMS.txt").Hash.ToLowerInvariant() -ne
   '6e451692dda349e5493eb9c0fad3067642ef121058e7c064b7ae65b49f3e884f') { throw 'Phase C prechange anchor mismatch' }
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Tasks;
public static class Stage17CProtection {
    static string Hash(string path) {
        using(var s=File.OpenRead(path))using(var h=SHA256.Create())
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    public static string[] Check(string project,string b,string c) {
        var errors=new ConcurrentBag<string>();
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var old=File.ReadAllLines(Path.Combine(b,"PROTECTED_PROJECT_SHA256SUMS.txt"));
        var stage=File.ReadAllLines(Path.Combine(c,"SHA256SUMS.txt"))
            .Where(s=>s.Substring(66).StartsWith("payload/",StringComparison.Ordinal)).ToArray();
        foreach(var line in old.Concat(stage))known.Add(line.Substring(74).Replace('\\','/'));
        Parallel.ForEach(old.Concat(stage),new ParallelOptions { MaxDegreeOfParallelism=8 },line=>{
            string rel=line.Substring(74).Replace('\\','/');
            try {
                string path=Path.Combine(project,rel);
                if(!File.Exists(path))errors.Add("missing: "+rel);
                else if(Hash(path)!=line.Substring(0,64))errors.Add("modified: "+rel);
            } catch(Exception e) { errors.Add("read: "+rel+" "+e.Message); }
        });
        string report="Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/";
        string[] roots={"Assets","ProjectSettings","Packages","Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext"};
        foreach(string root in roots)foreach(string path in Directory.EnumerateFiles(Path.Combine(project,root),"*",SearchOption.AllDirectories)) {
            string rel=path.Substring(project.TrimEnd('/','\\').Length+1).Replace('\\','/');
            if(rel.StartsWith("Assets/VoxelPlanetStage17/PhaseC/",StringComparison.OrdinalIgnoreCase) ||
               rel.Equals("Assets/VoxelPlanetStage17/PhaseC.meta",StringComparison.OrdinalIgnoreCase) ||
               rel.StartsWith(report+"Stage17_PhaseC_",StringComparison.Ordinal))continue;
            if(!known.Contains(rel))errors.Add("unexpected: "+rel);
        }
        var result=errors.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        result.Insert(0,"protectedEntries="+old.Length+"; stage17Entries="+stage.Length+"; errors="+result.Count);
        return result.ToArray();
    }
}
'@
$result=[Stage17CProtection]::Check($Project.TrimEnd('/','\'),$b,$c)
$result
if($EvidencePath) {
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($result -join "`n"))
    $f=[IO.File]::Open($EvidencePath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try { $f.Write($bytes,0,$bytes.Length) } finally { $f.Dispose() }
}
if($result.Count -ne 1){exit 1}
