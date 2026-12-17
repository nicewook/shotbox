using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShotBox.Services;

public sealed class AppSettings
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "shotbox");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    public static string LocalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "shotbox");

    public string HotkeyRegion { get; set; } = "Alt+Shift+4";
    public string HotkeyWindow { get; set; } = "Alt+Shift+3";
    public string HotkeyFullscreen { get; set; } = "Alt+Shift+2";

    /// <summary>캡처 직후 원본을 클립보드에 넣는다.</summary>
    public bool CopyOnCapture { get; set; } = true;

    /// <summary>캡처 직후 원본 PNG를 SaveFolder에 자동 저장한다.</summary>
    public bool AutoSave { get; set; } = false;

    public string SaveFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "shotbox");

    /// <summary>캡처 뒤 편집기를 연다. 끄면 클립보드/자동 저장만 하고 끝.</summary>
    public bool OpenEditor { get; set; } = true;

    /// <summary>섬네일 스트립에 남길 최근 캡처 개수.</summary>
    public int HistoryLimit { get; set; } = 50;

    /// <summary>시작할 때와 하루 한 번 새 버전을 확인해 알린다. 설치는 사용자가 누를 때만.</summary>
    public bool AutoUpdateCheck { get; set; } = true;

    public string LastColor { get; set; } = "#FF3B30";
    public double LastThickness { get; set; } = 4;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options);
                if (s is not null)
                {
                    if (s.HistoryLimit < 1) s.HistoryLimit = 1;
                    return s;
                }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("settings load", ex);
        }
        var fresh = new AppSettings();
        fresh.Save();
        return fresh;
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
    }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public static class ErrorLog
{
    public static string Path => System.IO.Path.Combine(AppSettings.LocalDir, "error.log");
    public static string TracePath => System.IO.Path.Combine(AppSettings.LocalDir, "trace.log");

    /// <summary>단축키 도착·캡처 진입 같은 흐름 기록. 1MB 넘으면 비운다.</summary>
    public static void Trace(string message)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.LocalDir);
            var fi = new FileInfo(TracePath);
            if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
            File.AppendAllText(TracePath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}" + Environment.NewLine);
        }
        catch
        {
        }
    }

    public static void Write(string where, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.LocalDir);
            File.AppendAllText(Path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}\n{ex}\n\n");
        }
        catch
        {
            // 로그 실패는 무시
        }
    }
}
