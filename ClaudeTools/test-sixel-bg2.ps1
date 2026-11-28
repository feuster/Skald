$Host.UI.RawUI.WindowTitle='SixelBg2'
$e=[char]27
Add-Type -TypeDefinition @"
using System; using System.Text;
public class Cv {
  public int W,H; public byte[] P;
  public Cv(int w,int h,byte c){W=w;H=h;P=new byte[w*h]; for(int i=0;i<P.Length;i++)P[i]=c;}
  public void Fill(int x,int y,int w,int h,byte c){ for(int j=y;j<y+h&&j<H;j++) for(int i=x;i<x+w&&i<W;i++) if(i>=0&&j>=0) P[j*W+i]=c; }
  public string Sixel(string pal,int ncol,string hdr="\u001bPq"){
    var sb=new StringBuilder(); sb.Append(hdr).Append("\"1;1;").Append(W).Append(';').Append(H).Append(pal);
    for(int b=0;b*6<H;b++){
      for(int c=0;c<ncol;c++){
        var line=new StringBuilder(); bool any=false;
        for(int x=0;x<W;x++){ int v=0; for(int k=0;k<6;k++){ int y=b*6+k; if(y<H&&P[y*W+x]==c) v|=1<<k; } if(v!=0)any=true; line.Append((char)(63+v)); }
        if(!any) continue;
        sb.Append('#').Append(c);
        string t=line.ToString(); int i=0;
        while(i<t.Length){ int j=i; while(j<t.Length&&t[j]==t[i])j++; int n=j-i; if(n>3) sb.Append('!').Append(n).Append(t[i]); else sb.Append(t[i],n); i=j; }
        sb.Append('$');
      }
      sb.Append('-');
    }
    sb.Append("\u001b\\"); return sb.ToString();
  }
}
"@
# Zellgroesse per CSI 16 t
[Console]::Out.Write("$e[16t"); [Console]::Out.Flush()
$resp=''; $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt 1500){ if([Console]::KeyAvailable){ $k=[Console]::ReadKey($true); $resp+=$k.KeyChar; if($k.KeyChar -eq 't'){break} } else { Start-Sleep -Milliseconds 20 } }
if($resp -match '6;(\d+);(\d+)t'){ $ch=[int]$Matches[1]; $cw=[int]$Matches[2] } else { $ch=19; $cw=10 }
Set-Content C:\ai\Skald\ClaudeTools\cell.txt "$cw $ch resp=[$resp]"
$cols=90; $rows=24
$cv=New-Object Cv ($cols*$cw),($rows*$ch),([byte]0)
# Felder (Zellen, inklusive) gruen (2)
function F($r0,$r1,$c0,$c1){ $cv.Fill($c0*$cw,$r0*$ch,($c1-$c0+1)*$cw,($r1-$r0+1)*$ch,[byte]2) }
F 2 3 2 87; F 5 21 2 29; F 5 21 31 58; F 5 21 60 87
# Linien weiss (1), 1 px, Zellmitte
function HL($row,$c0,$c1){ $cv.Fill($c0*$cw,$row*$ch,($c1-$c0+1)*$cw,1,[byte]1) }
function VL($col,$r0,$r1){ $cv.Fill($col*$cw+[int]($cw/2),$r0*$ch,1,($r1-$r0+1)*$ch,[byte]1) }
HL 1 1 88; HL 22 1 88; HL 4 1 88; VL 1 1 22; VL 88 1 22; VL 30 4 22; VL 59 4 22
$pal='#0;2;8;8;8#1;2;100;100;100#2;2;0;31;0'
[Console]::Out.Write("$e[2J$e[H$e[40m")
[Console]::Out.Write($cv.Sixel($pal,3)); [Console]::Out.Flush()
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'bg'
function T($r,$c,$t){ [Console]::Out.Write("$e[$($r+1);$($c+1)H$e[48;2;0;0;80m$e[38;2;255;255;255m$t$e[0m") }
function Pic($r,$c,$cols2,$rows2,$hdr,$draw){ $p=New-Object Cv ($cols2*$cw),($rows2*$ch),([byte]3); & $draw $p; [Console]::Out.Write("$e[$($r+1);$($c+1)H" + $p.Sixel('#0;2;8;8;8#1;2;100;100;100#2;2;0;31;0#3;2;100;0;0',4,$hdr)); [Console]::Out.Flush() }
Start-Sleep 8
# A: Text
T 6 2 'ABCDEFGH'; T 7 2 'abcdefgh'
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'A'; Start-Sleep 8
# B: opaque rote Grafik 5x3 Zellen (Zeilen 5..7, Spalten 5..9) ueber Text
Pic 5 5 5 3 "$e`Pq" { param($p) }
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'B'; Start-Sleep 8
# C: Text ueber Grafik
T 6 6 'XY'
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'C'; Start-Sleep 8
# D: transparente Grafik 4x2 (Zeilen 10..11, Spalten 5..8): nur 1px weisser Rand, Rest transparent (P2=1)
Pic 10 5 4 2 "$e`P0;1;q" { param($p) $p.Fill(0,0,$p.W,$p.H,[byte]4); $p.Fill(0,0,$p.W,1,[byte]1); $p.Fill(0,$p.H-1,$p.W,1,[byte]1); $p.Fill(0,0,1,$p.H,[byte]1); $p.Fill($p.W-1,0,1,$p.H,[byte]1) }
Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'D'
Start-Sleep 200

