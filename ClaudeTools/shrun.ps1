param([string]$From='',[int]$Len=0,[int]$Skip=0)
$env:SHERLOCK_CMDS='C:\ai\Skald\sherlock-cmds.txt'; $env:SHERLOCK_OUT='C:\ai\Skald\sherlock-skald.txt'
dotnet test C:\ai\Skald\src\Skald.Tests --filter "FullyQualifiedName~Sherlock_Dump" --nologo -v q 2>&1 | ?{ $_ -match 'error|Fehler:\s+[1-9]|Failed' } | select -First 8
$t=Get-Content C:\ai\Skald\sherlock-skald.txt -Raw
if($From){ $i=$t.LastIndexOf("> $From"); if($i -ge 0){ $t=$t.Substring($i) } }
if($Len -gt 0){ $n=0; foreach($b in ($t -split "(?m)^> ")){ $n++; if($n -le $Skip){continue}; $x=($b -replace '\s+',' ').Trim(); if($x.Length -gt $Len){$x=$x.Substring(0,$Len)+'…'}; "> $x" } } else { $t }
