# 단축키 도착 여부를 N회 반복 측정. 각 회차: 키 전송 → 1.5초 대기 → trace.log의 WM_HOTKEY 줄 수 증가 확인
param([string]$Keys = '^%2', [int]$N = 5, [string]$Out = "$env:USERPROFILE\scratchpad\shotbox-test\hk")
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class KB {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
  public static string Fg() { var sb = new System.Text.StringBuilder(256); GetWindowText(GetForegroundWindow(), sb, 256); return sb.ToString(); }
}
"@
$trace = "$env:LOCALAPPDATA\shotbox\trace.log"
function Count() { if (Test-Path $trace) { @(Select-String -Path $trace -Pattern 'WM_HOTKEY').Count } else { 0 } }
$log = @("foreground: '$([KB]::Fg())'")
for ($i = 1; $i -le $N; $i++) {
  $c0 = Count
  [System.Windows.Forms.SendKeys]::SendWait($Keys); Start-Sleep -Milliseconds 1500
  $c1 = Count
  $log += "SendKeys #$i : $c0 -> $c1 $(if ($c1 -gt $c0) {'OK'} else {'MISSED'})"
  [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 800   # 오버레이/편집기 닫기
}
# keybd_event로 Ctrl+Alt+2 직접 전송 (vk: Ctrl 0x11, Alt 0x12, '2' 0x32)
for ($i = 1; $i -le $N; $i++) {
  $c0 = Count
  [KB]::keybd_event(0x11,0,0,[UIntPtr]::Zero); [KB]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [KB]::keybd_event(0x32,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 60
  [KB]::keybd_event(0x32,0,2,[UIntPtr]::Zero); [KB]::keybd_event(0x12,0,2,[UIntPtr]::Zero); [KB]::keybd_event(0x11,0,2,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 1500
  $c1 = Count
  $log += "keybd_event Ctrl+Alt+2 #$i : $c0 -> $c1 $(if ($c1 -gt $c0) {'OK'} else {'MISSED'})"
  [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 800
}
$log | Set-Content "$Out.txt" -Encoding utf8
