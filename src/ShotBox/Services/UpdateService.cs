using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ShotBox.Services;

public sealed record UpdateInfo(Version Version, string Sha256, long Size, string Notes);

/// <summary>
/// 배포 전용 공개 저장소(nicewook/shotbox-releases)의 최신 릴리스를 확인하고 exe를 교체한다.
/// release.ps1이 릴리스마다 latest.json(버전·크기·SHA-256·릴리스 노트)과 shotbox.exe를 올린다.
/// GitHub API가 아니라 릴리스 파일 주소를 쓴다(API는 로그인 없이 IP당 시간당 60회 제한).
/// </summary>
public static class UpdateService
{
    private const string BaseUrl = "https://github.com/nicewook/shotbox-releases/releases/";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("shotbox-updater");
        return c;
    }

    public static Version Current { get; } = Normalize(typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0, 0));

    public static string ExePath => Environment.ProcessPath ?? throw new InvalidOperationException("실행 파일 경로를 알 수 없습니다.");
    private static string NewPath => ExePath + ".new";
    private static string OldPath => ExePath + ".old";

    /// <summary>단일 exe 배포본인지. 개발 빌드는 옆에 shotbox.dll이 있어 exe만 바꾸면 깨진다.</summary>
    public static bool CanInstall => !File.Exists(Path.Combine(AppContext.BaseDirectory, "shotbox.dll"));

    public static bool IsNewer(UpdateInfo info) => info.Version > Current;

    public static async Task<UpdateInfo> FetchLatestAsync(CancellationToken ct = default)
    {
        using var stream = await Http.GetStreamAsync(BaseUrl + "latest/download/latest.json", ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var r = doc.RootElement;
        return new UpdateInfo(
            Normalize(Version.Parse(r.GetProperty("version").GetString()!)),
            r.GetProperty("sha256").GetString()!,
            r.GetProperty("size").GetInt64(),
            r.GetProperty("notes").GetString() ?? "");
    }

    /// <summary>지금 exe 옆에 .new로 내려받고 크기와 SHA-256을 확인한다. 다르면 지우고 예외.</summary>
    public static async Task DownloadAsync(UpdateInfo info, IProgress<double> progress, CancellationToken ct)
    {
        try
        {
            using var res = await Http.GetAsync($"{BaseUrl}download/v{info.Version}/shotbox.exe", HttpCompletionOption.ResponseHeadersRead, ct);
            res.EnsureSuccessStatusCode();
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            using (var src = await res.Content.ReadAsStreamAsync(ct))
            using (var dst = File.Create(NewPath))
            {
                var buf = new byte[81920];
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    total += n;
                    if (total > info.Size) break;
                    sha.AppendData(buf, 0, n);
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    progress.Report((double)total / info.Size);
                }
            }
            if (total != info.Size || !string.Equals(Convert.ToHexString(sha.GetHashAndReset()), info.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("내려받은 파일이 올린 파일과 다릅니다.");
        }
        catch
        {
            TryDelete(NewPath);
            throw;
        }
    }

    /// <summary>실행 중인 exe는 덮어쓸 수 없지만 이름은 바꿀 수 있다. 지금 것을 .old로 밀고 .new를 제자리에 놓는다.</summary>
    public static void Swap()
    {
        File.Delete(OldPath);
        File.Move(ExePath, OldPath);
        try { File.Move(NewPath, ExePath); }
        catch { File.Move(OldPath, ExePath); throw; }
    }

    /// <summary>새 exe를 띄우지 못했을 때 옛 exe로 되돌린다.</summary>
    public static void Rollback()
    {
        File.Delete(ExePath);
        File.Move(OldPath, ExePath);
    }

    /// <summary>지난 업데이트가 남긴 파일을 지운다.</summary>
    public static void CleanUp()
    {
        TryDelete(OldPath);
        TryDelete(NewPath);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) { ErrorLog.Trace($"update cleanup {Path.GetFileName(path)}: {ex.Message}"); }
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
