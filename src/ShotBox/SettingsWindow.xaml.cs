using System.Collections.Generic;
using System.Windows;
using ShotBox.Capture;
using ShotBox.Services;

namespace ShotBox;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        var s = App.Current.Settings;
        TbRegion.Text = s.HotkeyRegion;
        TbWindow.Text = s.HotkeyWindow;
        TbFull.Text = s.HotkeyFullscreen;
        CbCopy.IsChecked = s.CopyOnCapture;
        CbAutoSave.IsChecked = s.AutoSave;
        TbFolder.Text = s.SaveFolder;
        CbEditor.IsChecked = s.OpenEditor;
        TbHistory.Text = s.HistoryLimit.ToString();
        LblInfo.Text = $"설정 파일: {AppSettings.FilePath}";

        BtnBrowse.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = TbFolder.Text, Title = "자동 저장 폴더" };
            if (dlg.ShowDialog(this) == true) TbFolder.Text = dlg.FolderName;
        };
        BtnOk.Click += (_, _) => Save();
        BtnCancel.Click += (_, _) => Close();
    }

    private void Save()
    {
        var errors = new List<string>();
        foreach (var (label, text) in new[] { ("영역 캡처", TbRegion.Text), ("활성 창 캡처", TbWindow.Text) })
        {
            if (!HotkeyManager.TryParse(text, out _, out _, out var err)) errors.Add($"{label}: {err}");
        }
        if (!string.IsNullOrWhiteSpace(TbFull.Text) && !HotkeyManager.TryParse(TbFull.Text, out _, out _, out var e3)) errors.Add($"전체 화면: {e3}");
        if (!int.TryParse(TbHistory.Text, out var limit) || limit < 1 || limit > 500) errors.Add("보관 개수는 1~500 사이 숫자");
        if (string.IsNullOrWhiteSpace(TbFolder.Text)) errors.Add("저장 폴더를 지정하세요");

        // 문자열이 아니라 (보조키, 키) 조합으로 비교해 "Shift+Alt+4"와 "Alt+Shift+4" 같은 중복을 잡는다.
        var combos = new HashSet<(uint, uint)>();
        foreach (var text in new[] { TbRegion.Text, TbWindow.Text, TbFull.Text })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (HotkeyManager.TryParse(text, out var m, out var k, out _) && !combos.Add((m, k))) { errors.Add("단축키가 서로 겹칩니다"); break; }
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join("\n", errors), "설정 확인", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var s = App.Current.Settings.Clone();
        s.HotkeyRegion = TbRegion.Text.Trim();
        s.HotkeyWindow = TbWindow.Text.Trim();
        s.HotkeyFullscreen = TbFull.Text.Trim();
        s.CopyOnCapture = CbCopy.IsChecked == true;
        s.AutoSave = CbAutoSave.IsChecked == true;
        s.SaveFolder = TbFolder.Text.Trim();
        s.OpenEditor = CbEditor.IsChecked == true;
        s.HistoryLimit = limit;
        if (App.Current.SaveSettings(s)) Close();
    }
}
