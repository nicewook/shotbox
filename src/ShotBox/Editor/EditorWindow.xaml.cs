using System;
using System.Collections.Generic;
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
    private static readonly double[] ThicknessSteps = { 2, 4, 6 };

    /// <summary>경로별 섬네일 캐시. 캡처마다 50장을 다시 디코딩하지 않게 한다(코드검수 M4).</summary>
    private static readonly Dictionary<string, BitmapSource> ThumbCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly Annotator _annotator;
    private readonly ObservableCollection<ThumbItem> _thumbs = new();
    private readonly List<ToggleButton> _toolButtons = new();
    private readonly List<ToggleButton> _thickButtons = new();
    private Button _btnDelete = null!;
    private double? _userZoom; // null = 창에 맞춤. 값이 있으면 물리 픽셀 기준 배율(1 = 100%)
    private double _dpiK = 1;  // 96/dpi
    private string? _currentPath;
    private bool _suppressThumbSelection;

    private sealed record ToolDef(Tool Tool, string Glyph, string Label, string Key);
    private static readonly ToolDef[] Tools =
    {
        new(Tool.Rect, "▭", "둥근사각형", "R"),
        new(Tool.Line, "╱", "선", "L"),
        new(Tool.Arrow, "➜", "화살표", "A"),
        new(Tool.Text, "T", "텍스트", "T"),
        new(Tool.Mosaic, "▦", "모자이크", "M"),
        new(Tool.Number, "①", "번호", "N"),
        new(Tool.Crop, "▣", "크롭", "C"),
    };

    public EditorWindow(BitmapSource image, string? historyPath)
    {
        InitializeComponent();
        _annotator = new Annotator(Board, Viewport, SelLayer, Source);
        _annotator.Changed += RefreshState;

        var s = App.Current.Settings;
        _annotator.Thickness = ThicknessSteps.Contains(s.LastThickness) ? s.LastThickness : 4;
        try { _annotator.Color = (Color)ColorConverter.ConvertFromString(s.LastColor); } catch { }

        BuildToolRow();
        BuildPalette();
        BuildThickness();
        BuildActions();
        _annotator.Load(image);
        _currentPath = historyPath;

        Thumbs.ItemsSource = _thumbs;
        Thumbs.SelectionChanged += OnThumbSelected;
        App.Current.History.Changed += ReloadThumbs;
        ReloadThumbs();

        Loaded += (_, _) => ApplyZoom(VisualTreeHelper.GetDpi(this).PixelsPerInchX);
        DpiChanged += (_, e) => ApplyZoom(e.NewDpi.PixelsPerInchX);
        Fit.SizeChanged += (_, _) => RefreshState(); // 맞춤 배율이 바뀌면 상태줄 % 갱신
        PreviewKeyDown += OnKey;
        Stage.PreviewMouseWheel += OnWheel;
        Stage.MouseRightButtonUp += OnRightClick;
        Closed += (_, _) =>
        {
            App.Current.History.Changed -= ReloadThumbs;
            try { App.Current.Settings.Save(); } catch (Exception ex) { ErrorLog.Write("settings save", ex); } // 색·굵기 마지막 선택(휠마다 쓰지 않고 닫을 때 한 번)
        };

        RefreshState();
    }

    private void ApplyZoom(double dpi)
    {
        _dpiK = 96.0 / dpi;
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        double k = _dpiK * (_userZoom ?? 1);
        Zoom.LayoutTransform = Math.Abs(k - 1) < 0.001 ? Transform.Identity : new ScaleTransform(k, k);
        if (_userZoom is null)
        {
            Fit.Stretch = Stretch.Uniform;
            Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        }
        else
        {
            Fit.Stretch = Stretch.None;
            Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        RefreshState();
    }

    /// <summary>지금 화면에 보이는 배율(물리 픽셀 기준, 1 = 100%).</summary>
    private double DisplayedScale()
    {
        if (_userZoom is double z) return z;
        double w = Stage.ActualWidth * _dpiK, h = Stage.ActualHeight * _dpiK;
        if (w <= 0 || h <= 0 || Fit.ActualWidth <= 0) return 1;
        return Math.Min(1, Math.Min(Fit.ActualWidth / w, Fit.ActualHeight / h));
    }

    private void ZoomBy(double factor)
    {
        double cur = DisplayedScale();
        _userZoom = Math.Clamp(cur * factor, 0.1, 8);
        ApplyZoom();
    }

    private void ZoomFit()
    {
        _userZoom = null;
        ApplyZoom();
    }

    // ─── 툴바 ─────────────────────────────────────────────────

    private static FontFamily AppFont => (FontFamily)Application.Current.FindResource("AppFont");

    private static Border KeyBadge(string key) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(5, 0, 5, 1),
        Margin = new Thickness(6, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = key, FontSize = 10.5, FontFamily = AppFont, Foreground = new SolidColorBrush(Color.FromRgb(230, 230, 230)) },
    };

    private static ToggleButton MakeToggle(string glyph, string label, string key, string tooltip)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 14, Width = 18, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        if (key.Length > 0) sp.Children.Add(KeyBadge(key));
        return new ToggleButton { Content = sp, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(2, 0, 2, 0), ToolTip = tooltip, FontSize = 12, Focusable = false };
    }

    private static Button MakeButton(string label, string key, string tooltip)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        if (key.Length > 0) sp.Children.Add(KeyBadge(key));
        return new Button { Content = sp, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(2, 0, 2, 0), ToolTip = tooltip, FontSize = 12, Focusable = false };
    }

    private void BuildToolRow()
    {
        foreach (var d in Tools)
        {
            var b = MakeToggle(d.Glyph, d.Label, d.Key, $"{d.Label} ({d.Key}) · 이미 그린 요소를 누르면 선택·이동, Ctrl+드래그는 그 위에 새로 그리기");
            b.Tag = d.Tool;
            b.Click += (_, _) => SetTool(d.Tool);
            ToolRow.Children.Add(b);
            _toolButtons.Add(b);
        }
    }

    private void BuildPalette()
    {
        Palette.Children.Clear();
        foreach (var hex in PaletteColors)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var btn = new Button
            {
                Style = (Style)FindResource("Swatch"),
                Background = new SolidColorBrush(c),
                BorderBrush = Brushes.Transparent,
                Tag = c,
                ToolTip = hex,
            };
            btn.Click += (_, _) => SetColor(c);
            Palette.Children.Add(btn);
        }
    }

    private void BuildThickness()
    {
        var labels = new[] { "가늘게", "보통", "굵게" };
        for (int i = 0; i < ThicknessSteps.Length; i++)
        {
            double v = ThicknessSteps[i];
            var b = MakeToggle("", labels[i], "", $"굵기 {v} · 마우스 휠로 변경");
            b.MinWidth = 54;
            b.Tag = v;
            b.Click += (_, _) => SetThickness(v);
            ThickRow.Children.Add(b);
            _thickButtons.Add(b);
        }
        ThickRow.Children.Add(new TextBlock { Text = "휠", Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 150)), FontSize = 11, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
    }

    private void BuildActions()
    {
        _btnDelete = MakeButton("삭제", "Del", "선택한 요소 삭제 (Delete)");
        _btnDelete.Click += (_, _) => _annotator.DeleteSelected();
        // 되돌리기·다시 버튼은 두지 않는다(Ctrl+Z / Ctrl+Y, 2026-11-08 사용자 결정)
        var copy = MakeButton("복사", "Ctrl+C", "편집 결과를 클립보드로");
        copy.Click += (_, _) => CopyToClipboard();
        var save = MakeButton("저장…", "Ctrl+S", "PNG로 저장");
        save.Click += (_, _) => SaveAs();
        var settings = MakeButton("설정", "", "shotbox 설정");
        settings.Click += (_, _) => App.Current.OpenSettings();

        ActionRow.Children.Add(_btnDelete);
        ActionRow.Children.Add(new Border { Style = (Style)FindResource("Sep") });
        ActionRow.Children.Add(copy);
        ActionRow.Children.Add(save);
        ActionRow.Children.Add(settings);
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
        _annotator.ApplyStyleToSelected();
        RefreshState();
    }

    private void SetColor(Color c)
    {
        _annotator.Color = c;
        App.Current.Settings.LastColor = c.ToString();
        _annotator.ApplyStyleToSelected();
        RefreshState();
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl+휠: 화면 배율
            ZoomBy(e.Delta > 0 ? 1.25 : 1 / 1.25);
            e.Handled = true;
            return;
        }
        // 캔버스 위에서 휠: 굵기 단계 이동(Flameshot 방식)
        int i = Array.IndexOf(ThicknessSteps, _annotator.Thickness);
        if (i < 0) i = 1;
        i = Math.Clamp(i + (e.Delta > 0 ? 1 : -1), 0, ThicknessSteps.Length - 1);
        SetThickness(ThicknessSteps[i]);
        e.Handled = true;
    }

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_annotator.TextBoxAt(e.OriginalSource) is not null) return; // 텍스트 상자 안 우클릭은 붙여넣기 메뉴
        // 캔버스 우클릭: 색 고르기(Flameshot 방식)
        var menu = new ContextMenu();
        foreach (var hex in PaletteColors)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var item = new MenuItem
            {
                Header = hex,
                Icon = new System.Windows.Shapes.Rectangle { Width = 14, Height = 14, Fill = new SolidColorBrush(c), Stroke = Brushes.Gray, StrokeThickness = 0.5 },
                IsChecked = c == _annotator.Color,
            };
            item.Click += (_, _) => SetColor(c);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        foreach (var (label, v) in new[] { ("가늘게", 2.0), ("보통", 4.0), ("굵게", 6.0) })
        {
            var item = new MenuItem { Header = $"굵기 {label}", IsChecked = Math.Abs(v - _annotator.Thickness) < 0.01 };
            item.Click += (_, _) => SetThickness(v);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void RefreshState()
    {
        foreach (var b in _toolButtons) b.IsChecked = (Tool)b.Tag == _annotator.Tool;
        foreach (var b in _thickButtons) b.IsChecked = Math.Abs((double)b.Tag - _annotator.Thickness) < 0.01;
        foreach (var child in Palette.Children.OfType<Button>())
        {
            bool sel = child.Tag is Color c && c == _annotator.Color;
            child.BorderBrush = sel ? Brushes.White : Brushes.Transparent;
        }
        _btnDelete.IsEnabled = _annotator.HasSelection;

        var crop = _annotator.Crop;
        string cropText = crop.Width == _annotator.ImageWidth && crop.Height == _annotator.ImageHeight
            ? $"{_annotator.ImageWidth}×{_annotator.ImageHeight} px"
            : $"크롭 {crop.Width}×{crop.Height} px (원본 {_annotator.ImageWidth}×{_annotator.ImageHeight})";
        string hint = _annotator.HasSelection
            ? "드래그 이동 · 핸들 크기 · Delete 삭제 · 방향키 이동 · Esc 해제"
            : "요소 클릭=선택 · Ctrl+드래그=그 위에 새로 · 휠 굵기 · Ctrl+휠 배율 · 우클릭 색 · Ctrl+Z/Y · Enter 복사 후 닫기";
        string zoomText = _userZoom is null ? $"{Math.Round(DisplayedScale() * 100)}% (맞춤)" : $"{Math.Round(DisplayedScale() * 100)}%";
        StatusText.Text = $"{cropText}  ·  {zoomText}  ·  {ToolLabel(_annotator.Tool)}  ·  {hint}";
        Title = $"shotbox — {cropText}";
    }

    private static string ToolLabel(Tool t) => Tools.FirstOrDefault(d => d.Tool == t)?.Label ?? t.ToString();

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
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.Z: _annotator.Undo(); e.Handled = true; return;
                case Key.Y: _annotator.Redo(); e.Handled = true; return;
                case Key.C: CopyToClipboard(); e.Handled = true; return;
                case Key.S: SaveAs(); e.Handled = true; return;
                case Key.OemPlus: case Key.Add: ZoomBy(1.25); e.Handled = true; return;
                case Key.OemMinus: case Key.Subtract: ZoomBy(1 / 1.25); e.Handled = true; return;
                case Key.D0: case Key.NumPad0: ZoomFit(); e.Handled = true; return;
            }
            return;
        }

        double step = shift ? 10 : 1;
        switch (e.Key)
        {
            case Key.R: SetTool(Tool.Rect); break;
            case Key.L: SetTool(Tool.Line); break;
            case Key.A: SetTool(Tool.Arrow); break;
            case Key.T: SetTool(Tool.Text); break;
            case Key.M: SetTool(Tool.Mosaic); break;
            case Key.N: SetTool(Tool.Number); break;
            case Key.C: SetTool(Tool.Crop); break;
            case Key.Delete:
            case Key.Back:
                if (!_annotator.HasSelection) return;
                _annotator.DeleteSelected();
                break;
            // 방향키: 선택이 있으면 이동, 없어도 삼킨다(섬네일 ListBox로 새면 편집 중 이미지가 바뀐다)
            case Key.Left: if (_annotator.HasSelection) _annotator.NudgeSelected(-step, 0); break;
            case Key.Right: if (_annotator.HasSelection) _annotator.NudgeSelected(step, 0); break;
            case Key.Up: if (_annotator.HasSelection) _annotator.NudgeSelected(0, -step); break;
            case Key.Down: if (_annotator.HasSelection) _annotator.NudgeSelected(0, step); break;
            case Key.Home:
            case Key.End:
            case Key.PageUp:
            case Key.PageDown:
                break;
            case Key.Enter:
                if (CopyToClipboard()) Close();
                break;
            case Key.Escape:
                if (_annotator.HasSelection) { _annotator.ClearSelection(); break; }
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
