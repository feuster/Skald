# Writes the MSI licence dialog text (installer\License.rtf): LICENSING.md + COPYING (GPLv3) as readable RTF.
# The dialog shows RTF, not Markdown: Markdown marks are removed, the table becomes a list and hard-wrapped
# lines are joined into paragraphs (the dialog wraps them itself). Run from the repo root.
param([string]$Out = "installer\License.rtf")

function Convert-Inline([string]$s) {
    $s = [regex]::Replace($s, '\[([^\]]+)\]\(([^)]+)\)', { param($m) if ($m.Groups[1].Value -eq $m.Groups[2].Value) { $m.Groups[1].Value } else { "$($m.Groups[1].Value) ($($m.Groups[2].Value))" } })
    $s -replace '\*\*', '' -replace '`', '' -replace [string][char]0xA9, '(c)'
}
function Escape-Rtf([string]$s) { $s -replace '\\', '\\' -replace '\{', '\{' -replace '\}', '\}' }

$paras = New-Object System.Collections.Generic.List[string]
$text = (Get-Content LICENSING.md -Raw -Encoding UTF8) + "`n`n" + (Get-Content COPYING -Raw -Encoding UTF8)   # Windows PowerShell 5.1 would read them as ANSI
foreach ($block in ($text -replace "`r", "") -split "`n\s*`n") {
    $lines = @($block -split "`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if (-not $lines) { continue }
    if ($lines[0] -match '^#+\s*(.*)$') {                     # Markdown heading -> bold paragraph
        $paras.Add('\b ' + (Escape-Rtf (Convert-Inline $Matches[1])) + '\b0')
        $lines = @($lines | Select-Object -Skip 1)
        if (-not $lines) { continue }
    }
    if ($lines[0].StartsWith('|')) {                          # table: header + separator dropped, one line per row
        $rows = $lines | Select-Object -Skip 2 | ForEach-Object {
            $c = @($_.Trim('|').Split('|') | ForEach-Object { Convert-Inline $_.Trim() })
            Escape-Rtf ("- " + $c[0] + ": " + $c[1])
        }
        $paras.Add($rows -join "\par`n")
        continue
    }
    $paras.Add((Escape-Rtf (Convert-Inline ($lines -join ' '))))
}
$rtf = "{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\fs18`n" + ($paras -join "\par\par`n") + "\par`n}"
if ($rtf -match '[^\x00-\x7F]') { throw "License.rtf would contain non-ASCII characters" }
Set-Content $Out $rtf -Encoding ascii
