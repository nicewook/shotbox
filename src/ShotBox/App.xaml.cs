using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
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

        bool updated = WaitForOldVersion(e.Args);
        _mutex = new Mutex(true, @"Local\shotbox-instance", out bool created);
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\shotbox-capture");
        if (!created)
        {
            // 이미 떠 있으면 그 인스턴스에 영역 캡처를 시키고 끝낸다.
            _signal.Set();
            Shutdown();
            return;
        }

        // trace.log 줄에는 날짜가 없으므로 시작 시각을 날짜까지 남겨 "언제부터 떠 있었나"를 알 수 있게 한다.
        ErrorLog.Trace($"App start {DateTime.Now:yyyy-MM-dd} exe={Environment.ProcessPath} autostart={StartupRegistration.IsEnabled}");

        try
        {
            Settings = AppSettings.Load();
            History = new HistoryStore(Settings.HistoryLimit);
            Capture = new CaptureService(this);
            _hotkeys = new HotkeyManager();
        }
        catch (Exception ex)
        {
            // 설정·히스토리 폴더를 못 만들면 트레이도 단축키도 없는 유령 프로세스가 되므로 알리고 끝낸다(코드검수 L4).
            ErrorLog.Write("startup", ex);
            MessageBox.Show($"시작하지 못했습니다.\n{ex.Message}\n\n기록: {ErrorLog.Path}", "shotbox", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }
        var errors = ApplyHotkeys(Settings);

        _tray = new TrayIcon(
            onRegion: () => Capture.StartRegion(),
            onWindow: hwnd => Capture.CaptureActiveWindow(hwnd),
            onFullscreen: () => Capture.CaptureMonitorUnderCursor(),
            onSettings: OpenSettings,
            onOpenFolder: OpenSaveFolder,
            onUpdate: OpenUpdate,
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
        if (updated) _tray.Notify($"shotbox {UpdateService.Current}", "업데이트를 마쳤습니다.");
        else _tray.Notify("shotbox 실행 중", $"영역 {Settings.HotkeyRegion} · 활성 창 {Settings.HotkeyWindow} · 전체 {Settings.HotkeyFullscreen}");
        UpdateService.CleanUp(); // 여기까지 떴으면 옛 exe는 필요 없다
        StartUpdateTimer();
    }

    /// <summary>주어진 설정의 단축키를 등록한다(기존 등록은 모두 해제). 실패 메시지 목록을 돌려준다.</summary>
    private List<string> ApplyHotkeys(AppSettings s)
    {
        var errors = new List<string>();
        if (_hotkeys is null) return errors;
        _hotkeys.UnregisterAll();
        if (!_hotkeys.Register(s.HotkeyRegion, () => Capture.StartRegion(), out var e1) && e1 is not null) errors.Add(e1);
        if (!_hotkeys.Register(s.HotkeyWindow, () => Capture.CaptureActiveWindow(), out var e2) && e2 is not null) errors.Add(e2);
        if (!string.IsNullOrWhiteSpace(s.HotkeyFullscreen)
            && !_hotkeys.Register(s.HotkeyFullscreen, () => Capture.CaptureMonitorUnderCursor(), out var e3) && e3 is not null) errors.Add(e3);
        return errors;
    }

    /// <summary>새 설정을 적용한다. 단축키 등록에 실패하면 옛 설정으로 되돌리고 false(코드검수 M3).</summary>
    public bool SaveSettings(AppSettings updated)
    {
        var errors = ApplyHotkeys(updated);
        if (errors.Count > 0)
        {
            ApplyHotkeys(Settings); // 롤백
            MessageBox.Show(string.Join("\n", errors) + "\n\n설정을 저장하지 않았습니다.", "shotbox 단축키", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        Settings = updated;
        Settings.Save();
        History.Limit = Settings.HistoryLimit;
        History.Prune();
        _tray?.SetHotkeyText(Settings);
        return true;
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

    // ─── 업데이트 ─────────────────────────────────────────────

    private const string AfterUpdateArg = "--after-update";
    private DispatcherTimer? _updateTimer;
    private DateTime _lastUpdateCheck = DateTime.MinValue;
    private UpdateInfo? _available; // 자동·수동 확인이 찾은 새 버전
    private UpdateWindow? _updateWindow;

    private static string ReadyEventName(int oldPid) => $@"Local\shotbox-updated-{oldPid}";

    /// <summary>업데이트로 다시 시작된 경우 떴다고 알리고 옛 프로세스가 끝나길 기다린다. 안 기다리면 "이미 실행 중"으로 보고 캡처만 시키고 끝난다.</summary>
    private static bool WaitForOldVersion(string[] args)
    {
        if (args.Length != 2 || args[0] != AfterUpdateArg || !int.TryParse(args[1], out int pid)) return false;
        if (EventWaitHandle.TryOpenExisting(ReadyEventName(pid), out var ready)) using (ready) ready.Set();
        try { Process.GetProcessById(pid).WaitForExit(15000); }
        catch (ArgumentException) { } // 이미 끝남
        return true;
    }

    private void StartUpdateTimer()
    {
        // 첫 확인은 시작 15초 뒤, 그다음은 한 시간마다 보고 마지막 성공에서 하루가 지났을 때만 확인한다(절전에서 깨어나도 맞다).
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(1);
            if (!Settings.AutoUpdateCheck || DateTime.UtcNow - _lastUpdateCheck < TimeSpan.FromDays(1)) return;
            try
            {
                var before = _available?.Version;
                var info = await UpdateService.FetchLatestAsync();
                UpdateChecked(info);
                if (_available is not null && _available.Version != before)
                    _tray?.Notify($"shotbox 새 버전 {info.Version}", "눌러서 내용을 보고 설치할 수 있습니다.", OpenUpdate);
            }
            catch (Exception ex) { ErrorLog.Trace($"update check failed: {ex.Message}"); } // 오프라인이면 다음 시간에 다시
        };
        _updateTimer.Start();
    }

    public void UpdateChecked(UpdateInfo info)
    {
        _lastUpdateCheck = DateTime.UtcNow;
        ErrorLog.Trace($"update check current={UpdateService.Current} latest={info.Version}");
        if (!UpdateService.IsNewer(info)) return;
        _available = info;
        _tray?.SetUpdateAvailable(info.Version.ToString());
    }

    public void OpenUpdate()
    {
        if (_updateWindow is null)
        {
            _updateWindow = new UpdateWindow();
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
        }
        _updateWindow.Activate();
    }

    /// <summary>
    /// 내려받아 둔 새 exe로 바꾸고 다시 시작한다. 새 앱이 떴다는 신호를 준 뒤에만 이 앱을 끝낸다.
    /// 실행이 안 되거나(런타임 없음 등) 신호 전에 죽으면 옛 exe로 되돌리고 예외.
    /// </summary>
    public async Task InstallUpdateAsync()
    {
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyEventName(Environment.ProcessId));
        UpdateService.Swap();
        Process? p = null;
        try
        {
            p = Process.Start(new ProcessStartInfo(UpdateService.ExePath, $"{AfterUpdateArg} {Environment.ProcessId}") { UseShellExecute = false });
            bool ok = await Task.Run(() =>
            {
                for (int i = 0; i < 100; i++) // 최대 20초
                {
                    if (ready.WaitOne(200)) return true;
                    if (p is null || p.HasExited) return false;
                }
                return false;
            });
            if (!ok) throw new InvalidOperationException("새 버전이 실행되지 않아 지금 버전으로 되돌렸습니다.");
        }
        catch
        {
            if (p is { HasExited: false }) { p.Kill(); p.WaitForExit(5000); }
            UpdateService.Rollback();
            throw;
        }
        finally { p?.Dispose(); }
        ErrorLog.Trace($"update installed from {UpdateService.Current}");
        Shutdown();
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
