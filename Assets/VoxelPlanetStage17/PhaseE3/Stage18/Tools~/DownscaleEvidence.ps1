param([string]$Dir,[string]$OutDir,[int]$Width=960)
Add-Type -AssemblyName System.Drawing
[IO.Directory]::CreateDirectory($OutDir)|Out-Null
Get-ChildItem -LiteralPath $Dir -Filter '*.png' | ForEach-Object {
    $src=[System.Drawing.Image]::FromFile($_.FullName)
    $h=[int]([math]::Round($src.Height*$Width/$src.Width))
    $dst=New-Object System.Drawing.Bitmap $Width,$h
    $g=[System.Drawing.Graphics]::FromImage($dst)
    $g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($src,0,0,$Width,$h)
    $g.Dispose()
    if($_.Length -gt 650KB){
        $dst.Save((Join-Path $OutDir $_.Name),[System.Drawing.Imaging.ImageFormat]::Png)
    }
    $dst.Dispose();$src.Dispose()
}
