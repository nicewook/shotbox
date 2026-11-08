# 편집기에서 사각형을 드래그하는 동안 커서 주변을 연속 캡처해 우하단 테두리가 안정적으로 보이는지 본다.
param([string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\flk")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public const uint DOWN = 0x0002, UP = 0x0004;
  public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
}
"@
$ErrorActionPreference = 'Stop'
trap { $script:log += "ERROR: $($_.Exception.Message) at $($_.InvocationInfo.ScriptLineNumber)"; $script:log | Set-Content "$Out.txt" -Encoding utf8; exit 3 }
[void][Win]::SetProcessDPIAware()
$log = @()
function Fg() { [Win]::Title([Win]::GetForegroundWindow()) }
function AbsMove($x, $y) {
  $vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $nx = [int](($x - $vb.Left) * 65535 / ($vb.Width - 1)); $ny = [int](($y - $vb.Top) * 65535 / ($vb.Height - 1))
  [Win]::mouse_event(0x8001, $nx, $ny, 0, [UIntPtr]::Zero)
}
function ShotAround($name, $x, $y) {
  $bmp = New-Object System.Drawing.Bitmap 240, 240
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]($x - 180), [int]($y - 180), 0, 0, (New-Object System.Drawing.Size 240, 240)); $g.Dispose()
  $bmp.Save("$Out-$name.png"); $bmp.Dispose()
}
$proc = Get-Process shotbox -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $proc) { $log += "ABORT: editor not found"; $log | Set-Content "$Out.txt" -Encoding utf8; exit 2 }
$h = [IntPtr]$proc.MainWindowHandle
[Win]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [Win]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
[void][Win]::SetForegroundWindow($h); Start-Sleep -Milliseconds 400
[void][Win]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0043)
$r = New-Object Win+RECT; [void][Win]::GetWindowRect($h, [ref]$r)
$cx = $r.L + ($r.R - $r.L) / 2; $cy = $r.T + 0.47 * ($r.B - $r.T)
$log += "editor '$([Win]::Title($h))' fg='$(Fg)' center ($cx,$cy)"
# R 도구 선택은 키가 필요하므로 포그라운드일 때만. 아니면 기본 도구(둥근사각형)에 기대 그대로 진행.
if ((Fg).StartsWith('shotbox')) { [System.Windows.Forms.SendKeys]::SendWait('r'); Start-Sleep -Milliseconds 200 }
$x1 = $cx - 300; $y1 = $cy - 150; $x2 = $cx + 200; $y2 = $cy + 120
AbsMove $x1 $y1; Start-Sleep -Milliseconds 150
[Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 120
for ($i = 1; $i -le 10; $i++) {
  $x = $x1 + ($x2 - $x1) * $i / 10; $y = $y1 + ($y2 - $y1) * $i / 10
  AbsMove $x $y; Start-Sleep -Milliseconds 70
  ShotAround ("step$i") $x $y
}
[Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 300
ShotAround 'final' $x2 $y2
[void][Win]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0043)
$log += "done"
$log | Set-Content "$Out.txt" -Encoding utf8
