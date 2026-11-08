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

    public CaptureService(App app) => _app = app;

    public void StartRegion()
    {
        if (_busy) return;
        _busy = true;
        try
        {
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
            foreach (var o in _overlays) o.Show();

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
        if (rel.IsEmpty) { _busy = false; return; }

        var img = new CroppedBitmap(_frozen, rel);
        img.Freeze();
        _frozen = null;
        Finish(img);
    }

    public void Cancel()
    {
        CloseOverlays();
        _frozen = null;
        _busy = false;
    }

    public void CaptureActiveWindow()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var monitors = Monitors.GetAll();
            var vb = Monitors.Union(monitors);
            var rect = ScreenCapture.ForegroundWindowBounds(vb);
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
                var editor = new EditorWindow(image, historyPath);
                editor.Show();
                // 단축키를 누른 순간 다른 앱이 포그라운드라 활성화가 거부될 수 있어 Topmost를 잠깐 켰다 끈다.
                editor.Topmost = true;
                editor.Activate();
                editor.Topmost = false;
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void CloseOverlays()
    {
        foreach (var o in _overlays)
        {
            try { o.Close(); } catch { }
        }
        _overlays.Clear();
    }
}
