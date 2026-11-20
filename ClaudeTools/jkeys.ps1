param([string[]]$Keys=@(),[int]$Wait=2,[switch]$Shot,[string]$Rows="1-40")
# Sendet SendKeys-Folgen an das SkaldJourney-Fenster und gibt danach den Bildschirm (SCREENDUMP) als Text aus.
Add-Type -AssemblyName System.Windows.Forms
$fo = (& "$PSScriptRoot\focus-skald.ps1" -Title SkaldJourney | Out-String); if($fo -notmatch 'FOKUS OK'){ 'ABBRUCH: Fenster SkaldJourney nicht gefunden, es wurden keine Tasten gesendet'; exit 1 }; Start-Sleep -Milliseconds 500
foreach($k in $Keys){ [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Seconds $Wait }
$c=New-Object Net.Sockets.TcpClient('127.0.0.1',5199); $s=$c.GetStream(); $w=New-Object IO.StreamWriter($s); $w.AutoFlush=$true; $w.WriteLine('SCREENDUMP'); Start-Sleep 2
$r=New-Object IO.StreamReader($s); $buf=New-Object char[] 40000; $n=$r.Read($buf,0,40000); $c.Close()
$l=(-join $buf[0..($n-1)]) -split "`n"
$a,$b=$Rows -split '-'; for($i=[int]$a-1;$i -lt [Math]::Min([int]$b,$l.Count);$i++){ $t=$l[$i].TrimEnd(); if($t -ne ''){ $t } }
if($Shot){ & "$PSScriptRoot\Screenshot.exe" --title SkaldJourney --onlyfile | Out-Null }
# Hervorgehobenen Menüeintrag (letzter Bold-Print in Fenster 1) aus dem Trace ausgeben
$t=Get-Content C:\ai\Skald\journey-trace.log -Tail 400
$bi=-1; for($i=0;$i -lt $t.Count;$i++){ if($t[$i] -match 'SetTextStyle win=1 style=Bold'){ $bi=$i } }
if($bi -ge 0){ for($j=$bi+1;$j -lt [Math]::Min($t.Count,$bi+40);$j++){ if($t[$j] -match 'Print win=1 col=(\d+) .*real=\((\d+),(\d+)\).*text="(.*)"'){ "BOLD: '$($Matches[4])' bei Spalte $($Matches[2]) Zeile $($Matches[3])"; break } } }

