function N($s){ $x=($s -replace '\[Your score.*?\]','' -replace '\s+',' ').Trim() -replace '(Holmes|Your friend|Your companion|The detective|Your assistant|The urchin|The boy|Your sidekick|Wiggins|The guard (lights|puts out) a cigarette)[^.!?]*[.!?]','';  $x=($x -replace '\s+',' ').Trim(); $x -replace '\s*>(\s*\w)?$','' -replace '\s*>$','' }
$wf=(Get-ChildItem C:\ai\Skald\ClaudeTools\WindowsFrotz\sherlock-wf-*.log | sort { [int]($_.BaseName -replace '\D','') } | %{ Get-Content $_.FullName -Raw }) -join "`n"
$W=@(($wf -split '(?m)^>')[1..9999] | ?{ $_ -notmatch '^(script|unscript)' } | %{ $l=$_ -split "`n",2; [pscustomobject]@{C=$l[0].Trim();R=N $l[1]} })
$S=@(((Get-Content C:\ai\Skald\sherlock-skald.txt -Raw) -split '(?m)^> ')[1..9999] | ?{ $_ -notmatch '^<key' } | %{ $l=$_ -split "`n",2; [pscustomobject]@{C=$l[0].Trim();R=N $l[1]} })
"WF=$($W.Count) SK=$($S.Count)"; $n=0
for($i=0;$i -lt [Math]::Min($W.Count,$S.Count);$i++){
  if($W[$i].C -ne $S[$i].C){ "#$($i+1) CMD WF='$($W[$i].C)' SK='$($S[$i].C)'"; $n++; continue }
  $a=$W[$i].R; $b=$S[$i].R; if($a -eq $b){continue}
  if($a.StartsWith($b) -or $b.StartsWith($a)){ continue }
  $k=0; while($k -lt [Math]::Min($a.Length,$b.Length) -and $a[$k] -eq $b[$k]){$k++}
  $s0=[Math]::Max(0,$k-12); "#$($i+1) '$($W[$i].C)' @$k WF=[$($a.Substring($s0,[Math]::Min(70,$a.Length-$s0)))] SK=[$($b.Substring($s0,[Math]::Min(70,$b.Length-$s0)))]"; $n++; if($n -ge 12){break}
}
"Abweichungen: $n"

