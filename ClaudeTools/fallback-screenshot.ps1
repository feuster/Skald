Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Win32Cap {
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

function Find-WindowByTitle($titleSubstring) {
    $script:result = [IntPtr]::Zero
    $callback = {
        param($hWnd, $lParam)
        $sb = New-Object System.Text.StringBuilder 256
        [Win32Cap]::GetWindowText($hWnd, $sb, 256) | Out-Null
        $title = $sb.ToString()
        if ($title -like "*$titleSubstring*" -and [Win32Cap]::IsWindowVisible($hWnd)) {
            $script:result = $hWnd
            return $false
        }
        return $true
    }
    [Win32Cap]::EnumWindows($callback, [IntPtr]::Zero) | Out-Null
    return $script:result
}

function Save-WindowScreenshot($titleSubstring, $outPath) {
    $hwnd = Find-WindowByTitle $titleSubstring
    if ($null -eq $hwnd -or $hwnd -eq [IntPtr]::Zero) {
        Write-Error "Window not found: $titleSubstring"
        return $false
    }
    $rect = New-Object Win32Cap+RECT
    [Win32Cap]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
    $w = $rect.Right - $rect.Left
    $h = $rect.Bottom - $rect.Top
    if ($w -le 0 -or $h -le 0) { Write-Error "Bad rect: $w x $h"; return $false }
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    # PW_RENDERFULLCONTENT = 2 -- needed for DWM-composed windows (UWP/Terminal/etc.)
    $ok = [Win32Cap]::PrintWindow($hwnd, $hdc, 2)
    $g.ReleaseHdc($hdc)
    $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose()
    $bmp.Dispose()
    return $ok
}
