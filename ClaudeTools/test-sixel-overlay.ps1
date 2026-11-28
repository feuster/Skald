$Host.UI.RawUI.WindowTitle='SixelTest'
$e=[char]27
Write-Host -NoNewline "$e[2J$e[H"
for($r=0;$r -lt 14;$r++){ Write-Host ("text text text text text text text text text text text text " + $r) }
function Sixel($col,$row,$wpx,$hpx,$data){ [Console]::Out.Write("$e[$($row+1);$($col+1)H${e}P0;1;q`"1;1;$wpx;$hpx#1;2;100;0;0#1$data${e}\"); [Console]::Out.Flush() }
$v=''; for($i=0;$i -lt 27;$i++){ $v += '!4?~!5?-' }
Sixel 20 2 10 160 $v
Sixel 25 11 200 6 '!200G'
Sixel 25 13 200 24 '!200?-!200G-!200?-!200?'
[Console]::Out.Write("$e[16;1H")
Start-Sleep 120
