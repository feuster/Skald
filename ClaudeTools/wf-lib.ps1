Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class PM{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);}' -ErrorAction SilentlyContinue
$script:WFPID=[int](Get-Content C:\ai\Skald\ClaudeTools\wf.pid)
function WF($t,$wait=1.5){$h=(Get-Process -Id $script:WFPID).MainWindowHandle;$t.ToCharArray()|%{[PM]::PostMessage($h,0x0102,[IntPtr][int]$_,[IntPtr]1)|Out-Null;Start-Sleep -Milliseconds 30};[PM]::PostMessage($h,0x0102,[IntPtr]13,[IntPtr]1)|Out-Null;Start-Sleep -Seconds $wait}
function WFKey($k,$wait=1){$h=(Get-Process -Id $script:WFPID).MainWindowHandle;[PM]::PostMessage($h,0x0102,[IntPtr][int][char]$k,[IntPtr]1)|Out-Null;Start-Sleep -Seconds $wait}

Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function WFDlg{ [Windows.Automation.AutomationElement]::RootElement.FindFirst('Descendants',(New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,'Ein Script schreiben'))) }
function WFId($d,$id){ $d.FindFirst('Descendants',(New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class MC{[DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();[DllImport("user32.dll")]public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);}' -ErrorAction SilentlyContinue
[MC]::SetProcessDPIAware()|Out-Null
function WFBtn($d){ $c1=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty,'1'); $c2=New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button); $d.FindFirst('Descendants',(New-Object Windows.Automation.AndCondition($c1,$c2))) }
function WFClick($el){ $r=$el.Current.BoundingRectangle; [MC]::SetCursorPos([int]($r.X+$r.Width/2),[int]($r.Y+$r.Height/2))|Out-Null; Start-Sleep -Milliseconds 200; [MC]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [MC]::mouse_event(4,0,0,0,[UIntPtr]::Zero) }
# Transkript landet im zuletzt benutzten Dialogordner (aktuell WindowsFrotz\src\Examples)
function WFScriptOn($name){ WF 'script' 0.5; $d=$null; for($i=0;$i -lt 20;$i++){ $d=WFDlg; if($d){break}; Start-Sleep -Milliseconds 300 }; if(-not $d){ return 'kein Dialog' }; (WFId $d '1001').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($name); for($k=0;$k -lt 10;$k++){ Start-Sleep -Milliseconds 400; $b=WFBtn $d; if($b -and $b.Current.Name -eq 'Speichern'){break} }; WFClick $b; Start-Sleep 1.5; if(WFDlg){'Dialog offen'}else{'script an'} }



