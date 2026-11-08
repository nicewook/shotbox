using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace ShotBox.Services;

/// <summary>최근 캡처 원본을 PNG로 보관한다. 편집기 아래 섬네일 스트립의 원천.</summary>
public sealed class HistoryStore
{
    public string Dir { get; } = Path.Combine(AppSettings.LocalDir, "history");
    public int Limit { get; set; }

    public event Action? Changed;

    public HistoryStore(int limit)
    {
        Limit = Math.Max(1, limit);
        Directory.CreateDirectory(Dir);
    }

    public string Save(BitmapSource image)
    {
        var path = Path.Combine(Dir, $"{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
        ImageIO.SavePng(image, path);
        DeleteExtras();
        Changed?.Invoke();
        return path;
    }

    /// <summary>최신 순.</summary>
    public IReadOnlyList<string> List()
    {
        if (!Directory.Exists(Dir)) return Array.Empty<string>();
        return Directory.EnumerateFiles(Dir, "*.png").OrderByDescending(f => f, StringComparer.Ordinal).ToList();
    }

    public void Prune()
    {
        if (DeleteExtras() > 0) Changed?.Invoke();
    }

    private int DeleteExtras()
    {
        int deleted = 0;
        foreach (var extra in List().Skip(Limit))
        {
            try { File.Delete(extra); deleted++; } catch (Exception ex) { ErrorLog.Write("history prune", ex); }
        }
        return deleted;
    }
}
