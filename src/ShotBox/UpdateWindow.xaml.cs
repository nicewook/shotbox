using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using ShotBox.Services;

namespace ShotBox;

/// <summary>새 버전 확인과 설치. 설치는 사용자가 누를 때만 한다(2026-12-17 사용자 결정).</summary>
public partial class UpdateWindow : Window
{
    private readonly CancellationTokenSource _cts = new();
    private UpdateInfo? _info;

    public UpdateWindow()
    {
        InitializeComponent();
        BtnInstall.Click += async (_, _) => await InstallAsync();
        BtnClose.Click += (_, _) => Close();
        Closed += (_, _) => _cts.Cancel(); // 내려받는 중에 닫으면 취소
        Loaded += async (_, _) => await CheckAsync();
    }

    private async Task CheckAsync()
    {
        LblTitle.Text = "새 버전을 확인하고 있습니다…";
        LblDetail.Text = $"현재 버전 {UpdateService.Current}";
        try
        {
            var info = await UpdateService.FetchLatestAsync(_cts.Token);
            App.Current.UpdateChecked(info);
            ShowResult(info);
        }
        catch (Exception ex) when (!_cts.IsCancellationRequested)
        {
            ErrorLog.Write("update check", ex);
            LblTitle.Text = "새 버전을 확인하지 못했습니다";
            LblDetail.Text = $"인터넷 연결을 확인하고 다시 시도하세요.\n{ex.Message}";
        }
        catch (Exception) { } // 창을 닫아 취소됨
    }

    private void ShowResult(UpdateInfo info)
    {
        if (!UpdateService.IsNewer(info))
        {
            LblTitle.Text = "최신 버전을 쓰고 있습니다";
            LblDetail.Text = $"현재 버전 {UpdateService.Current}";
            return;
        }
        _info = info;
        LblTitle.Text = $"새 버전 {info.Version}이 있습니다";
        LblDetail.Text = $"현재 버전 {UpdateService.Current} · 내려받을 크기 {info.Size / 1048576.0:0.0}MB";
        LblNotes.Text = info.Notes.Trim();
        NotesBox.Visibility = Visibility.Visible;
        BtnInstall.Visibility = Visibility.Visible;
        BtnClose.Content = "나중에";
        if (!UpdateService.CanInstall)
        {
            BtnInstall.IsEnabled = false;
            LblDetail.Text += "\n개발 빌드에서는 설치할 수 없습니다.";
        }
    }

    private async Task InstallAsync()
    {
        if (_info is null) return;
        BtnInstall.IsEnabled = false;
        Bar.Value = 0;
        Bar.Visibility = Visibility.Visible;
        LblTitle.Text = $"{_info.Version} 버전을 내려받고 있습니다…";
        try
        {
            await UpdateService.DownloadAsync(_info, new Progress<double>(v => Bar.Value = v), _cts.Token);
            if (_cts.IsCancellationRequested) { UpdateService.CleanUp(); return; }
            // 내려받는 동안 편집을 시작했을 수 있어 교체 직전에 묻는다.
            if (App.Current.Capture.HasEdits && !ConfirmDiscard())
            {
                UpdateService.CleanUp();
                Reset($"새 버전 {_info.Version}이 있습니다", "편집을 마친 뒤 다시 설치하세요.");
                return;
            }
            LblTitle.Text = $"{_info.Version} 버전을 실행하고 있습니다…";
            await App.Current.InstallUpdateAsync();
        }
        catch (Exception ex) when (!_cts.IsCancellationRequested)
        {
            ErrorLog.Write("update install", ex);
            string hint = ex is UnauthorizedAccessException ? "\n실행 파일이 있는 폴더에 쓸 권한이 없습니다." : "";
            Reset("설치하지 못했습니다", $"지금 버전을 그대로 쓸 수 있습니다.{hint}\n{ex.Message}");
        }
        catch (Exception) { } // 창을 닫아 취소됨
    }

    private bool ConfirmDiscard() =>
        MessageBox.Show(this, "편집 중인 내용이 있습니다. 다시 시작하면 사라집니다.\n지금 설치할까요?", "shotbox 업데이트",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Reset(string title, string detail)
    {
        LblTitle.Text = title;
        LblDetail.Text = detail;
        Bar.Visibility = Visibility.Collapsed;
        BtnInstall.IsEnabled = true;
    }
}
