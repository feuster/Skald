param([string]$Cmds,[string]$Log='C:\AI\Skald\run.log')
$ErrorActionPreference='Continue'
function Cmd($x){ $t=New-Object Net.Sockets.TcpClient('localhost',5199); $s=$t.GetStream(); $b=[Text.Encoding]::UTF8.GetBytes($x+"`n"); $s.Write($b,0,$b.Length); $r=New-Object byte[] 64; try{[void]$s.Read($r,0,64)}catch{}; $t.Close() }
function Dump{ try{ $t=New-Object Net.Sockets.TcpClient('localhost',5199); $s=$t.GetStream(); $b=[Text.Encoding]::UTF8.GetBytes("SCREENDUMP`n"); $s.Write($b,0,$b.Length); Start-Sleep -Milliseconds 700; $r=New-Object byte[] 9000; $n=$s.Read($r,0,9000); $t.Close(); [Text.Encoding]::UTF8.GetString($r,0,$n) -split "`n" | ?{$_.Trim()} }catch{ @() } }
function Stable{ $prev=$null; $same=0; for($i=0;$i -lt 25;$i++){ Start-Sleep -Milliseconds 600; $d=Dump; $j=($d | select -Skip 1) -join "`n"; if($j -eq $prev){ $same++; if($same -ge 3){ return $d } } else { $same=0 }; $prev=$j }; return $d }
foreach($c in ($Cmds -split ';;')){
  Cmd $c; $d=Stable; $j=$d -join ' '
  "$(Get-Date -f HH:mm:ss) [$c] -> $($d[0].Trim().Substring(0,[Math]::Min(30,$d[0].Trim().Length)))" | Add-Content $Log
  if($j -match 'You have died|RESTART, RESTORE'){ "DIED after $c" | Add-Content $Log; break }
  if($j -match 'wearing a red clown nose|clown nose that'){ Cmd 'remove nose'; Stable | Out-Null; Cmd 'drop nose'; Stable | Out-Null; "nose removed" | Add-Content $Log }
}
"DONE" | Add-Content $Log

