param([string[]]$Keys=@(),[int]$Wait=3,[int]$TextLines=6)
# Sendet Tasten, gibt Menüzeilen (34-40), Ende des Textfensters (Zeilen 2-33), Bold-Eintrag und Rahmenprüfungen kompakt aus.
$m = & "$PSScriptRoot\jkeys.ps1" -Keys $Keys -Wait $Wait -Rows 34-40
if($m -match 'ABBRUCH'){ $m; exit 1 }
"MENÜ:"; $m | Where-Object { $_ -notmatch '^BOLD' -and $_ -notmatch '^└' } | ForEach-Object { if($_.Length -gt 130){ $_.Substring(0,130) } else { $_ } }
$t = & "$PSScriptRoot\jkeys.ps1" -Keys @() -Rows 2-33
"TEXT (Ende):"
$tx=@(); foreach($ln in $t){ if($ln -match '^BOLD'){continue}; if($ln.Length -gt 50){ $s=$ln.Substring(50).Trim('│',' '); if($s -ne ''){ $tx+=$s } } }
$tx | Select-Object -Last $TextLines | ForEach-Object { if($_.Length -gt 78){ $_.Substring(0,78) } else { $_ } }
$m | Where-Object { $_ -match '^BOLD' }
& "$PSScriptRoot\jframe.ps1"; & "$PSScriptRoot\jpix.ps1"
