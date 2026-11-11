param([string]$Title="SkaldShogun")
Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class FW{[DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);[DllImport("user32.dll")]public static extern bool ShowWindow(IntPtr h,int c);[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]public static extern void keybd_event(byte k,byte s,uint f,UIntPtr e);}' -ErrorAction SilentlyContinue
$p=Get-Process WindowsTerminal | ?{$_.MainWindowTitle -like "*$Title*"} | Select -First 1
if(-not $p){ "KEIN FENSTER"; exit 1 }
$h=$p.MainWindowHandle
[FW]::ShowWindow($h,9)|Out-Null
[FW]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [FW]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
[FW]::SetForegroundWindow($h)|Out-Null
Start-Sleep -Milliseconds 400
if([FW]::GetForegroundWindow() -eq $h){ "FOKUS OK" } else { "FOKUS FEHLT"; exit 2 }
