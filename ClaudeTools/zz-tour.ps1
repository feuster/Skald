param([string[]]$Cmds,[string]$Dir,[int]$Start=1)
New-Item -ItemType Directory -Force $Dir | Out-Null
$i=$Start
foreach($c in $Cmds){ & C:\AI\Skald\ClaudeTools\zz-send.ps1 -Cmds @($c) -Shot ("{0}\sk_{1:00}.png" -f $Dir,$i); $i++ }
