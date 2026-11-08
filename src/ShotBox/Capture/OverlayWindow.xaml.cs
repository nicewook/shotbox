using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotBox.Native;
using static ShotBox.Native.NativeMethods;

namespace ShotBox.Capture;

/// <summary>
/// 모니터 하나를 덮는 오버레이. 모니터마다 하나씩 띄운다(혼합 배율 대응).
/// 창 위치·크기는 WPF DIP가 아니라 SetWindowPos로 물리 픽셀을 직접 넣는다(dotnet/wpf #3105 회피).
/// 마우스 좌표도 WPF 이벤트 대신 GetCursorPos(물리 픽셀)를 쓴다.
/// 호버 중에는 커서 가이드라인과 커서 아래 창(Ctrl: 컨트롤) 하이라이트를 보여 주고, 클릭(드래그 없이)하면 그 창을 캡처한다.
/// </summary>
public partial class OverlayWindow : Window
{
    private const int ClickTolerance = 4; // 이 이하로 움직였으면 드래그가 아니라 클릭

    private readonly MonitorInfo _mon;
    private readonly CaptureService _service;
    private bool _dragging;
    private (int X, int Y) _start;
    private Int32Rect _selection = Int32Rect.Empty;
    private Int32Rect _hover = Int32Rect.Empty;
    private bool _ready; // 배치가 끝난 뒤의 DpiChanged만 "접속 중 배율 변경"으로 본다

    public MonitorInfo Monitor => _mon;

