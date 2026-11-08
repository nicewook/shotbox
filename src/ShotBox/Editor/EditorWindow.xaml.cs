using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotBox.Services;

namespace ShotBox.Editor;

public partial class EditorWindow : Window
{
    private static readonly string[] PaletteColors =
    {
        "#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#AF52DE", "#FFFFFF", "#111111",
    };

    /// <summary>경로별 섬네일 캐시. 캡처마다 50장을 다시 디코딩하지 않게 한다(코드검수 M4).</summary>
    private static readonly System.Collections.Generic.Dictionary<string, BitmapSource> ThumbCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly Annotator _annotator;
    private readonly ObservableCollection<ThumbItem> _thumbs = new();
    private string? _currentPath;
    private bool _suppressThumbSelection;

    public EditorWindow(BitmapSource image, string? historyPath)
    {
        InitializeComponent();
        _annotator = new Annotator(Board, Viewport, Source);
        _annotator.Changed += RefreshState;

        var s = App.Current.Settings;
        _annotator.Thickness = s.LastThickness is 2 or 4 or 6 ? s.LastThickness : 4;
        try { _annotator.Color = (Color)ColorConverter.ConvertFromString(s.LastColor); } catch { }

        BuildPalette();
        WireToolbar();
        _annotator.Load(image);
        _currentPath = historyPath;

        Thumbs.ItemsSource = _thumbs;
        Thumbs.SelectionChanged += OnThumbSelected;
        App.Current.History.Changed += ReloadThumbs;
        ReloadThumbs();

        Loaded += (_, _) => ApplyZoom(VisualTreeHelper.GetDpi(this).PixelsPerInchX);
        DpiChanged += (_, e) => ApplyZoom(e.NewDpi.PixelsPerInchX);
        PreviewKeyDown += OnKey;
        Closed += (_, _) => App.Current.History.Changed -= ReloadThumbs;

        RefreshState();
    }

    private void ApplyZoom(double dpi)
    {
        double k = 96.0 / dpi;
        Zoom.LayoutTransform = Math.Abs(k - 1) < 0.001 ? Transform.Identity : new ScaleTransform(k, k);
    }

    // ─── 툴바 ─────────────────────────────────────────────────

    private ToggleButton[] ToolButtons => new[] { BtnRect, BtnLine, BtnArrow, BtnText, BtnMosaic, BtnNumber, BtnCrop };
    private ToggleButton[] ThickButtons => new[] { BtnThin, BtnMid, BtnThick };

    private void WireToolbar()
    {
        foreach (var b in ToolButtons)
        {
            b.Click += (_, _) =>
            {
                SetTool(Enum.Parse<Tool>((string)b.Tag));
            };
        }
        foreach (var b in ThickButtons)
        {
            b.Click += (_, _) => SetThickness(double.Parse((string)b.Tag));
        }
        BtnUndo.Click += (_, _) => _annotator.Undo();
        BtnRedo.Click += (_, _) => _annotator.Redo();
        BtnCopy.Click += (_, _) => CopyToClipboard();
        BtnSave.Click += (_, _) => SaveAs();
        BtnSettings.Click += (_, _) => App.Current.OpenSettings();
    }

