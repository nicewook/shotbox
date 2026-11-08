# shotbox 기능 테스트: 단축키 → 캡처 → 히스토리/클립보드/스크린샷 확인
# powershell -STA -File test-hotkey.ps1 <keys> <outprefix>
param([string]$Keys = '%+2', [string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\run")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
"@
[void][Dpi]::SetProcessDPIAware()
$log = @()
$hist = "$env:LOCALAPPDATA\shotbox\history"
$before = @(Get-ChildItem $hist -ErrorAction SilentlyContinue | ForEach-Object Name)
[System.Windows.Forms.SendKeys]::SendWait($Keys)
Start-Sleep -Seconds 3
$after = @(Get-ChildItem $hist -ErrorAction SilentlyContinue | ForEach-Object Name)
$new = $after | Where-Object { $before -notcontains $_ }
$log += "keys: $Keys"
$log += "new history files: $($new -join ', ')"
foreach ($n in $new) { $bmp = [System.Drawing.Image]::FromFile("$hist\$n"); $log += "  $n => $($bmp.Width)x$($bmp.Height)"; $bmp.Dispose() }
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img) { $log += "clipboard image: $($img.Width)x$($img.Height)" } else { $log += "clipboard image: none" }
# 화면 스크린샷 (가상 화면 전체)
$vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
$shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
$g = [System.Drawing.Graphics]::FromImage($shot)
$g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size)
$g.Dispose(); $shot.Save("$Out.png"); $shot.Dispose()
$log += "screenshot: $Out.png ($($vb.Width)x$($vb.Height))"
$procs = Get-Process shotbox -ErrorAction SilentlyContinue | ForEach-Object { "pid $($_.Id) title '$($_.MainWindowTitle)'" }
$log += "process: $($procs -join '; ')"
$errlog = "$env:LOCALAPPDATA\shotbox\error.log"
if (Test-Path $errlog) { $log += "error.log:"; $log += (Get-Content $errlog -Tail 12) } else { $log += "error.log: none" }
$log | Set-Content "$Out.txt" -Encoding utf8
