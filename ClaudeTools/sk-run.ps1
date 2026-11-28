param([int]$From=1,[int]$To=152,[double]$Wait=0.9,[string]$Progress='C:\ai\Skald\ClaudeTools\sk-progress.txt')
function SK($t,$wait){$c=New-Object Net.Sockets.TcpClient('localhost',5199);$s=$c.GetStream();$w=New-Object IO.StreamWriter($s);$w.AutoFlush=$true;$r=New-Object IO.StreamReader($s);$c.ReceiveTimeout=8000;$w.WriteLine($t);try{$null=$r.ReadLine()}catch{};$c.Close();Start-Sleep -Seconds $wait}
$c=Get-Content C:\ai\Skald\sherlock-cmds.txt | ?{ $_ -ne '' -and $_[0] -ne '#' }
if($From -eq 1){ SK "KEY:`r" 1.5 }
for($i=$From;$i -le [Math]::Min($To,$c.Count);$i++){
  $x=$c[$i-1]
  if($x.StartsWith('@')){ Set-Content $Progress "STOP bei Zeile $i : $x"; return }
  Set-Content $Progress "Zeile $i : $x"
  if($x.StartsWith('!')){ SK ("KEY:"+$(if($x.Length -gt 1){$x[1]}else{"`r"})) $Wait } else { SK $x $Wait }
}
Set-Content $Progress "ENDE bis Zeile $To"
