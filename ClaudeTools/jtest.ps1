param([int]$Extra=0)
# Startet Journey in wt, beantwortet Restore mit n, Enter, optional weitere Enter; Screenshot nach Screenshot.png
Remove-Item C:\ai\Skald\journey-trace.log -ErrorAction SilentlyContinue
Start-Process wt.exe -ArgumentList 'pwsh -NoProfile -File C:\ai\Skald\ClaudeTools\launch-journey.ps1'
Start-Sleep 12
$s = Get-Process Skald -ErrorAction SilentlyContinue | Sort-Object StartTime | Select-Object -Last 1
"SKALD_PID=$($s.Id)"
$fo = (& "$PSScriptRoot\focus-skald.ps1" -Title SkaldJourney | Out-String); if($fo -notmatch 'FOKUS OK'){ 'ABBRUCH: Fenster SkaldJourney nicht gefunden, keine Tasten gesendet'; exit 1 }
Start-Sleep 1
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.SendKeys]::SendWait('n{ENTER}'); Start-Sleep 4
[System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 5
for($i=0;$i -lt $Extra;$i++){ [System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep 4 }
& "$PSScriptRoot\Screenshot.exe" --title SkaldJourney --onlyfile | Out-Null
'fertig'

