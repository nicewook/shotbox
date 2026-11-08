# shotbox 선택 도구 테스트: 도형을 그린 뒤 S로 선택 → 이동 → 핸들 크기 조절 → Delete → Ctrl+Z → 복사
param([string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\sel")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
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
function Shot($name) {
  $vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
  $g = [System.Drawing.Graphics]::FromImage($shot); $g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size); $g.Dispose()
  $shot.Save("$Out-$name.png"); $shot.Dispose()
}
function Fg() { [Win]::Title([Win]::GetForegroundWindow()) }
function Guard() { if (-not (Fg).StartsWith('shotbox')) { $script:log += "ABORT: foreground is '$(Fg)'"; $script:log | Set-Content "$Out.txt" -Encoding utf8; exit 2 } }
function AbsMove($x, $y) {
  $vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $nx = [int](($x - $vb.Left) * 65535 / ($vb.Width - 1)); $ny = [int](($y - $vb.Top) * 65535 / ($vb.Height - 1))
  [Win]::mouse_event(0x8001, $nx, $ny, 0, [UIntPtr]::Zero)
}
function Click($x, $y) { Guard; AbsMove $x $y; Start-Sleep -Milliseconds 150; [Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 70; [Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }
function Drag($x1, $y1, $x2, $y2) {
  Guard
  AbsMove $x1 $y1; Start-Sleep -Milliseconds 150
  [Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 120
  for ($i = 1; $i -le 12; $i++) { AbsMove ($x1 + ($x2-$x1)*$i/12) ($y1 + ($y2-$y1)*$i/12); Start-Sleep -Milliseconds 40 }
  Start-Sleep -Milliseconds 150; [Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 350
}
function Keys($k) { Guard; [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 300 }

$proc = Get-Process shotbox -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $proc) { $log += "ABORT: shotbox editor window not found"; $log | Set-Content "$Out.txt" -Encoding utf8; exit 2 }
$h = [IntPtr]$proc.MainWindowHandle
# 포그라운드 잠금 해제 트릭: Alt 키를 한 번 눌렀다 떼면 SetForegroundWindow가 허용된다. 안 되면 제목줄 클릭.
[Win]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [Win]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
[void][Win]::SetForegroundWindow($h); Start-Sleep -Milliseconds 500
if (-not (Fg).StartsWith('shotbox')) {
  # 다른 큰 창(클로드 앱 등) 뒤에 가려 있으면 제목줄 클릭이 그 창으로 간다. 잠시 최상위로 올린 뒤 클릭하고 되돌린다.
  [void][Win]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0043); Start-Sleep -Milliseconds 300
  $r0 = New-Object Win+RECT; [void][Win]::GetWindowRect($h, [ref]$r0)
  AbsMove ($r0.L + 300) ($r0.T + 16); Start-Sleep -Milliseconds 150
  [Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 500
  [void][Win]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0043)
}
$r = New-Object Win+RECT; [void][Win]::GetWindowRect($h, [ref]$r)
$log += "editor window: '$([Win]::Title($h))' rect L$($r.L) T$($r.T) R$($r.R) B$($r.B)"
Guard
$W = $r.R - $r.L; $H = $r.B - $r.T
$cx = $r.L + $W / 2; $cy = $r.T + 0.47 * $H
$x0 = $cx - 380; $y0 = $cy - 220; $w = 760; $hh = 440
$log += "canvas center est. ($cx,$cy)"

Click ($cx) ($cy)
# 1) 둥근 사각형과 화살표, 번호를 그린다
$rx1 = $x0 + $w*0.1; $ry1 = $y0 + $hh*0.55; $rx2 = $x0 + $w*0.5; $ry2 = $y0 + $hh*0.9
Keys 'r'; Drag $rx1 $ry1 $rx2 $ry2
Keys 'a'; Drag ($x0 + $w*0.6) ($y0 + $hh*0.2) ($x0 + $w*0.95) ($y0 + $hh*0.5)
Keys 'n'; Click ($x0 + $w*0.3) ($y0 + $hh*0.2)
Shot 'drawn'
# 2) 선택 도구로 사각형 윗변(핸들이 없는 지점: 왼쪽 위와 위 가운데 핸들 사이)을 클릭 → 선택 표시
$gx = $rx1 + ($rx2 - $rx1) * 0.25; $gy = $ry1
Keys 's'; Click $gx $gy
Start-Sleep -Milliseconds 300; Shot 'selected'
# 3) 같은 지점을 잡고 드래그로 +150,+40 이동
Drag $gx $gy ($gx + 150) ($gy + 40)
Start-Sleep -Milliseconds 300; Shot 'moved'
# 4) 오른쪽 아래 핸들을 잡아 크기 키우기 (이동 후 사각형의 우하단 = rx2+150, ry2+40)
Drag ($rx2 + 150) ($ry2 + 40) ($rx2 + 230) ($ry2 + 90)
Start-Sleep -Milliseconds 300; Shot 'resized'
# 5) 번호 스탬프를 클릭해 선택하고 방향키로 이동, 색 바꾸기
Click ($x0 + $w*0.3) ($y0 + $hh*0.2)
Keys '{RIGHT 5}'; Keys '+{DOWN}'
# 6) Delete → 사라짐, Ctrl+Z → 복귀
Keys '{DELETE}'; Start-Sleep -Milliseconds 300; Shot 'deleted'
Keys '^z'; Start-Sleep -Milliseconds 300; Shot 'undone'
# 7) 복사본 저장
Keys '{ESC}'  # 선택 해제
Keys '^c'; Start-Sleep -Milliseconds 700
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img) { $img.Save("$Out-clipboard.png"); $log += "clipboard: $($img.Width)x$($img.Height) saved" } else { $log += "clipboard: none" }
Keys '{ESC}'; Start-Sleep -Milliseconds 500
$log += "editor still open: $((Get-Process shotbox).MainWindowHandle -ne 0)"
$errlog = "$env:LOCALAPPDATA\shotbox\error.log"
if (Test-Path $errlog) { $log += "error.log:"; $log += (Get-Content $errlog -Tail 15) } else { $log += "error.log: none" }
$log | Set-Content "$Out.txt" -Encoding utf8
