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
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly MonitorInfo _mon;
    private readonly CaptureService _service;
    private bool _dragging;
    private (int X, int Y) _start;
    private Int32Rect _selection = Int32Rect.Empty;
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
        UpdateDim(Int32Rect.Empty);

        HintText.Text = $"드래그해서 영역 선택 · 우클릭/Esc 취소 · 이 모니터 {w}×{h} px · 배율 {Math.Round(mon.Scale * 100)}%";

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) =>
        {
            // WPF가 Loaded 뒤에도 DIP 기준으로 창을 옮길 수 있어 큐 맨 뒤에서 한 번 더 물리 픽셀로 고정한다.
            Dispatcher.BeginInvoke(() => { Place(); _ready = true; }, System.Windows.Threading.DispatcherPriority.Loaded);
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
            if (e.Key == Key.Escape || (e.Key == Key.System && e.SystemKey == Key.F4)) { _service.Cancel(); e.Handled = true; }
        };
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
        if (!_dragging)
        {
            if (!IsActive && IsMouseOver) Activate();
            return;
        }
        var cur = Monitors.CursorPosition();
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
        Canvas.SetLeft(SelBorder, local.X - 1);
        Canvas.SetTop(SelBorder, local.Y - 1);
        SelBorder.Width = local.Width + 2;
        SelBorder.Height = local.Height + 2;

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
