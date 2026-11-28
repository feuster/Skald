$Host.UI.RawUI.WindowTitle='SixelAspect'
$e=[char]27
[Console]::Out.Write("$e[2J$e[H")
$mode=$args[0]   # 'plain' = "1;1 ; 'aspect' = "20;19
$hdr= if($mode -eq 'aspect'){ '20;19' } else { '1;1' }
for($k=0;$k -lt 19;$k++){
  $band=[int][Math]::Floor($k/6); $bit=$k%6; $c=[char](63+(1 -shl $bit))
  $data=''; for($b=0;$b -lt 7;$b++){ if($b -eq $band){ $data+="!100$c-" } else { $data+="!100?-" } }
  $r=2+3*($k%10); $col=5+40*[int][Math]::Floor($k/10)
  [Console]::Out.Write("$e[$($r+1);$($col+1)H${e}P0;1;q`"$hdr;100;42#1;2;100;100;100#1$data$e\")
}
[Console]::Out.Flush()
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'ok'
Start-Sleep 60
