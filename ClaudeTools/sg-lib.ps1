Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class PM{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);}' -ErrorAction SilentlyContinue
function SK($t,$wait=2){$c=New-Object Net.Sockets.TcpClient('localhost',5199);$s=$c.GetStream();$w=New-Object IO.StreamWriter($s);$w.AutoFlush=$true;$r=New-Object IO.StreamReader($s);$c.ReceiveTimeout=8000;$w.WriteLine($t);try{$null=$r.ReadLine()}catch{};$c.Close();Start-Sleep $wait}
function WF($t,$wait=2){$h=(Get-Process Frotz).MainWindowHandle;$t.ToCharArray()|%{[PM]::PostMessage($h,0x0102,[IntPtr][int]$_,[IntPtr]1)|Out-Null;Start-Sleep -Milliseconds 40};[PM]::PostMessage($h,0x0102,[IntPtr]13,[IntPtr]1)|Out-Null;Start-Sleep $wait}
function Shot($title,$file){& C:\AI\Skald\ClaudeTools\Screenshot.exe --title $title --onlyfile $file | Out-Null}
function SKList($cmds){foreach($c in $cmds){SK $c 2}}
function WFList($cmds){foreach($c in $cmds){WF $c 2}}
