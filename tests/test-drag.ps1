# shotbox 영역 캡처 테스트: 단축키 → 마우스 드래그 → 결과 확인
# powershell -STA -File test-drag.ps1 x1 y1 x2 y2 outprefix
param([int]$X1 = 300, [int]$Y1 = 300, [int]$X2 = 900, [int]$Y2 = 700, [string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\drag", [string]$Keys = '%+4')
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
  public const uint DOWN = 0x0002, UP = 0x0004, MOVE = 0x0001;
}
"@
[void][Win]::SetProcessDPIAware()
$log = @()
$hist = "$env:LOCALAPPDATA\shotbox\history"
$before = @(Get-ChildItem $hist -ErrorAction SilentlyContinue | ForEach-Object Name)
[System.Windows.Forms.SendKeys]::SendWait($Keys)
Start-Sleep -Milliseconds 1500
# 오버레이가 떠 있는 상태를 찍어 둔다
$vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
$shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
$g = [System.Drawing.Graphics]::FromImage($shot); $g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size); $g.Dispose()
$shot.Save("$Out-overlay.png"); $shot.Dispose()
[void][Win]::SetCursorPos($X1, $Y1); Start-Sleep -Milliseconds 200
[Win]::mouse_event([Win]::DOWN, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 150
$steps = 12
for ($i = 1; $i -le $steps; $i++) {
  $x = $X1 + [int](($X2 - $X1) * $i / $steps); $y = $Y1 + [int](($Y2 - $Y1) * $i / $steps)
  [void][Win]::SetCursorPos($x, $y); [Win]::mouse_event([Win]::MOVE, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 40
}
Start-Sleep -Milliseconds 400
# 드래그 중 화면(선택 사각형·크기 표시)
$shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
$g = [System.Drawing.Graphics]::FromImage($shot); $g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size); $g.Dispose()
$shot.Save("$Out-dragging.png"); $shot.Dispose()
[Win]::mouse_event([Win]::UP, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Seconds 3
$after = @(Get-ChildItem $hist -ErrorAction SilentlyContinue | ForEach-Object Name)
$new = $after | Where-Object { $before -notcontains $_ }
$log += "drag: ($X1,$Y1) -> ($X2,$Y2) expected $($X2-$X1)x$($Y2-$Y1)"
$log += "new history files: $($new -join ', ')"
foreach ($n in $new) { $bmp = [System.Drawing.Image]::FromFile("$hist\$n"); $log += "  $n => $($bmp.Width)x$($bmp.Height)"; $bmp.Dispose() }
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img) { $log += "clipboard image: $($img.Width)x$($img.Height)" } else { $log += "clipboard image: none" }
$shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
$g = [System.Drawing.Graphics]::FromImage($shot); $g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size); $g.Dispose()
$shot.Save("$Out-editor.png"); $shot.Dispose()
$procs = Get-Process shotbox -ErrorAction SilentlyContinue | ForEach-Object { "pid $($_.Id) title '$($_.MainWindowTitle)'" }
$log += "process: $($procs -join '; ')"
$errlog = "$env:LOCALAPPDATA\shotbox\error.log"
if (Test-Path $errlog) { $log += "error.log:"; $log += (Get-Content $errlog -Tail 12) } else { $log += "error.log: none" }
$log | Set-Content "$Out.txt" -Encoding utf8
