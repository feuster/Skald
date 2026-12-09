param([string]$Mag, [string]$Rec, [string]$Out, [int]$MaxSec = 300)
# Usage: ClaudeTools\mag-ref.ps1 -Mag <story.mag> -Rec <script.rec> -Out <transcript.txt>  (File > Script = 32774, File > Playback = 32773; cover splash is closed first)
# Plays a .rec script in the Magnetic reference interpreter (Magnetic.exe) and writes its transcript to $Out.
Add-Type -TypeDefinition @'
using System;using System.Text;using System.Runtime.InteropServices;using System.Collections.Generic;
public class MR{
  delegate bool EnumProc(IntPtr h,IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f,IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p,EnumProc f,IntPtr l);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
  [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,string l);
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
  public static IntPtr Dialog(uint pid){ IntPtr r=IntPtr.Zero; EnumWindows((h,l)=>{ uint p; GetWindowThreadProcessId(h,out p); var sb=new StringBuilder(64); GetClassName(h,sb,64);
      if(p==pid && sb.ToString()=="#32770" && IsWindowVisible(h)){ r=h; return false; } return true; },IntPtr.Zero); return r; }
  public static bool SetFileAndOk(IntPtr dlg,string path){
    IntPtr edit=IntPtr.Zero;
    EnumChildWindows(dlg,(h,l)=>{ var sb=new StringBuilder(64); GetClassName(h,sb,64);
      if(sb.ToString()=="Edit"){ for(var p=h;p!=IntPtr.Zero&&p!=dlg;p=GetParent(p)) if(GetDlgCtrlID(p)==1001||GetDlgCtrlID(p)==1148){ edit=h; return false; } }
      return true; },IntPtr.Zero);
    if(edit==IntPtr.Zero) return false;
    SendMessage(edit,0x000C,IntPtr.Zero,path);
    SendMessage(dlg,0x0111,(IntPtr)1,IntPtr.Zero);
    return true;
  }
}
'@ -ErrorAction SilentlyContinue
function Use-Dialog($procId, $path) {
    for ($i = 0; $i -lt 30; $i++) { $d = [MR]::Dialog($procId); if ($d -ne [IntPtr]::Zero) { break }; Start-Sleep -Milliseconds 300 }
    if ($d -eq [IntPtr]::Zero) { throw "no file dialog" }
    Start-Sleep -Milliseconds 500
    if (-not [MR]::SetFileAndOk($d, $path)) { throw "no file name field" }
    Start-Sleep 1
}
if (Test-Path $Out) { Remove-Item $Out }
$p = Start-Process C:\ai\Skald\ClaudeTools\MagneticWindows\Magnetic.exe -ArgumentList "`"$Mag`"" -PassThru
try {
    Start-Sleep 3
    for ($i = 0; $i -lt 10; $i++) {   # cover-picture splash dialog (<game>.png) closes on a click/key
        $d = [MR]::Dialog($p.Id); if ($d -eq [IntPtr]::Zero) { break }
        [MR]::PostMessage($d, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Start-Sleep 1
    }
    for ($i = 0; $i -lt 40 -and $p.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    Start-Sleep 2
    $h = $p.MainWindowHandle
    [MR]::PostMessage($h, 0x0111, [IntPtr]32774, [IntPtr]::Zero) | Out-Null   # File > Script (transcript)
    Use-Dialog $p.Id $Out
    [MR]::PostMessage($h, 0x0111, [IntPtr]32773, [IntPtr]::Zero) | Out-Null   # File > Playback
    Use-Dialog $p.Id $Rec
    $last = -1; $still = 0
    for ($t = 0; $t -lt $MaxSec; $t += 2) {
        Start-Sleep 2
        $len = if (Test-Path $Out) { (Get-Item $Out).Length } else { 0 }
        if ($len -eq $last) { $still++ } else { $still = 0 }
        if ($still -ge 5 -and $len -gt 0) { break }
        $last = $len
    }
    [MR]::PostMessage($h, 0x0111, [IntPtr]32774, [IntPtr]::Zero) | Out-Null   # script off (flush)
    Start-Sleep 1
} finally { Stop-Process -Id $p.Id -Force -EA SilentlyContinue }
"transcript: $((Get-Item $Out -EA SilentlyContinue).Length) bytes"
