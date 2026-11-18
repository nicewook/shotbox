using System;
using Microsoft.Win32;

namespace ShotBox.Services;

/// <summary>
/// Windows 로그인 시 자동 실행. HKCU\...\Run의 "shotbox" 값 하나로 관리하고, settings.json에는 두지 않는다.
/// 레지스트리가 실제 상태이므로 설정 창은 매번 여기서 읽는다(사용자가 작업 관리자 시작 앱에서 꺼도 맞게 보인다).
/// 2026-11-14 Windows Update 재시작 뒤 shotbox가 다시 안 떠서 추가했다.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "shotbox";

    /// <summary>지금 실행 중인 exe 경로. 등록할 때 이 경로를 쓴다.</summary>
    public static string CurrentExe => Environment.ProcessPath ?? "";

    /// <summary>등록된 명령줄(따옴표 포함). 없으면 null.</summary>
    public static string? Registered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("startup read", ex);
            return null;
        }
    }

    public static bool IsEnabled => !string.IsNullOrWhiteSpace(Registered());

    /// <summary>등록된 경로가 지금 exe와 같은지. 다르면 설정 창에서 알려 준다.</summary>
    public static bool PointsToCurrentExe
    {
        get
        {
            var r = Registered()?.Trim().Trim('"');
            return r is not null && string.Equals(r, CurrentExe, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <returns>실패하면 오류 메시지, 성공하면 null.</returns>
    public static string? Set(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enable)
            {
                if (string.IsNullOrEmpty(CurrentExe)) return "실행 파일 경로를 알 수 없습니다.";
                key.SetValue(ValueName, $"\"{CurrentExe}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("startup write", ex);
            return ex.Message;
        }
    }
}
