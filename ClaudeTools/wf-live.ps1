param([string]$Q='C:\ai\Skald\ClaudeTools\webshots\sg5\wf\q.txt',[string]$Out='C:\ai\Skald\ClaudeTools\webshots\sg5\wf',[double]$Wait=1.5)
. C:\ai\Skald\ClaudeTools\wf-lib.ps1
$done=0;$n=0
while($true){
  $l=@(Get-Content $Q | ?{ $_ -ne '' })
  if($done -ge $l.Count){ Start-Sleep -Milliseconds 300; continue }
  foreach($c in ($l[$done++] -split ';;')){
    if($c -eq '<quit>'){ exit }
    $n++
    if($c -like '<k:*'){ WFKey ([char]13) $Wait } else { WF $c $Wait }
    & C:\ai\Skald\ClaudeTools\Screenshot.exe --title 'Windows Frotz' --onlyfile "$Out\s$n.png" | Out-Null
    Add-Content "$Out\log.txt" "s${n}: $c"
  }
}
