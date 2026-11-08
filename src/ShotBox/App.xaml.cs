using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using ShotBox.Capture;
using ShotBox.Services;
using ShotBox.Tray;

namespace ShotBox;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _signal;
    private HotkeyManager? _hotkeys;
    private TrayIcon? _tray;

    public AppSettings Settings { get; private set; } = new();
    public HistoryStore History { get; private set; } = null!;
    public CaptureService Capture { get; private set; } = null!;

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => ErrorLog.Write("domain", a.ExceptionObject as Exception ?? new Exception("unknown"));

        _mutex = new Mutex(true, @"Local\shotbox-instance", out bool created);
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\shotbox-capture");
        if (!created)
        {
            // 이미 떠 있으면 그 인스턴스에 영역 캡처를 시키고 끝낸다.
            _signal.Set();
            Shutdown();
            return;
        }

        Settings = AppSettings.Load();
        History = new HistoryStore(Settings.HistoryLimit);
        Capture = new CaptureService(this);

        _hotkeys = new HotkeyManager();
        var errors = ApplyHotkeys();

        _tray = new TrayIcon(
            onRegion: () => Capture.StartRegion(),
            onWindow: () => Capture.CaptureActiveWindow(),
            onFullscreen: () => Capture.CaptureMonitorUnderCursor(),
            onSettings: OpenSettings,
            onOpenFolder: OpenSaveFolder,
            onExit: () => Shutdown());
        _tray.SetHotkeyText(Settings);

        var listener = new Thread(() =>
        {
            while (true)
            {
                try { _signal.WaitOne(); }
                catch { return; }
                Dispatcher.BeginInvoke(() => Capture.StartRegion());
            }
        })
        { IsBackground = true, Name = "shotbox-signal" };
        listener.Start();

        if (errors.Count > 0)
        {
            ErrorLog.Write("hotkey register", new InvalidOperationException(string.Join(" | ", errors)));
            MessageBox.Show(string.Join("\n", errors) + "\n\n설정에서 단축키를 바꿀 수 있습니다.", "shotbox 단축키", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _tray.Notify("shotbox 실행 중", $"영역 {Settings.HotkeyRegion} · 활성 창 {Settings.HotkeyWindow} · 전체 {Settings.HotkeyFullscreen}");
    }

    /// <summary>설정의 단축키를 다시 등록한다. 실패 메시지 목록을 돌려준다.</summary>
    public List<string> ApplyHotkeys()
    {
        var errors = new List<string>();
        if (_hotkeys is null) return errors;
        _hotkeys.UnregisterAll();
        if (!_hotkeys.Register(Settings.HotkeyRegion, () => Capture.StartRegion(), out var e1) && e1 is not null) errors.Add(e1);
        if (!_hotkeys.Register(Settings.HotkeyWindow, () => Capture.CaptureActiveWindow(), out var e2) && e2 is not null) errors.Add(e2);
        if (!string.IsNullOrWhiteSpace(Settings.HotkeyFullscreen)
            && !_hotkeys.Register(Settings.HotkeyFullscreen, () => Capture.CaptureMonitorUnderCursor(), out var e3) && e3 is not null) errors.Add(e3);
        return errors;
    }

    public void SaveSettings(AppSettings updated)
    {
        Settings = updated;
        Settings.Save();
        History.Limit = Settings.HistoryLimit;
        History.Prune();
        _tray?.SetHotkeyText(Settings);
        var errors = ApplyHotkeys();
        if (errors.Count > 0)
        {
            MessageBox.Show(string.Join("\n", errors), "shotbox 단축키", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private SettingsWindow? _settingsWindow;

    public void OpenSettings()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow();
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void OpenSaveFolder()
    {
        try
        {
            Directory.CreateDirectory(Settings.SaveFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.SaveFolder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorLog.Write("open folder", ex);
        }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ErrorLog.Write("dispatcher", e.Exception);
        MessageBox.Show($"오류가 났습니다. 기록: {ErrorLog.Path}\n\n{e.Exception.Message}", "shotbox", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _hotkeys?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        _signal?.Dispose();
        base.OnExit(e);
    }
}
