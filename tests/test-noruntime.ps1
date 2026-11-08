# 런타임 없는 PC 흉내: DOTNET_ROOT를 빈 폴더로 돌려 apphost가 설치 안내 창을 띄우는지 본다.
param([string]$Exe, [string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\noruntime")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class Dpi { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }
"@
[void][Dpi]::SetProcessDPIAware()
$log = @()
$empty = Join-Path $env:TEMP 'shotbox-empty-dotnet'
New-Item -ItemType Directory -Force $empty | Out-Null
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $Exe
$psi.UseShellExecute = $false
$psi.Environment['DOTNET_ROOT'] = $empty
$psi.Environment['DOTNET_ROOT_X64'] = $empty
$p = [System.Diagnostics.Process]::Start($psi)
Start-Sleep -Seconds 4
$log += "exited: $($p.HasExited) exitcode: $(if ($p.HasExited) { $p.ExitCode } else { 'running' })"
$titles = Get-Process | Where-Object { $_.MainWindowTitle -and $_.MainWindowTitle -match 'NET|shotbox|런타임|Runtime' } | ForEach-Object { "$($_.ProcessName): '$($_.MainWindowTitle)'" }
$log += "windows: $($titles -join ' | ')"
$vb = [System.Windows.Forms.SystemInformation]::VirtualScreen
$shot = New-Object System.Drawing.Bitmap $vb.Width, $vb.Height
$g = [System.Drawing.Graphics]::FromImage($shot); $g.CopyFromScreen($vb.Location, [System.Drawing.Point]::Empty, $vb.Size); $g.Dispose()
$shot.Save("$Out.png"); $shot.Dispose()
if (-not $p.HasExited) { $p.Kill() }
$log | Set-Content "$Out.txt" -Encoding utf8
