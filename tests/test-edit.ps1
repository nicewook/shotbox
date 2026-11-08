# shotbox 편집기 테스트. "shotbox — " 제목 창을 찾아 포그라운드로 올리고, 그 창 기준 좌표로 도구를 조작한다.
# 포그라운드가 shotbox가 아니면 키를 보내지 않고 중단한다(다른 앱에 입력이 들어가는 사고 방지).
param([string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\edit")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public const uint DOWN = 0x0002, UP = 0x0004, MOVE = 0x0001;
  public static string Title(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
  public static IntPtr FindShotbox() {
    IntPtr found = IntPtr.Zero;
    EnumWindows((h, l) => { if (IsWindowVisible(h) && Title(h).StartsWith("shotbox —")) { found = h; return false; } return true; }, IntPtr.Zero);
    return found;
  }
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
function Click($x, $y) { Guard; [void][Win]::SetCursorPos([int]$x, [int]$y); Start-Sleep -Milliseconds 120; [Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 250 }
function AbsMove($x, $y) {
  # MOUSEEVENTF_ABSOLUTE|MOVE: 가상 화면 기준 0..65535 정규화 좌표
  $vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $nx = [int](($x - $vb.Left) * 65535 / ($vb.Width - 1)); $ny = [int](($y - $vb.Top) * 65535 / ($vb.Height - 1))
  [Win]::mouse_event(0x8001, $nx, $ny, 0, [UIntPtr]::Zero)
}
function Drag($x1, $y1, $x2, $y2) {
  Guard
  AbsMove $x1 $y1; Start-Sleep -Milliseconds 150
  [Win]::mouse_event([Win]::DOWN,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 120
  for ($i = 1; $i -le 12; $i++) { AbsMove ($x1 + ($x2-$x1)*$i/12) ($y1 + ($y2-$y1)*$i/12); Start-Sleep -Milliseconds 40 }
  Start-Sleep -Milliseconds 150; [Win]::mouse_event([Win]::UP,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 350
}
function Keys($k) { Guard; [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 300 }

$proc = Get-Process shotbox -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
$h = if ($proc) { [IntPtr]$proc.MainWindowHandle } else { [IntPtr]::Zero }
if ($h -eq [IntPtr]::Zero) { $log += "ABORT: shotbox editor window not found"; $log | Set-Content "$Out.txt" -Encoding utf8; exit 2 }
[void][Win]::SetForegroundWindow($h); Start-Sleep -Milliseconds 500
$r = New-Object Win+RECT; [void][Win]::GetWindowRect($h, [ref]$r)
$log += "editor window: '$([Win]::Title($h))' rect L$($r.L) T$($r.T) R$($r.R) B$($r.B)"
$log += "foreground: '$(Fg)'"
Guard
# 캔버스 영역 추정: 툴바(2줄, ~75 DIP) 아래 ~ 섬네일(104 DIP)+상태줄(26 DIP) 위. 150% 가정 없이 창 크기 비율로 잡는다.
$W = $r.R - $r.L; $H = $r.B - $r.T
$cx = $r.L + $W / 2
$cy = $r.T + 0.46 * $H
# 1000x600 이미지가 1:1로 가운데 있다고 보고 그 안쪽 ±380 × ±220 만 쓴다
$x0 = $cx - 380; $y0 = $cy - 220; $w = 760; $hh = 440
$log += "canvas center est. ($cx,$cy), work rect ($x0,$y0) ${w}x${hh}"

Click ($cx) ($cy)                                                                  # 포커스(클릭만 → 도형 없음)
Keys 'a'; Drag ($x0) ($y0) ($x0 + $w*0.6) ($y0 + $hh*0.5)                          # 화살표
Keys 'n'; Click ($x0 + $w*0.25) ($y0 + $hh*0.3)                                    # 번호 1
Keys 'n'; Click ($x0 + $w*0.35) ($y0 + $hh*0.3)                                    # 번호 2
Keys 'r'; Drag ($x0 + $w*0.1) ($y0 + $hh*0.55) ($x0 + $w*0.5) ($y0 + $hh*0.9)      # 둥근 사각형
Keys 'l'; Drag ($x0 + $w*0.6) ($y0 + $hh*0.9) ($x0 + $w*0.95) ($y0 + $hh*0.6)      # 선
Keys 'm'; Drag ($x0 + $w*0.65) ($y0 + $hh*0.1) ($x0 + $w*0.95) ($y0 + $hh*0.4)     # 모자이크
Keys 't'; Click ($x0 + $w*0.05) ($y0 + $hh*0.15)                                   # 텍스트
Keys '한글 텍스트 test 123'; Keys '{ESC}'
Start-Sleep -Milliseconds 400
Shot 'annotated'
$log += "foreground after edits: '$(Fg)'"
Keys '^c'; Start-Sleep -Milliseconds 700
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img) { $img.Save("$Out-clipboard.png"); $log += "clipboard after Ctrl+C: $($img.Width)x$($img.Height) saved" } else { $log += "clipboard after Ctrl+C: none" }
Keys '^z'; Keys '^z'; Start-Sleep -Milliseconds 300
Shot 'undo2'
Keys '^y'; Start-Sleep -Milliseconds 300
Keys 'c'; Drag ($x0 + $w*0.05) ($y0 + $hh*0.05) ($x0 + $w*0.7) ($y0 + $hh*0.7)     # 크롭 → 494x286 기대(1:1일 때)
Start-Sleep -Milliseconds 400
Shot 'cropped'
Keys '^c'; Start-Sleep -Milliseconds 700
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img) { $img.Save("$Out-cropped-clipboard.png"); $log += "clipboard after crop: $($img.Width)x$($img.Height) (expected ~$([int]($w*0.65))x$([int]($hh*0.65)))" } else { $log += "clipboard after crop: none" }
Keys '{ESC}'; Start-Sleep -Milliseconds 500
$log += "editor still open: $((Get-Process shotbox).MainWindowHandle -ne 0)"
$errlog = "$env:LOCALAPPDATA\shotbox\error.log"
if (Test-Path $errlog) { $log += "error.log:"; $log += (Get-Content $errlog -Tail 15) } else { $log += "error.log: none" }
$log | Set-Content "$Out.txt" -Encoding utf8
