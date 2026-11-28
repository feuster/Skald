$Host.UI.RawUI.WindowTitle='SixelBg'
$e=[char]27
Add-Type -TypeDefinition @"
using System; using System.Text;
public class Cv {
  public int W,H; public byte[] P;
  public Cv(int w,int h,byte c){W=w;H=h;P=new byte[w*h]; for(int i=0;i<P.Length;i++)P[i]=c;}
  public void Fill(int x,int y,int w,int h,byte c){ for(int j=y;j<y+h&&j<H;j++) for(int i=x;i<x+w&&i<W;i++) if(i>=0&&j>=0) P[j*W+i]=c; }
  public string Sixel(string pal,int ncol){
    var sb=new StringBuilder(); sb.Append("\u001bPq\"1;1;").Append(W).Append(';').Append(H).Append(pal);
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
Start-Sleep 12
# T2: Texte in Felder
T 2 2 'JOURNEY - Titeltext'; T 3 2 'zweite Titelzeile'
T 5 2 'Proceed'; T 6 2 'Cast'; T 7 2 'Examine'; T 8 2 'Scout'; T 9 2 'Follow Smoke'
T 5 31 'Bergon'; T 6 31 'Praxix'; T 5 60 'Game'; T 6 60 'Tell Legend'
[Console]::Out.Flush(); Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'text'
Start-Sleep 12
# T3: Aenderungen: kuerzer, mit Leerzeichen-Fuellung (erase_line-aehnlich) / ECH
T 5 2 'Go     '; T 9 2 'Wait'; [Console]::Out.Write("$e[10;3H$e[48;2;0;0;80m$e[8X$e[0m")   # ECH ab Zeile 9 (0-basiert 9) Spalte 2, 8 Zellen
T 6 31 '       '
# T4: Eingabe-Echo
T 8 60 '> '; Start-Sleep 1; foreach($ch2 in 'a','b','c','d'){ T 8 (62+('abcd'.IndexOf($ch2))) $ch2; Start-Sleep -Milliseconds 300 }
[Console]::Out.Write("$e[9;65H$e[48;2;0;0;80m`b `b`b `b$e[0m")   # zwei Backspaces (nach Spalte 63): 'd','c' loeschen
[Console]::Out.Flush(); Set-Content C:\ai\Skald\ClaudeTools\stage.txt 'edit'
Start-Sleep 150


