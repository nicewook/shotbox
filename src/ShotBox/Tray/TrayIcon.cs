using System;
using ShotBox.Services;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace ShotBox.Tray;

/// <summary>트레이 아이콘과 메뉴. WinForms NotifyIcon을 쓴다(WindowsDesktop 런타임에 포함, 추가 패키지 없음).</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WF.NotifyIcon _icon;
    private readonly WF.ToolStripMenuItem _miRegion;
    private readonly WF.ToolStripMenuItem _miWindow;
    private readonly WF.ToolStripMenuItem _miFull;

    private readonly WF.ToolStripMenuItem _miUpdate;
    private Action? _balloonClick;

    private IntPtr _foregroundAtMenuOpen;

    public TrayIcon(Action onRegion, Action<IntPtr?> onWindow, Action onFullscreen, Action onSettings, Action onOpenFolder, Action onUpdate, Action onExit)
    {
        var menu = new WF.ContextMenuStrip();
        // 메뉴가 뜨면 포그라운드가 작업 표시줄로 바뀌므로, 뜨기 직전의 창을 기억해 둔다(코드검수 M2).
        menu.Opening += (_, _) => _foregroundAtMenuOpen = Native.NativeMethods.GetForegroundWindow();
        _miRegion = new WF.ToolStripMenuItem("영역 캡처", null, (_, _) => onRegion());
        _miWindow = new WF.ToolStripMenuItem("활성 창 캡처", null, (_, _) => onWindow(_foregroundAtMenuOpen == IntPtr.Zero ? null : _foregroundAtMenuOpen));
        _miFull = new WF.ToolStripMenuItem("전체 화면 캡처", null, (_, _) => onFullscreen());
        menu.Items.Add(_miRegion);
        menu.Items.Add(_miWindow);
        menu.Items.Add(_miFull);
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add(new WF.ToolStripMenuItem("저장 폴더 열기", null, (_, _) => onOpenFolder()));
        menu.Items.Add(new WF.ToolStripMenuItem("설정…", null, (_, _) => onSettings()));
        _miUpdate = new WF.ToolStripMenuItem("업데이트 확인…", null, (_, _) => onUpdate());
        menu.Items.Add(_miUpdate);
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add(new WF.ToolStripMenuItem("종료", null, (_, _) => onExit()));

        _icon = new WF.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "shotbox",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Left) onRegion();
        };
        _icon.BalloonTipClicked += (_, _) => _balloonClick?.Invoke();
    }

    public void SetHotkeyText(AppSettings s)
    {
        _miRegion.ShortcutKeyDisplayString = s.HotkeyRegion;
        _miWindow.ShortcutKeyDisplayString = s.HotkeyWindow;
        _miFull.ShortcutKeyDisplayString = s.HotkeyFullscreen;
        _icon.Text = $"shotbox · {s.HotkeyRegion}";
    }

    /// <summary>새 버전을 찾으면 메뉴 글자를 바꿔, 알림을 놓쳐도 메뉴에서 보이게 한다.</summary>
    public void SetUpdateAvailable(string version) => _miUpdate.Text = $"새 버전 {version} 설치…";

    public void Notify(string title, string text, Action? onClick = null)
    {
        _balloonClick = onClick;
        try { _icon.ShowBalloonTip(2500, title, text, WF.ToolTipIcon.None); } catch { }
    }

    /// <summary>리소스 ico(16·20·24 트레이용, 32~256 앱용)에서 트레이 배율에 맞는 크기를 고른다.</summary>
    private static SD.Icon LoadIcon()
    {
        uint dpi;
        try { dpi = Native.NativeMethods.GetDpiForSystem(); } catch { dpi = 96; }
        int size = dpi >= 192 ? 32 : dpi >= 144 ? 24 : dpi >= 120 ? 20 : 16;
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/shotbox.ico"));
            if (res is not null)
            {
                using var stream = res.Stream;
                return new SD.Icon(stream, new SD.Size(size, size));
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("tray icon", ex);
        }
        return MakeFallbackIcon();
    }

    /// <summary>리소스를 못 읽을 때: 둥근 어두운 상자 + 흰 프레임 + 빨간 점.</summary>
    private static SD.Icon MakeFallbackIcon()
    {
        using var bmp = new SD.Bitmap(32, 32, SD.Imaging.PixelFormat.Format32bppArgb);
        using (var g = SD.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(SD.Color.Transparent);
            using var path = Rounded(new SD.RectangleF(2, 2, 28, 28), 7);
            using var bg = new SD.SolidBrush(SD.Color.FromArgb(255, 36, 36, 40));
            g.FillPath(bg, path);
            using var pen = new SD.Pen(SD.Color.White, 2.5f);
            g.DrawRectangle(pen, 8, 9, 16, 13);
            using var dot = new SD.SolidBrush(SD.Color.FromArgb(255, 255, 59, 48));
            g.FillEllipse(dot, 20, 5, 8, 8);
        }
        var h = bmp.GetHicon();
        try
        {
            using var tmp = SD.Icon.FromHandle(h);
            return (SD.Icon)tmp.Clone();
        }
        finally
        {
            Native.NativeMethods.DestroyIcon(h);
        }
    }

    private static SD.Drawing2D.GraphicsPath Rounded(SD.RectangleF r, float radius)
    {
        var p = new SD.Drawing2D.GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
