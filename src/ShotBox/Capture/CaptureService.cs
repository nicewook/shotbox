using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using ShotBox.Editor;
using ShotBox.Native;
using ShotBox.Services;

namespace ShotBox.Capture;

/// <summary>캡처 한 번의 흐름: 화면 얼리기 → 오버레이 → 선택 → 잘라내기 → 클립보드/저장/편집기.</summary>
public sealed class CaptureService
{
    private readonly App _app;
    private readonly List<OverlayWindow> _overlays = new();
    private BitmapSource? _frozen;
    private Int32Rect _virtualBounds;
    private bool _busy;
    private WindowSnapshot? _windows;
    private EditorWindow? _editor; // 편집 창은 하나만 쓴다(2026-12-16 사용자 결정)

    public CaptureService(App app) => _app = app;

    /// <summary>열린 편집 창에 편집 내용이 있는지(업데이트로 다시 시작하기 전에 묻는다).</summary>
    public bool HasEdits => _editor?.HasEdits == true;

    /// <summary>오버레이 호버용: 점 아래 창(control=true면 자식 컨트롤) 영역.</summary>
    public WindowSnapshot.Item? WindowAt(int x, int y, bool control) => _windows?.At(x, y, control);

    public void StartRegion()
    {
        ErrorLog.Trace($"StartRegion busy={_busy}");
        if (_busy) return;
        _busy = true;
        try
        {
            _windows = WindowSnapshot.Take((uint)Environment.ProcessId);
            var monitors = Monitors.GetAll();
            _virtualBounds = Monitors.Union(monitors);
            _frozen = ScreenCapture.CaptureRect(_virtualBounds);

            foreach (var mon in monitors)
            {
                var rel = new Int32Rect(mon.Bounds.X - _virtualBounds.X, mon.Bounds.Y - _virtualBounds.Y, mon.Bounds.Width, mon.Bounds.Height);
                var slice = new CroppedBitmap(_frozen, rel);
                slice.Freeze();
                _overlays.Add(new OverlayWindow(mon, slice, this));
            }
            foreach (var o in _overlays.ToArray()) o.Show(); // Show 중 콜백이 목록을 바꿔도 안전하게

            var (cx, cy) = Monitors.CursorPosition();
            var under = Monitors.FromPoint(monitors, cx, cy);
            (_overlays.FirstOrDefault(o => o.Monitor.Handle == under.Handle) ?? _overlays[0]).Activate();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("start region", ex);
            CloseOverlays();
            _busy = false;
            MessageBox.Show($"화면을 읽지 못했습니다.\n{ex.Message}", "shotbox", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>오버레이에서 선택이 끝났을 때. rect는 가상 화면 기준 물리 픽셀.</summary>
    public void CompleteRegion(Int32Rect screenRect)
    {
        if (_frozen is null) { Cancel(); return; }
        var rel = new Int32Rect(screenRect.X - _virtualBounds.X, screenRect.Y - _virtualBounds.Y, screenRect.Width, screenRect.Height);
        rel = Monitors.Clamp(rel, new Int32Rect(0, 0, _frozen.PixelWidth, _frozen.PixelHeight));
        CloseOverlays();
        _windows = null;
        if (rel.IsEmpty) { _frozen = null; _busy = false; return; }

        // CroppedBitmap은 가상 화면 전체 비트맵을 붙잡고 있으므로 픽셀을 복사해 독립시킨다(코드검수 M5).
        var img = ImageIO.Detach(new CroppedBitmap(_frozen, rel));
        _frozen = null;
        Finish(img);
    }

    public void Cancel()
    {
        CloseOverlays();
        _frozen = null;
        _windows = null;
        _busy = false;
    }

    /// <summary>오버레이가 우리 손을 거치지 않고 닫혔을 때(Alt+F4 등). 아직 목록에 있으면 세션을 취소한다.</summary>
    public void OverlayClosed(OverlayWindow w)
    {
        if (_overlays.Contains(w)) Cancel();
    }

    /// <param name="hwnd">트레이 메뉴처럼 포그라운드가 바뀐 뒤 호출될 때 미리 잡아 둔 창. null이면 지금 포그라운드.</param>
    public void CaptureActiveWindow(IntPtr? hwnd = null)
    {
        ErrorLog.Trace($"CaptureActiveWindow busy={_busy}");
        if (_busy) return;
        _busy = true;
        try
        {
            var monitors = Monitors.GetAll();
            var vb = Monitors.Union(monitors);
            var rect = ScreenCapture.ForegroundWindowBounds(vb, hwnd);
            if (rect is null)
            {
                _busy = false;
                return;
            }
            Finish(ScreenCapture.CaptureRect(rect.Value));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("active window", ex);
            _busy = false;
        }
    }

    public void CaptureMonitorUnderCursor()
    {
        ErrorLog.Trace($"CaptureMonitorUnderCursor busy={_busy}");
        if (_busy) return;
        _busy = true;
        try
        {
            var monitors = Monitors.GetAll();
            var (cx, cy) = Monitors.CursorPosition();
            var mon = Monitors.FromPoint(monitors, cx, cy);
            Finish(ScreenCapture.CaptureRect(mon.Bounds));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("fullscreen", ex);
            _busy = false;
        }
    }

    private void Finish(BitmapSource image)
    {
        try
        {
            var s = _app.Settings;
            if (s.CopyOnCapture) ImageIO.TryCopyToClipboard(image);

            string? historyPath = null;
            try { historyPath = _app.History.Save(image); }
            catch (Exception ex) { ErrorLog.Write("history save", ex); }

            if (s.AutoSave)
            {
                try { ImageIO.SavePng(image, Path.Combine(s.SaveFolder, ImageIO.TimestampName())); }
                catch (Exception ex) { ErrorLog.Write("autosave", ex); }
            }

            if (s.OpenEditor)
            {
                var editor = _editor;
                if (editor is null)
                {
                    editor = new EditorWindow(image, historyPath);
                    editor.Closed += (_, _) => _editor = null;
                    editor.Show();
                    _editor = editor;
                }
                else
                {
                    editor.ShowCapture(image, historyPath);
                }
                // 단축키를 누른 순간 다른 앱이 포그라운드라 활성화가 거부될 수 있어 Topmost를 잠깐 켰다 끈다.
                editor.Topmost = true;
                editor.Activate();
                editor.Topmost = false;
                editor.FocusCanvas();
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void CloseOverlays()
    {
        var list = _overlays.ToArray();
        _overlays.Clear(); // Closed → OverlayClosed 재진입 방지: 먼저 비운다
        foreach (var o in list)
        {
            try { o.Close(); } catch { }
        }
    }
}
