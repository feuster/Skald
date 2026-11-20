# Pixelprüfung des Journey-Rahmens im Skald-Fenster-Screenshot (Screenshot.png): meldet Lücken in den vier Rahmenlinien.
Add-Type -AssemblyName System.Drawing
& "$PSScriptRoot\Screenshot.exe" --title SkaldJourney --onlyfile | Out-Null
$bmp=[Drawing.Bitmap]::FromFile("$PSScriptRoot\Screenshot.png")
function Bright($x0,$x1,$y){ for($x=$x0;$x -le $x1;$x++){ $p=$bmp.GetPixel($x,$y); if(($p.R+$p.G+$p.B) -gt 300){ return $true } }; $false }
function BrightY($x,$y0,$y1){ for($y=$y0;$y -le $y1;$y++){ $p=$bmp.GetPixel($x,$y); if(($p.R+$p.G+$p.B) -gt 300){ return $true } }; $false }
function Gaps($vals,$name){ $g=@(); $s=$null; for($i=0;$i -lt $vals.Count;$i++){ if(-not $vals[$i].ok){ if($s -eq $null){$s=$vals[$i].pos}; $e=$vals[$i].pos } else { if($s -ne $null){ $g+="$s-$e"; $s=$null } } }; if($s -ne $null){ $g+="$s-$e" }; if($g.Count){ "$name Lücken: " + ($g -join ', ') } }
$out=@()
# linke Linie (x 17..23), y 62..797
$v=@(); for($y=62;$y -le 797;$y+=2){ $v+=[pscustomobject]@{pos=$y;ok=(Bright 17 23 $y)} }; $out+=Gaps $v 'links(y)'
# rechte Linie (x 1160..1170)
$v=@(); for($y=62;$y -le 797;$y+=2){ $v+=[pscustomobject]@{pos=$y;ok=(Bright 1160 1170 $y)} }; $out+=Gaps $v 'rechts(y)'
# obere Linie (y 56..64), x 25..1160, ohne Titel JOURNEY (x 560..630)
$v=@(); for($x=25;$x -le 1160;$x+=3){ if($x -ge 560 -and $x -le 632){continue}; $v+=[pscustomobject]@{pos=$x;ok=(BrightY $x 56 64)} }; $out+=Gaps $v 'oben(x)'
# untere Linie (y 794..802)
$v=@(); for($x=25;$x -le 1160;$x+=3){ $v+=[pscustomobject]@{pos=$x;ok=(BrightY $x 794 802)} }; $out+=Gaps $v 'unten(x)'
$bmp.Dispose()
if($out.Count -eq 0){ 'PIXEL-RAHMEN OK' } else { 'PIXEL-RAHMEN LÜCKEN'; $out }
