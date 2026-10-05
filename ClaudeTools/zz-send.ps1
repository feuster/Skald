param([string[]]$Cmds,[string]$Shot="")
foreach($c in $Cmds){ $t=New-Object Net.Sockets.TcpClient('localhost',5199); $s=$t.GetStream(); $b=[Text.Encoding]::UTF8.GetBytes($c+"`n"); $s.Write($b,0,$b.Length); $r=New-Object byte[] 64; $s.ReadTimeout=3000; try{[void]$s.Read($r,0,64)}catch{}; $t.Close(); Start-Sleep -Milliseconds 700 }
if($Shot){ Start-Sleep 1; & C:\AI\Skald\ClaudeTools\Screenshot.exe --title "pwsh" $Shot }
