$Host.UI.RawUI.WindowTitle='SixelScale'
$e=[char]27
[Console]::Out.Write("$e[2J$e[H")
# 20 kleine Sixel: je 100 px breit, 24 px hoch (4 Baender), weisse 1px-Linie bei Bildzeile k in Zeile 2+k, Spalte 5+ (k%2)*30
for($k=0;$k -lt 20;$k++){
  $band=[int][Math]::Floor($k/6); $bit=$k%6; $ch2=[char](63+(1 -shl $bit))
  $data=''; for($b=0;$b -lt 4;$b++){ if($b -eq $band){ $data+="!100$ch2-" } else { $data+="!100?-" } }
  $row=2+$k; $col=5+($k%2)*30
  [Console]::Out.Write("$e[$($row+1);$($col+1)H${e}P0;1;q`"1;1;100;24#1;2;100;100;100#1$data$e\")
}
[Console]::Out.Flush()
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'ok'
Start-Sleep 100
