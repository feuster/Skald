param([int]$From=1,[int]$To=100000,[double]$Wait=1.2,[switch]$Start,[int]$Seg=1,[string]$Dir='C:\ai\Skald\ClaudeTools\WindowsFrotz',[string]$Progress='C:\ai\Skald\ClaudeTools\wf-progress.txt',[string]$Cmds='C:\ai\Skald\sherlock-cmds.txt',[string]$Prefix='sherlock-wf')
. C:\ai\Skald\ClaudeTools\wf-lib.ps1
$c=@(Get-Content $Cmds | ?{ $_ -ne '' -and $_[0] -ne '#' })
function LogName($n){ "$Prefix-$n.log" }
# Leerraum vereinheitlichen: das script-Log bricht Zeilen um, Regexe im Befehlsskript erwarten Leerzeichen
function AllLogs{ ((Get-ChildItem "$Dir\$Prefix-*.log" | sort { [int]($_.BaseName -replace '\D','') } | %{ Get-Content $_.FullName -Raw }) -join "`n") -replace '[ \t]*\r?\n[ \t]*',' ' }
function Send($x){ if($x.StartsWith('!')){ WFKey ($(if($x.Length -gt 1){$x[1]}else{[char]13})) $Wait } else { WF $x $Wait } }
function Rescript{ $script:Seg++; $s=WFScriptOn "$Dir\$(LogName $script:Seg)"; if($s -ne 'script an'){ Set-Content $Progress "FEHLER Script: $s"; exit 1 } }
if($Start){ WFKey ([char]13) 1 }
$s=WFScriptOn "$Dir\$(LogName $Seg)"; if($s -ne 'script an'){ Set-Content $Progress "FEHLER Script: $s"; exit 1 }
for($i=$From;$i -le [Math]::Min($To,$c.Count);$i++){
  $x=$c[$i-1]; Set-Content $Progress "Zeile $i : $x"
  if($x.StartsWith('@if ')){
    WF 'unscript' 1.2; $txt=AllLogs
    $q=$x.IndexOf(' ? '); $k=$x.LastIndexOf(' : '); $rx=$x.Substring(4,$q-4); $a=$x.Substring($q+3,$k-$q-3); $b=$x.Substring($k+3)
    $r= if($txt -match "(?i)$rx"){$a}else{$b}
    Rescript; Send $r
  } elseif($x.StartsWith('@re ')){
    WF 'unscript' 1.2; $txt=AllLogs; $a=$x.IndexOf(' => '); $ms=[regex]::Matches($txt,$x.Substring(4,$a-4),'IgnoreCase'); $r= if($ms.Count -eq 0){'?'}else{ $x.Substring($a+4).Replace('$1',$ms[$ms.Count-1].Groups[1].Value) }
    Rescript; Send $r
  } elseif($x.StartsWith('@until ')){
    $k=$x.IndexOf(' : '); $rx=$x.Substring(7,$k-7); $cmd=$x.Substring($k+3)
    for($n=0;$n -lt 40;$n++){
      Send $cmd; WF 'unscript' 1.2
      $last=Get-Content "$Dir\$(LogName $Seg)" -Raw; $j=$last.LastIndexOf("`n>$cmd"); if($j -ge 0){ $last=$last.Substring($j) }; $last=$last -replace '[ \t]*\r?\n[ \t]*',' '
      Rescript
      if($last -match "(?i)$rx"){ break }
    }
  } else { Send $x }
}
WF 'unscript' 1.5
Set-Content $Progress "ENDE bis Zeile $([Math]::Min($To,$c.Count)) (Seg $Seg)"


