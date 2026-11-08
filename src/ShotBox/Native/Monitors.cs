using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using static ShotBox.Native.NativeMethods;

namespace ShotBox.Native;

/// <summary>모니터 하나. 좌표는 전부 물리 픽셀(가상 화면 기준).</summary>
public sealed record MonitorInfo(IntPtr Handle, Int32Rect Bounds, Int32Rect WorkArea, uint Dpi, bool IsPrimary, string DeviceName)
{
    public double Scale => Dpi / 96.0;
}

/// <summary>
/// 캡처 시점마다 모니터 배치와 배율을 새로 읽는다. 앱 시작 때 읽어 둔 값을 쓰지 않는 이유는
/// RDP 재접속·모니터 연결 변경으로 배율과 배치가 바뀌기 때문이다(2026-11-08 크로스 검수 C1).
/// </summary>
public static class Monitors
{
    public static List<MonitorInfo> GetAll()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(h, ref mi)) return true;
            uint dpi = 96;
            if (GetDpiForMonitor(h, MDT_EFFECTIVE_DPI, out var dx, out _) == 0 && dx > 0) dpi = dx;
            list.Add(new MonitorInfo(
                h,
                ToRect(mi.rcMonitor),
                ToRect(mi.rcWork),
                dpi,
                (mi.dwFlags & MONITORINFOF_PRIMARY) != 0,
                mi.szDevice));
            return true;
        }, IntPtr.Zero);

        if (list.Count == 0)
        {
            // 열거 실패 시 최소한 주 모니터 크기로라도 동작하게 한다.
            var w = (int)SystemParameters.PrimaryScreenWidth;
            var hgt = (int)SystemParameters.PrimaryScreenHeight;
            list.Add(new MonitorInfo(IntPtr.Zero, new Int32Rect(0, 0, w, hgt), new Int32Rect(0, 0, w, hgt), 96, true, "FALLBACK"));
        }
        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Bounds.X).ToList();
    }

    public static Int32Rect Union(IEnumerable<MonitorInfo> monitors)
    {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var m in monitors)
        {
            l = Math.Min(l, m.Bounds.X);
            t = Math.Min(t, m.Bounds.Y);
            r = Math.Max(r, m.Bounds.X + m.Bounds.Width);
            b = Math.Max(b, m.Bounds.Y + m.Bounds.Height);
        }
        return new Int32Rect(l, t, r - l, b - t);
    }

    public static MonitorInfo FromPoint(List<MonitorInfo> monitors, int x, int y)
    {
        var h = MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);
        return monitors.FirstOrDefault(m => m.Handle == h) ?? monitors[0];
    }

    public static (int X, int Y) CursorPosition()
    {
        GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    public static Int32Rect Clamp(Int32Rect r, Int32Rect bounds)
    {
        int x1 = Math.Max(r.X, bounds.X);
        int y1 = Math.Max(r.Y, bounds.Y);
        int x2 = Math.Min(r.X + r.Width, bounds.X + bounds.Width);
        int y2 = Math.Min(r.Y + r.Height, bounds.Y + bounds.Height);
        if (x2 <= x1 || y2 <= y1) return Int32Rect.Empty;
        return new Int32Rect(x1, y1, x2 - x1, y2 - y1);
    }

    private static Int32Rect ToRect(RECT r) => new(r.Left, r.Top, r.Width, r.Height);
}
