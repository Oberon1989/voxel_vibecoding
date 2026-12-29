param([string]$Project='C:/unitydev/voxel',[string]$EvidencePath='')
$ErrorActionPreference='Stop'
$base='C:/unitydev/voxel-checkpoints'
$pre="$base/voxel-cadc-t3-stage17-c4-background-prechange-20261226"
$b="$base/voxel-cadc-t3-stage17-phase-b-prechange-20261223"
foreach($anchor in @(
    "$pre/SHA256SUMS.txt=f9d4b1d0ae3c5b7db6eff50ddd1e6e7571d2943745ea1194cb1973f88222326d",
    "$b/PROTECTED_PROJECT_SHA256SUMS.txt=649f19a42a7002124719808e5cbd9a560574c11ea08f4cb7655bb0075fec5ac6",
    "$base/voxel-cadc-t3-stage17-c4-dynamic-capacity-final-20261226/SHA256SUMS.txt=177a9d0c3dd60bedfde3364af6554e21a9971d60a2c4845860f1470b81285f79")){
    $path,$hash=$anchor.Split('=')
    if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -ne $hash){throw "Anchor mismatch $path"}
}
Add-Type -TypeDefinition @'
using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Collections.Concurrent;
using System.Security.Cryptography;using System.Threading.Tasks;
public static class Stage17BackgroundProtection {
    static string H(string p){using(var f=File.OpenRead(p))using(var h=SHA256.Create())
        return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
    static bool Allowed(string r){
        if(r.StartsWith("Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/C4_InteractiveEvidence/") ||
           r.StartsWith("Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage17/Stage17_PhaseC4_BackgroundUnity_"))return true;
        const string prefix="Assets/VoxelPlanetStage17/Interactive/";
        if(!r.StartsWith(prefix,StringComparison.Ordinal))return false;
        string s=r.Substring(prefix.Length);
        return s=="Stage17BackgroundAudit.cs" || s=="Stage17BackgroundAudit.cs.meta" ||
               s=="Editor.meta" || s=="Editor/Stage17BackgroundRunner.cs" || s=="Editor/Stage17BackgroundRunner.cs.meta" ||
               s=="Editor/VoxelPlanetStage17.Interactive.Editor.asmdef" || s=="Editor/VoxelPlanetStage17.Interactive.Editor.asmdef.meta" ||
               s=="Tools~/RunStage17Background.ps1" || s=="Tools~/VerifyStage17BackgroundResults.ps1" ||
               s=="Tools~/VerifyStage17BackgroundProtection.ps1" || s=="Tools~/NewStage17BackgroundCheckpoint.ps1" ||
               s=="Tools~/VerifyStage17BackgroundCheckpoint.ps1" || s=="Tools~/WriteStage17BackgroundReports.ps1";
    }
    static bool ChangedDemo(string r){
        return r=="Assets/VoxelPlanetStage17/Interactive/Stage17InteractiveDemo.cs" ||
               r=="Assets/VoxelPlanetStage17/Interactive/Resources/Stage17InteractiveView.compute" ||
               r=="Assets/VoxelPlanetStage17/Interactive/Resources/Stage17InteractiveCells.shader";
    }
    public static string[] Check(string root,string pre,string b){
        var old=File.ReadAllLines(b+"/PROTECTED_PROJECT_SHA256SUMS.txt");
        var manifest=File.ReadAllLines(pre+"/SHA256SUMS.txt");
        var stage=manifest.Where(x=>x.Substring(66).StartsWith("payload/")).ToArray();
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors=new ConcurrentBag<string>();
        foreach(var l in old.Concat(stage))known.Add(l.Substring(74).Replace('\\','/'));
        Parallel.ForEach(manifest,new ParallelOptions{MaxDegreeOfParallelism=8},l=>{
            string r=l.Substring(66);string f=pre+"/"+r;
            try{if(!File.Exists(f)||H(f)!=l.Substring(0,64))errors.Add("checkpoint "+r);}
            catch(Exception e){errors.Add(r+" "+e.Message);}
        });
        var manifestSet=new HashSet<string>(manifest.Select(l=>l.Substring(66)),StringComparer.OrdinalIgnoreCase);
        foreach(string f in Directory.EnumerateFiles(pre,"*",SearchOption.AllDirectories)){
            string r=f.Substring(pre.Length+1).Replace('\\','/');
            if(r!="SHA256SUMS.txt"&&!manifestSet.Contains(r))errors.Add("checkpoint unexpected "+r);
        }
        Parallel.ForEach(old.Concat(stage),new ParallelOptions{MaxDegreeOfParallelism=8},l=>{
            string r=l.Substring(74).Replace('\\','/');if(ChangedDemo(r))return;
            try{if(!File.Exists(root+"/"+r)||H(root+"/"+r)!=l.Substring(0,64))errors.Add("protected "+r);}
            catch(Exception e){errors.Add(r+" "+e.Message);}
        });
        int extra=0;
        foreach(string dir in new[]{"Assets","ProjectSettings","Packages","Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext"})
        foreach(string f in Directory.EnumerateFiles(root+"/"+dir,"*",SearchOption.AllDirectories)){
            string r=f.Substring(root.Length+1).Replace('\\','/');if(known.Contains(r))continue;
            if(Allowed(r))extra++;else errors.Add("unexpected "+r);
        }
        var result=errors.OrderBy(x=>x).ToList();
        result.Insert(0,"protected="+old.Length+" stage17="+stage.Length+" authorizedDemoFiles=3 newFiles="+extra+" errors="+result.Count);
        return result.ToArray();
    }
}
'@
$result=[Stage17BackgroundProtection]::Check($Project.TrimEnd('/','\'),$pre,$b)
$result
if($EvidencePath){
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($result -join "`n"))
    $stream=[IO.File]::Open($EvidencePath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
}
if($result.Count -ne 1){throw 'Protected file discrepancy'}
