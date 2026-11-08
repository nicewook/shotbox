using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using static ShotBox.Native.NativeMethods;

namespace ShotBox.Native;

/// <summary>
/// 오버레이를 띄우기 직전의 창 배치. 오버레이가 화면을 덮으면 WindowFromPoint가 우리 창을 돌려주므로,
/// 그 전에 z순서대로 최상위 창 목록을 찍어 두고 호버 때 "그 점을 포함하는 가장 위 창"을 고른다.
/// 자식 컨트롤(HWND)은 필요할 때 창별로 한 번만 열거한다(Chrome·VS Code처럼 자식 HWND가 없는 앱은 창 단위만).
/// </summary>
public sealed class WindowSnapshot
{
    public sealed record Item(IntPtr Hwnd, Int32Rect Bounds, string Title);

    private readonly List<Item> _top = new();
    private readonly Dictionary<IntPtr, List<Item>> _children = new();
    private WindowSnapshot() { }

    public static WindowSnapshot Take(uint selfPid)
    {
        var s = new WindowSnapshot();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            // 자기 프로세스 창(편집기)은 제외하지 않는다: 스냅샷은 오버레이 생성 전이라 편집기 위에 커서를 두면 편집기가 잡혀야 한다(2차 검수 M4).
            if (IsCloaked(h)) return true;
            var ex = GetWindowLong(h, GWL_EXSTYLE);
            if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
            if ((ex & WS_EX_TRANSPARENT) != 0 && (ex & WS_EX_LAYERED) != 0) return true; // 클릭 통과 오버레이(화면 필터 등)는 전체 화면을 덮어 항상 잡힌다(2차 검수 M5)
            var r = Bounds(h, useDwm: true);
            if (r.Width < 8 || r.Height < 8) return true;
            s._top.Add(new Item(h, r, Title(h)));
            return true;
        }, IntPtr.Zero);
        return s;
    }

    /// <summary>점 아래의 창(또는 Ctrl일 때 자식 컨트롤) 영역. 없으면 null.</summary>
    public Item? At(int x, int y, bool control)
    {
        foreach (var t in _top)
        {
            if (!Contains(t.Bounds, x, y)) continue;
            if (!control) return t;
            Item? best = null;
            long bestArea = long.MaxValue;
            foreach (var c in Children(t.Hwnd))
            {
                if (!Contains(c.Bounds, x, y)) continue;
                long area = (long)c.Bounds.Width * c.Bounds.Height;
                if (area < bestArea && c.Bounds.Width >= 12 && c.Bounds.Height >= 12) { best = c; bestArea = area; }
            }
            return best ?? t;
        }
        return null;
    }

    private List<Item> Children(IntPtr parent)
    {
        if (_children.TryGetValue(parent, out var list)) return list;
        list = new List<Item>();
        EnumChildWindows(parent, (h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var r = Bounds(h, useDwm: false);
            if (r.Width >= 4 && r.Height >= 4) list.Add(new Item(h, r, Title(h)));
            return true;
        }, IntPtr.Zero);
        _children[parent] = list;
        return list;
    }

    private static bool Contains(Int32Rect r, int x, int y) => x >= r.X && y >= r.Y && x < r.X + r.Width && y < r.Y + r.Height;

    private static bool IsCloaked(IntPtr h)
    {
        return DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    private static Int32Rect Bounds(IntPtr h, bool useDwm)
    {
        RECT rc;
        if (!useDwm || DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out rc, Marshal.SizeOf<RECT>()) != 0 || rc.Width <= 0)
        {
            if (!GetWindowRect(h, out rc)) return Int32Rect.Empty;
        }
        return new Int32Rect(rc.Left, rc.Top, rc.Width, rc.Height);
    }

    private static string Title(IntPtr h)
    {
        int len = GetWindowTextLength(h);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }
}
