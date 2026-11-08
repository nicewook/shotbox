using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotBox.Native;
using static ShotBox.Native.NativeMethods;

namespace ShotBox.Capture;

/// <summary>
/// 화면을 물리 픽셀 그대로 복사한다. 영역 캡처는 BitBlt(SRCCOPY|CAPTUREBLT)이고,
/// 활성 창 캡처도 1차에서는 같은 방식으로 화면의 창 영역을 복사한다(위에 겹친 항상-위 창이 함께 찍힘).
/// WGC(Windows.Graphics.Capture) 전환은 RDP 실측 뒤 결정(2026-11-08 크로스 검수 C4).
/// </summary>
public static class ScreenCapture
{
    public static BitmapSource CaptureRect(Int32Rect r)
    {
        if (r.Width <= 0 || r.Height <= 0) throw new ArgumentException("빈 영역", nameof(r));
        // System.Drawing.Graphics.CopyFromScreen은 SRCCOPY|CAPTUREBLT 조합을 enum 검증에서 거부하므로 BitBlt를 직접 부른다.
        IntPtr hdcScreen = GetDC(IntPtr.Zero);
        if (hdcScreen == IntPtr.Zero) throw new InvalidOperationException("화면 DC를 얻지 못했습니다.");
        IntPtr hdcMem = IntPtr.Zero, hBmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hdcMem = CreateCompatibleDC(hdcScreen);
            hBmp = CreateCompatibleBitmap(hdcScreen, r.Width, r.Height);
            if (hdcMem == IntPtr.Zero || hBmp == IntPtr.Zero) throw new InvalidOperationException("GDI 비트맵 생성 실패");
            old = SelectObject(hdcMem, hBmp);
            if (!BitBlt(hdcMem, 0, 0, r.Width, r.Height, hdcScreen, r.X, r.Y, SRCCOPY | CAPTUREBLT))
                throw new InvalidOperationException($"BitBlt 실패 (Win32 {Marshal.GetLastWin32Error()})");
            SelectObject(hdcMem, old);
            old = IntPtr.Zero;

            var raw = Imaging.CreateBitmapSourceFromHBitmap(hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // 알파 채널은 BitBlt가 채우지 않으므로 Bgr32로 고정해 투명 픽셀이 생기지 않게 한다.
            var bs = new FormatConvertedBitmap(raw, PixelFormats.Bgr32, null, 0);
            bs.Freeze();
            return bs;
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(hdcMem, old);
            if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
            if (hdcMem != IntPtr.Zero) DeleteDC(hdcMem);
            ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }

    /// <summary>포그라운드 창의 DWM 확장 프레임 경계(물리 픽셀). 우리 프로세스 창이거나 최소화면 null.</summary>
    public static Int32Rect? ForegroundWindowBounds(Int32Rect virtualBounds, IntPtr? target = null)
    {
        var hwnd = target ?? GetForegroundWindow();
        if (hwnd == IntPtr.Zero || IsIconic(hwnd)) return null;

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == (uint)Environment.ProcessId) return null;

        RECT rc;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rc, Marshal.SizeOf<RECT>()) != 0 || rc.Width <= 0 || rc.Height <= 0)
        {
            if (!GetWindowRect(hwnd, out rc)) return null;
        }
        var r = Monitors.Clamp(new Int32Rect(rc.Left, rc.Top, rc.Width, rc.Height), virtualBounds);
        return r.IsEmpty ? null : r;
    }
}
