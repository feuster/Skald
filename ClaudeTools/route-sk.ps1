param([string[]]$Cmds,[string]$Out,[int]$Start=1)
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
function S($x){ $t=New-Object Net.Sockets.TcpClient('localhost',5199); $s=$t.GetStream(); $b=[Text.Encoding]::UTF8.GetBytes($x+"`n"); $s.Write($b,0,$b.Length); $r=New-Object byte[] 64; try{[void]$s.Read($r,0,64)}catch{}; $t.Close(); Start-Sleep -Milliseconds 1100 }
$dirs='n','s','e','w','ne','nw','se','sw','u','d','up','down'
$i=$Start
foreach($c in $Cmds){ S $c; if($dirs -contains $c){ S 'look'; Start-Sleep 1; & C:\AI\Skald\ClaudeTools\Screenshot.exe --title pwsh ("{0}\{1:00}_{2}.png" -f $Out,$i,$c) | Out-Null; $i++ } }