    private void BuildPalette()
    {
        Palette.Children.Clear();
        foreach (var hex in PaletteColors)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var btn = new Button
            {
                Width = 22, Height = 22, Margin = new Thickness(2, 0, 2, 0),
                Background = new SolidColorBrush(c),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(2),
                Tag = c,
                ToolTip = hex,
                Cursor = Cursors.Hand,
            };
            btn.Click += (_, _) => SetColor(c);
            Palette.Children.Add(btn);
        }
    }

    private void SetTool(Tool t)
    {
        _annotator.CommitTextEditing();
        _annotator.Tool = t;
        RefreshState();
    }

    private void SetThickness(double v)
    {
        _annotator.Thickness = v;
        App.Current.Settings.LastThickness = v;
        App.Current.Settings.Save();
        RefreshState();
    }

    private void SetColor(Color c)
    {
        _annotator.Color = c;
        App.Current.Settings.LastColor = c.ToString();
        App.Current.Settings.Save();
        RefreshState();
    }

    private void RefreshState()
    {
        foreach (var b in ToolButtons) b.IsChecked = (string)b.Tag == _annotator.Tool.ToString();
        foreach (var b in ThickButtons) b.IsChecked = Math.Abs(double.Parse((string)b.Tag) - _annotator.Thickness) < 0.01;
        foreach (var child in Palette.Children.OfType<Button>())
        {
            bool sel = child.Tag is Color c && c == _annotator.Color;
            child.BorderBrush = sel ? Brushes.White : Brushes.Transparent;
        }
        BtnUndo.IsEnabled = _annotator.CanUndo;
        BtnRedo.IsEnabled = _annotator.CanRedo;

        var crop = _annotator.Crop;
        string cropText = crop.Width == _annotator.ImageWidth && crop.Height == _annotator.ImageHeight
            ? $"{_annotator.ImageWidth}×{_annotator.ImageHeight} px"
            : $"크롭 {crop.Width}×{crop.Height} px (원본 {_annotator.ImageWidth}×{_annotator.ImageHeight})";
        StatusText.Text = $"{cropText}  ·  도구 {ToolLabel(_annotator.Tool)}  ·  R L A T M N C 도구 · Ctrl+Z/Y · Ctrl+C 복사 · Ctrl+S 저장 · Enter 복사 후 닫기 · Esc 닫기";
        Title = $"shotbox — {cropText}";
    }

    private static string ToolLabel(Tool t) => t switch
    {
        Tool.Rect => "둥근 사각형",
        Tool.Line => "선",
        Tool.Arrow => "화살표",
        Tool.Text => "텍스트",
        Tool.Mosaic => "모자이크",
        Tool.Number => "번호",
        Tool.Crop => "크롭",
        _ => t.ToString(),
    };

    // ─── 키보드 ────────────────────────────────────────────────

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool editingText = Keyboard.FocusedElement is TextBox tb && Board.Children.Contains(tb);
        if (editingText)
        {
            if (e.Key == Key.Escape)
            {
                _annotator.CommitTextEditing();
                Focus();
                e.Handled = true;
            }
            return; // 텍스트 상자 안에서는 단축키를 가로채지 않는다
        }

        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.Z: _annotator.Undo(); e.Handled = true; return;
                case Key.Y: _annotator.Redo(); e.Handled = true; return;
                case Key.C: CopyToClipboard(); e.Handled = true; return;
                case Key.S: SaveAs(); e.Handled = true; return;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.R: SetTool(Tool.Rect); break;
            case Key.L: SetTool(Tool.Line); break;
            case Key.A: SetTool(Tool.Arrow); break;
            case Key.T: SetTool(Tool.Text); break;
            case Key.M: SetTool(Tool.Mosaic); break;
            case Key.N: SetTool(Tool.Number); break;
            case Key.C: SetTool(Tool.Crop); break;
            case Key.Enter:
                if (CopyToClipboard()) Close();
                break;
            case Key.Escape:
                Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // ─── 출력 ─────────────────────────────────────────────────

    private bool CopyToClipboard()
    {
        var img = _annotator.Render();
        bool ok = ImageIO.TryCopyToClipboard(img);
        StatusText.Text = ok ? "클립보드에 복사했습니다." : "클립보드 복사 실패. 다른 프로그램이 잠그고 있을 수 있습니다.";
        return ok;
    }

    private void SaveAs()
    {
        var s = App.Current.Settings;
        try { Directory.CreateDirectory(s.SaveFolder); } catch { }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG 이미지|*.png",
            FileName = ImageIO.TimestampName(),
            InitialDirectory = Directory.Exists(s.SaveFolder) ? s.SaveFolder : null,
            DefaultExt = ".png",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            ImageIO.SavePng(_annotator.Render(), dlg.FileName);
            StatusText.Text = $"저장: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            ErrorLog.Write("save as", ex);
            MessageBox.Show(this, $"저장 실패: {ex.Message}", "shotbox", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ─── 섬네일 ───────────────────────────────────────────────

    private void ReloadThumbs()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(ReloadThumbs); return; }
        _suppressThumbSelection = true;
        try
        {
            _thumbs.Clear();
            var paths = App.Current.History.List();
            foreach (var stale in ThumbCache.Keys.Except(paths, StringComparer.OrdinalIgnoreCase).ToList()) ThumbCache.Remove(stale);
            foreach (var p in paths)
            {
                try
                {
                    if (!ThumbCache.TryGetValue(p, out var thumb))
                    {
                        thumb = ImageIO.LoadThumbnail(p, 72);
                        ThumbCache[p] = thumb;
                    }
                    _thumbs.Add(new ThumbItem(p, thumb));
                }
                catch (Exception ex) { ErrorLog.Write("thumb", ex); }
            }
            var cur = _thumbs.FirstOrDefault(t => string.Equals(t.Path, _currentPath, StringComparison.OrdinalIgnoreCase));
            Thumbs.SelectedItem = cur;
            if (cur is not null) Thumbs.ScrollIntoView(cur);
        }
        finally
        {
            _suppressThumbSelection = false;
        }
    }

    private void OnThumbSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThumbSelection) return;
        if (Thumbs.SelectedItem is not ThumbItem item) return;
        if (string.Equals(item.Path, _currentPath, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            _annotator.Load(ImageIO.Load(item.Path));
            _currentPath = item.Path;
            RefreshState();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("thumb load", ex);
            StatusText.Text = "이미지를 열지 못했습니다.";
        }
    }

    private sealed record ThumbItem(string Path, BitmapSource Thumb)
    {
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    }
}
