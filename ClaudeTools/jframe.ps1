# Prüft im SCREENDUMP, ob der Journey-Rahmen vollständig ist (Spalte 0 / 127, Zeilen 1..39) und meldet fehlende Zellen.
param([int]$Port=5199)
$c=New-Object Net.Sockets.TcpClient('127.0.0.1',$Port); $s=$c.GetStream(); $w=New-Object IO.StreamWriter($s); $w.AutoFlush=$true; $w.WriteLine('SCREENDUMP'); Start-Sleep 2
$r=New-Object IO.StreamReader($s); $buf=New-Object char[] 40000; $n=$r.Read($buf,0,40000); $c.Close()
$l=(-join $buf[0..($n-1)]) -split "`n"
$miss=@()
for($i=0;$i -lt 40;$i++){
  $t=$l[$i].TrimEnd("`r")
  $a= if($t.Length -gt 0){$t[0]}else{' '}; $b= if($t.Length -gt 127){$t[127]}else{' '}
  $okL='│┌└├'.Contains([string]$a); $okR='│┐┘┤'.Contains([string]$b)
  if(-not $okL){ $miss+="Zeile $($i+1): links fehlt ('$a')" }
  if(-not $okR){ $miss+="Zeile $($i+1): rechts fehlt ('$b')" }
}
$top=$l[0].PadRight(128).Substring(0,128); $bot=$l[39].PadRight(128).Substring(0,128)
if($top.Contains(' ')){ $miss+="Oberkante unvollständig: " + ($top -replace '─','-').Substring(0,[Math]::Min(40,$top.Length)) }
if($bot.Contains(' ')){ $miss+="Unterkante unvollständig: "+(($bot -replace '─','-')) }
if($miss.Count -eq 0){ 'RAHMEN OK' } else { 'RAHMEN LÜCKEN: '+$miss.Count; $miss | Select-Object -First 12 }

