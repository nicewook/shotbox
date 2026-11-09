# E-1 4차(pwsh, 가드 있음): 새 캡처 → 크롭 재확인(test-edit) → 포그라운드가 shotbox일 때만 최대화 버튼·복원·우클릭 메뉴 확인
$ErrorActionPreference = 'Continue'
$log = @()
$T = "$env:USERPROFILE\scratchpad\shotbox-test"
Add-Type -TypeDefinition 'using System; using System.Text; using System.Runtime.InteropServices; public static class W5 { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n); public delegate bool EP(IntPtr h, IntPtr l); [DllImport("user32.dll")] public static extern bool EnumWindows(EP p, IntPtr l); [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; } public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); } public static IntPtr Find(string prefix) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { if (IsWindowVisible(h) && Title(h).StartsWith(prefix)) { f = h; return false; } return true; }, IntPtr.Zero); return f; } }'
[void][W5]::SetProcessDPIAware()
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Rect($h) { $r = New-Object W5+R; [void][W5]::GetWindowRect($h, [ref]$r); $r }
function Fg() { [W5]::Title([W5]::GetForegroundWindow()) }
function ShotWin($h, $name) {
    $r = Rect $h; $w = $r.Rt - $r.L; $hh = $r.B - $r.T
    if ($w -le 0 -or $hh -le 0) { $script:log += "${name}: bad rect"; return }
    $bmp = New-Object System.Drawing.Bitmap $w, $hh
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.L, $r.T, 0, 0, (New-Object System.Drawing.Size $w, $hh)); $g.Dispose()
    $bmp.Save("$T\$name.png"); $bmp.Dispose()
    $script:log += "${name}: rect $($r.L),$($r.T) ${w}x${hh} fg='$(Fg)'"
}
# 가드: 포그라운드가 shotbox가 아니면 클릭하지 않는다
function GClick($x, $y) {
    if (-not (Fg).StartsWith('shotbox')) { $script:log += "SKIP click: foreground is '$(Fg)'"; return $false }
    [void][W5]::SetCursorPos([int]$x, [int]$y); Start-Sleep -Milliseconds 200
    if (-not (Fg).StartsWith('shotbox')) { $script:log += "SKIP click(2): foreground is '$(Fg)'"; return $false }
    [W5]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [W5]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 900
    return $true
}
function NewCapture($tag) {
    Start-Job { Start-Sleep -Milliseconds 800; Start-Process D:\dev\shotbox\dist\shotbox.exe } | Out-Null
    & pwsh -NoProfile -File D:\dev\shotbox\tests\test-drag.ps1 -X1 400 -Y1 300 -X2 1400 -Y2 900 -Out "$T\$tag" -Keys '{F15}' *>&1 | Out-String | ForEach-Object { $script:log += $_ }
    Start-Sleep -Seconds 1
}
try {
    # 1) 크롭 재확인(편집기가 없으면 새 캡처)
    if ([W5]::Find('shotbox —') -eq [IntPtr]::Zero) { NewCapture 'e1d' }
    & pwsh -NoProfile -File D:\dev\shotbox\tests\test-edit.ps1 -Out "$T\e1dedit" *>&1 | Out-String | ForEach-Object { $log += $_ }
    Start-Sleep -Seconds 1
    # 2) 최대화·복원·우클릭(가드)
    NewCapture 'e1d2'
    $ed = [W5]::Find('shotbox —'); if ($ed -eq [IntPtr]::Zero) { throw 'no editor' }
    [void][W5]::SetForegroundWindow($ed); Start-Sleep -Milliseconds 600
    $log += "foreground before max: '$(Fg)'"
    $r = Rect $ed; $s = 1.5
    if (GClick ($r.Rt - 1.5 * 46 * $s) ($r.T + 20 * $s)) {
        ShotWin $ed 'e1d-max'
        $r2 = Rect $ed; $log += "max state: $($r2.L),$($r2.T) $($r2.Rt - $r2.L)x$($r2.B - $r2.T)"
        if (GClick ($r2.Rt - 1.5 * 46 * $s - 12) ($r2.T + 20 * $s + 12)) {
            ShotWin $ed 'e1d-restored'
            $r3 = Rect $ed; $log += "restored: $($r3.L),$($r3.T) $($r3.Rt - $r3.L)x$($r3.B - $r3.T)"
        }
    }
    $r5 = Rect $ed
    if ((Fg).StartsWith('shotbox')) {
        [void][W5]::SetCursorPos([int](($r5.L + $r5.Rt) / 2), [int](($r5.T + $r5.B) / 2)); Start-Sleep -Milliseconds 200
        if ((Fg).StartsWith('shotbox')) {
            [W5]::mouse_event(8,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [W5]::mouse_event(16,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 800
            ShotWin $ed 'e1d-contextmenu'
            [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 400
        } else { $log += "SKIP rightclick: foreground is '$(Fg)'" }
    } else { $log += "SKIP rightclick: foreground is '$(Fg)'" }
} catch { $log += "ERROR: $($_.Exception.Message) line $($_.InvocationInfo.ScriptLineNumber)" }
$log | Set-Content "$T\run-e1d.txt" -Encoding utf8
