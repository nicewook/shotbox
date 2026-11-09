# 섬네일 120% 확인: 새 캡처 → 편집기 창 스크린샷
$ErrorActionPreference = 'Continue'
$log = @()
$T = "$env:USERPROFILE\scratchpad\shotbox-test"
Add-Type -TypeDefinition 'using System; using System.Text; using System.Runtime.InteropServices; public static class W6 { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n); public delegate bool EP(IntPtr h, IntPtr l); [DllImport("user32.dll")] public static extern bool EnumWindows(EP p, IntPtr l); [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; } public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); } public static IntPtr Find(string prefix) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { if (IsWindowVisible(h) && Title(h).StartsWith(prefix)) { f = h; return false; } return true; }, IntPtr.Zero); return f; } }'
[void][W6]::SetProcessDPIAware()
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
try {
    Start-Job { Start-Sleep -Milliseconds 800; Start-Process D:\dev\shotbox\dist\shotbox.exe } | Out-Null
    & pwsh -NoProfile -File D:\dev\shotbox\tests\test-drag.ps1 -X1 400 -Y1 300 -X2 1400 -Y2 900 -Out "$T\e1e" -Keys '{F15}' *>&1 | Out-String | ForEach-Object { $log += $_ }
    Start-Sleep -Seconds 1
    $ed = [W6]::Find('shotbox —'); if ($ed -eq [IntPtr]::Zero) { throw 'no editor' }
    $r = New-Object W6+R; [void][W6]::GetWindowRect($ed, [ref]$r); $w = $r.Rt - $r.L; $h = $r.B - $r.T
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.L, $r.T, 0, 0, (New-Object System.Drawing.Size $w, $h)); $g.Dispose()
    $bmp.Save("$T\e1e-window.png"); $bmp.Dispose()
    $log += "window rect $($r.L),$($r.T) ${w}x${h}"
} catch { $log += "ERROR: $($_.Exception.Message) line $($_.InvocationInfo.ScriptLineNumber)" }
$log | Set-Content "$T\run-e1e.txt" -Encoding utf8