    public OverlayWindow(MonitorInfo mon, BitmapSource slice, CaptureService service)
    {
        InitializeComponent();
        _mon = mon;
        _service = service;

        int w = mon.Bounds.Width, h = mon.Bounds.Height;
        Frozen.Source = slice;
        Frozen.Width = w;
        Frozen.Height = h;
        Board.Width = w;
        Board.Height = h;
        Board.LayoutTransform = new ScaleTransform(96.0 / mon.Dpi, 96.0 / mon.Dpi);
        GuideH.X1 = 0; GuideH.X2 = w;
        GuideV.Y1 = 0; GuideV.Y2 = h;
        UpdateDim(Int32Rect.Empty);

        HintText.Text = $"드래그: 영역 선택 · 클릭: 하이라이트된 창 캡처 (Ctrl: 컨트롤 단위) · 우클릭/Esc 취소 · {w}×{h} px · {Math.Round(mon.Scale * 100)}%";

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) =>
        {
            // WPF가 Loaded 뒤에도 DIP 기준으로 창을 옮길 수 있어 큐 맨 뒤에서 한 번 더 물리 픽셀로 고정한다.
            Dispatcher.BeginInvoke(() => { Place(); _ready = true; UpdateHover(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            PositionHint();
        };
        DpiChanged += (_, e) =>
        {
            // 창이 처음 뜰 때도 WPF가 DpiChanged를 한 번 보낸다(주 모니터 96 → 실제 모니터). 그건 보드 변환만 맞춘다.
            if (!_ready)
            {
                Board.LayoutTransform = new ScaleTransform(96.0 / e.NewDpi.PixelsPerInchX, 96.0 / e.NewDpi.PixelsPerInchY);
                return;
            }
            // 오버레이가 떠 있는 동안 배율이 바뀌면(RDP 재접속 등) 얼린 화면과 좌표가 더는 맞지 않는다. 취소하고 다시 시작하게 한다.
            _service.Cancel();
        };
        // Alt+F4 등으로 창이 닫히면 서비스에 알려 _busy가 남지 않게 한다(코드검수 H1).
        Closed += (_, _) => _service.OverlayClosed(this);

        PreviewMouseLeftButtonDown += OnDown;
        PreviewMouseMove += OnMove;
        PreviewMouseLeftButtonUp += OnUp;
        PreviewMouseRightButtonUp += (_, _) => _service.Cancel();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.System && e.SystemKey == Key.F4)) { _service.Cancel(); e.Handled = true; return; }
            if (e.Key is Key.LeftCtrl or Key.RightCtrl) UpdateHover();
        };
        PreviewKeyUp += (_, e) => { if (e.Key is Key.LeftCtrl or Key.RightCtrl) UpdateHover(); };
        MouseLeave += (_, _) => { if (!_dragging) HideHover(); };
    }

    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, HWND_TOPMOST, _mon.Bounds.X, _mon.Bounds.Y, _mon.Bounds.Width, _mon.Bounds.Height, SWP_SHOWWINDOW);
    }

    private void PositionHint()
    {
        Hint.UpdateLayout();
        double dipW = _mon.Bounds.Width / _mon.Scale;
        Canvas.SetLeft(Hint, Math.Max(8, (dipW - Hint.ActualWidth) / 2));
        Canvas.SetTop(Hint, 24);
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsActive) Activate();
        _start = Monitors.CursorPosition();
        _dragging = true;
        Hint.Visibility = Visibility.Collapsed;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var cur = Monitors.CursorPosition();
        UpdateGuides(cur);
        if (!_dragging)
        {
            if (!IsActive && IsMouseOver) Activate();
            UpdateHover(cur);
            return;
        }
        if (Math.Abs(cur.X - _start.X) <= ClickTolerance && Math.Abs(cur.Y - _start.Y) <= ClickTolerance) return; // 아직 클릭 범위
        HideHover();
        int x1 = Math.Min(_start.X, cur.X), y1 = Math.Min(_start.Y, cur.Y);
        int x2 = Math.Max(_start.X, cur.X), y2 = Math.Max(_start.Y, cur.Y);
        _selection = Monitors.Clamp(new Int32Rect(x1, y1, x2 - x1, y2 - y1), _mon.Bounds);
        Render();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        var cur = Monitors.CursorPosition();
        bool isClick = Math.Abs(cur.X - _start.X) <= ClickTolerance && Math.Abs(cur.Y - _start.Y) <= ClickTolerance;
        if (isClick)
        {
            _selection = Int32Rect.Empty;
            Render();
            // 클릭: 하이라이트된 창을 캡처
            if (!_hover.IsEmpty && _hover.Width >= 2 && _hover.Height >= 2)
            {
                _service.CompleteRegion(_hover);
                return;
            }
            Hint.Visibility = Visibility.Visible;
            UpdateHover(cur);
            return;
        }
        // 마지막 이동 이벤트가 합쳐져 빠졌을 수 있으므로 뗀 지점으로 선택을 한 번 더 맞춘다
        {
            int x1 = Math.Min(_start.X, cur.X), y1 = Math.Min(_start.Y, cur.Y);
            int x2 = Math.Max(_start.X, cur.X), y2 = Math.Max(_start.Y, cur.Y);
            _selection = Monitors.Clamp(new Int32Rect(x1, y1, x2 - x1, y2 - y1), _mon.Bounds);
        }
        if (_selection.Width >= 2 && _selection.Height >= 2)
        {
            _service.CompleteRegion(_selection);
        }
        else
        {
            _selection = Int32Rect.Empty;
            Render();
            Hint.Visibility = Visibility.Visible;
        }
    }

    // ─── 가이드라인 ────────────────────────────────────────────

    private void UpdateGuides((int X, int Y) cur)
    {
        int lx = cur.X - _mon.Bounds.X, ly = cur.Y - _mon.Bounds.Y;
        if (lx < 0 || ly < 0 || lx >= _mon.Bounds.Width || ly >= _mon.Bounds.Height)
        {
            GuideH.Visibility = GuideV.Visibility = Visibility.Collapsed;
            return;
        }
        GuideH.Y1 = GuideH.Y2 = ly + 0.5;
        GuideV.X1 = GuideV.X2 = lx + 0.5;
        GuideH.Visibility = GuideV.Visibility = Visibility.Visible;
    }

    // ─── 창 자동 인식 ──────────────────────────────────────────

    private void UpdateHover() => UpdateHover(Monitors.CursorPosition());

    private void UpdateHover((int X, int Y) cur)
    {
        if (_dragging) return;
        if (cur.X < _mon.Bounds.X || cur.Y < _mon.Bounds.Y || cur.X >= _mon.Bounds.X + _mon.Bounds.Width || cur.Y >= _mon.Bounds.Y + _mon.Bounds.Height)
        {
            HideHover();
            return;
        }
        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var item = _service.WindowAt(cur.X, cur.Y, control);
        if (item is null) { HideHover(); return; }
        var r = Monitors.Clamp(item.Bounds, _mon.Bounds);
        if (r.IsEmpty || r.Width < 2 || r.Height < 2) { HideHover(); return; }
        _hover = r;

        var local = new Int32Rect(r.X - _mon.Bounds.X, r.Y - _mon.Bounds.Y, r.Width, r.Height);
        Hover.Visibility = Visibility.Visible;
        Canvas.SetLeft(Hover, local.X);
        Canvas.SetTop(Hover, local.Y);
        Hover.Width = local.Width;
        Hover.Height = local.Height;

        string title = string.IsNullOrWhiteSpace(item.Title) ? (control ? "컨트롤" : "창") : item.Title;
        if (title.Length > 48) title = title[..48] + "…";
        HoverText.Text = $"{title} · {r.Width}×{r.Height} px · 클릭하면 캡처";
        HoverTag.Visibility = Visibility.Visible;
        HoverTag.UpdateLayout();
        double s = _mon.Scale;
        double left = local.X / s + 4;
        double top = local.Y / s - HoverTag.ActualHeight - 4;
        if (top < 0) top = local.Y / s + 4;
        Canvas.SetLeft(HoverTag, Math.Max(0, left));
        Canvas.SetTop(HoverTag, Math.Max(0, top));
    }

    private void HideHover()
    {
        _hover = Int32Rect.Empty;
        Hover.Visibility = Visibility.Collapsed;
        HoverTag.Visibility = Visibility.Collapsed;
    }

    // ─── 선택 표시 ────────────────────────────────────────────

    private void Render()
    {
        if (_selection.IsEmpty || _selection.Width == 0 || _selection.Height == 0)
        {
            UpdateDim(Int32Rect.Empty);
            SelBorder.Visibility = Visibility.Collapsed;
            SizeTag.Visibility = Visibility.Collapsed;
            return;
        }
        var local = new Int32Rect(_selection.X - _mon.Bounds.X, _selection.Y - _mon.Bounds.Y, _selection.Width, _selection.Height);
        UpdateDim(local);

        SelBorder.Visibility = Visibility.Visible;
        Canvas.SetLeft(SelBorder, local.X - 1.5);
        Canvas.SetTop(SelBorder, local.Y - 1.5);
        SelBorder.Width = local.Width + 3;
        SelBorder.Height = local.Height + 3;

        SizeText.Text = $"{_selection.Width} × {_selection.Height} px · {Math.Round(_mon.Scale * 100)}%";
        SizeTag.Visibility = Visibility.Visible;
        SizeTag.UpdateLayout();
        double s = _mon.Scale;
        double left = local.X / s;
        double top = (local.Y + local.Height) / s + 6;
        double dipH = _mon.Bounds.Height / s;
        if (top + SizeTag.ActualHeight > dipH) top = local.Y / s - SizeTag.ActualHeight - 6;
        if (top < 0) top = local.Y / s + 6;
        Canvas.SetLeft(SizeTag, Math.Max(0, left));
        Canvas.SetTop(SizeTag, Math.Max(0, top));
    }

    private void UpdateDim(Int32Rect hole)
    {
        var full = new RectangleGeometry(new Rect(0, 0, _mon.Bounds.Width, _mon.Bounds.Height));
        if (hole.IsEmpty || hole.Width == 0 || hole.Height == 0)
        {
            Dim.Data = full;
            return;
        }
        var cut = new RectangleGeometry(new Rect(hole.X, hole.Y, hole.Width, hole.Height));
        Dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, cut);
    }
}
