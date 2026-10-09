param([string]$Dir,[string]$Pattern='*.png',[string]$Out)
Add-Type -AssemblyName System.Drawing
$f=Get-ChildItem $Dir -Filter $Pattern | sort Name; $tw=446;$th=251;$cols=3;$rows=[Math]::Ceiling($f.Count/$cols)
$bmp=New-Object Drawing.Bitmap ($tw*$cols),($th*$rows); $g=[Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode='HighQualityBicubic'
for($k=0;$k -lt $f.Count;$k++){ $im=[Drawing.Image]::FromFile($f[$k].FullName); $g.DrawImage($im,($k%$cols)*$tw,[Math]::Floor($k/$cols)*$th,$tw,$th); $im.Dispose() }
$bmp.Save($Out); $g.Dispose(); $bmp.Dispose()
