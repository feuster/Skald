Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class PM{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);}' -ErrorAction SilentlyContinue
$script:WFPID=[int](Get-Content C:\ai\Skald\ClaudeTools\wf.pid)
function WF($t,$wait=1.5){$h=(Get-Process -Id $script:WFPID).MainWindowHandle;$t.ToCharArray()|%{[PM]::PostMessage($h,0x0102,[IntPtr][int]$_,[IntPtr]1)|Out-Null;Start-Sleep -Milliseconds 30};[PM]::PostMessage($h,0x0102,[IntPtr]13,[IntPtr]1)|Out-Null;Start-Sleep -Seconds $wait}
function WFKey($k,$wait=1){$h=(Get-Process -Id $script:WFPID).MainWindowHandle;[PM]::PostMessage($h,0x0102,[IntPtr][int][char]$k,[IntPtr]1)|Out-Null;Start-Sleep -Seconds $wait}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function WFDlg{ $c=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,'Ein Script schreiben'); $w=[Windows.Automation.AutomationElement]::FromHandle((Get-Process -Id $script:WFPID).MainWindowHandle); $d=$w.FindFirst('Children',$c); if(-not $d){ $d=[Windows.Automation.AutomationElement]::RootElement.FindFirst('Children',$c) }; $d }   # nur Frotz-Fenster/Top-Level: Descendants ab Root haengt bei vielen Fenstern minutenlang
function WFId($d,$id){ $d.FindFirst('Descendants',(New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class MC{[DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();[DllImport("user32.dll")]public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);}' -ErrorAction SilentlyContinue
[MC]::SetProcessDPIAware()|Out-Null
# Dateidialog per Win32 bedienen (UIA ueber das Frotz-Fenster zeigt nur Panes): Dateinamen-Edit (Ctrl-ID 1001, aeltere Dialoge 1148) setzen, IDOK senden
Add-Type -TypeDefinition @'
using System;using System.Text;using System.Runtime.InteropServices;
public class WD{
  delegate bool EnumProc(IntPtr h,IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p,EnumProc f,IntPtr l);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
  [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,string l);
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
  public static bool SetFileAndOk(IntPtr dlg,string path){
    IntPtr edit=IntPtr.Zero;
    EnumChildWindows(dlg,(h,l)=>{ var sb=new StringBuilder(64); GetClassName(h,sb,64);
      if(sb.ToString()=="Edit"){ for(var p=h;p!=IntPtr.Zero&&p!=dlg;p=GetParent(p)) if(GetDlgCtrlID(p)==1001||GetDlgCtrlID(p)==1148){ edit=h; return false; } }
      return true; },IntPtr.Zero);
    if(edit==IntPtr.Zero) return false;
    SendMessage(edit,0x000C,IntPtr.Zero,path);            // WM_SETTEXT
    SendMessage(dlg,0x0111,(IntPtr)1,IntPtr.Zero);        // WM_COMMAND IDOK
    return true;
  }
}
'@ -ErrorAction SilentlyContinue
function WFBtn($d){ $c1=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty,'1'); $c2=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button); $d.FindFirst('Descendants',(New-Object Windows.Automation.AndCondition($c1,$c2))) }
function WFClick($el){ $r=$el.Current.BoundingRectangle; [MC]::SetCursorPos([int]($r.X+$r.Width/2),[int]($r.Y+$r.Height/2))|Out-Null; Start-Sleep -Milliseconds 200; [MC]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [MC]::mouse_event(4,0,0,0,[UIntPtr]::Zero) }
# Befehl mit Dateidialog (restore, save, script): ersten Dialog des Frotz-Fensters suchen, Pfad eintragen, OK
function WFFileCmd($cmd,$path){ WF $cmd 0.5; $c=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Window); $w=[Windows.Automation.AutomationElement]::FromHandle((Get-Process -Id $script:WFPID).MainWindowHandle); $d=$null; for($i=0;$i -lt 20 -and -not $d;$i++){ Start-Sleep -Milliseconds 300; $d=$w.FindFirst('Children',$c) }; if(-not $d){ return 'kein Dialog' }; Start-Sleep -Milliseconds 500; if(-not [WD]::SetFileAndOk([IntPtr]$d.Current.NativeWindowHandle,$path)){ return 'kein Dateifeld' }; Start-Sleep 2; "ok ($($d.Current.Name))" }
# Transkript landet im zuletzt benutzten Dialogordner (aktuell WindowsFrotz\src\Examples)
function WFScriptOn($name){ WF 'script' 0.5; $d=$null; for($i=0;$i -lt 20;$i++){ $d=WFDlg; if($d){break}; Start-Sleep -Milliseconds 300 }; if(-not $d){ return 'kein Dialog' }; Start-Sleep -Milliseconds 500; if(-not [WD]::SetFileAndOk([IntPtr]$d.Current.NativeWindowHandle,$name)){ return 'kein Dateifeld' }; for($k=0;$k -lt 10;$k++){ Start-Sleep -Milliseconds 300; if(-not (WFDlg)){ return 'script an' } }; 'Dialog offen' }



