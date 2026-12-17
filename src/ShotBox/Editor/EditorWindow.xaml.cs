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
using System.Windows.Shapes;
using ShotBox.Services;

namespace ShotBox.Editor;

public partial class EditorWindow : Window
{
    private static readonly string[] PaletteColors =
    {
        "#FF3B30", "#FF9500", "#FFD60A", "#34C759", "#0A84FF", "#AF52DE", "#FFFFFF", "#111111",
    };
    private static readonly double[] ThicknessSteps = { 2, 4, 6 };
    private static readonly string[] ThicknessLabels = { "가늘게", "보통", "굵게" };

    /// <summary>경로별 섬네일 캐시. 캡처마다 50장을 다시 디코딩하지 않게 한다(코드검수 M4).</summary>
    private static readonly Dictionary<string, BitmapSource> ThumbCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly Annotator _annotator;
    private readonly List<ThumbItem> _thumbs = new();
    private readonly ObservableCollection<Border> _thumbCells = new();
    private readonly List<(ToggleButton Button, Tool Tool)> _toolButtons = new();
    private readonly List<ToggleButton> _thickButtons = new();
    private double? _userZoom; // null = 창에 맞춤. 값이 있으면 물리 픽셀 기준 배율(1 = 100%)
    private double _dpiK = 1;  // 96/dpi
    private string? _currentPath;
    private Pending? _pending; // 전환 보호 띠가 묻고 있는 캡처
    private WindowState _visibleState = WindowState.Normal; // 최소화 직전 상태(새 캡처가 오면 이 상태로 되살린다)

    /// <summary>띠에서 "버리고 열기"를 누르면 열 캡처. 새 캡처는 Image가 있고(히스토리 저장이 실패해도 열린다), 섬네일은 Path만 있다.</summary>
    private sealed record Pending(string? Path, BitmapSource? Image);

    private sealed record ToolDef(Tool Tool, string Icon, string Label, string Key);
    private static readonly ToolDef[] Tools =
    {
        new(Tool.Rect, "rect", "둥근사각형", "R"),
        new(Tool.Line, "line", "선", "L"),
        new(Tool.Arrow, "arrow", "화살표", "A"),
        new(Tool.Text, "text", "텍스트", "T"),
        new(Tool.Mosaic, "mosaic", "모자이크", "M"),
        new(Tool.Number, "number", "번호", "N"),
        new(Tool.Crop, "crop", "크롭", "C"),
    };

    private const string ShortcutHelp =
        "도구  R 둥근사각형 · L 선 · A 화살표 · T 텍스트 · M 모자이크 · N 번호 · C 크롭\n" +
        "선택  그린 요소 클릭 = 선택 · 드래그 이동 · 핸들 크기 · Delete 삭제 · 방향키 1px(Shift 10px) · Ctrl+드래그 = 그 위에 새로\n" +
        "스타일  휠 = 굵기 · 우클릭 = 색 · 색·굵기 클릭은 선택 요소에 적용\n" +
        "배율  Ctrl+휠 · Ctrl + / − · Ctrl+0 맞춤\n" +
        "편집  Ctrl+Z 되돌리기 · Ctrl+Y 다시\n" +
        "내보내기  Ctrl+C 복사 · Ctrl+S 저장 · Enter 복사 후 닫기 · Esc 선택 해제 / 닫기";

    public EditorWindow(BitmapSource image, string? historyPath)
    {
        InitializeComponent();
        _annotator = new Annotator(Board, Viewport, SelLayer, Source);
        _annotator.Changed += RefreshState;

        var s = App.Current.Settings;
        _annotator.Thickness = ThicknessSteps.Contains(s.LastThickness) ? s.LastThickness : 4;
        try { _annotator.Color = (Color)ColorConverter.ConvertFromString(s.LastColor); } catch { }

        BuildCaption();
        BuildToolRow();
        BuildPalette();
        BuildThickness();
        BuildActions();
        BuildStrip();
        _annotator.Load(image);
        _currentPath = historyPath;

        Thumbs.ItemsSource = _thumbCells;
        App.Current.History.Changed += ReloadThumbs;
        ReloadThumbs();

        Loaded += (_, _) => ApplyZoom(VisualTreeHelper.GetDpi(this).PixelsPerInchX);
        DpiChanged += (_, e) => ApplyZoom(e.NewDpi.PixelsPerInchX);
        Fit.SizeChanged += (_, _) => RefreshState(); // 맞춤 배율이 바뀌면 제목줄 % 갱신
        Stage.SizeChanged += (_, _) => RefreshState(); // 비율이 같은 캡처로 바뀌면 Fit 크기가 그대로라 위 이벤트가 안 온다
        StateChanged += (_, _) => ApplyWindowState();
        PreviewKeyDown += OnKey;
        PreviewKeyDown += OnCtrlChanged;
        PreviewKeyUp += OnCtrlChanged;
        Stage.PreviewMouseWheel += OnWheel;
        Stage.MouseRightButtonUp += OnRightClick;
        Closed += (_, _) =>
        {
            App.Current.History.Changed -= ReloadThumbs;
            try { App.Current.Settings.Save(); } catch (Exception ex) { ErrorLog.Write("settings save", ex); } // 색·굵기 마지막 선택(휠마다 쓰지 않고 닫을 때 한 번)
        };

        ApplyWindowState();
        RefreshState();
    }

    // ─── 새 캡처 받기(창 하나만 사용) ─────────────────────────

    /// <summary>
    /// 이미 열린 편집 창에 새 캡처를 띄운다. 편집 내용이 있으면 전환 보호 띠로 먼저 묻는다(P11).
    /// 새 캡처는 히스토리에 먼저 저장되므로 취소해도 아래 줄에 남는다.
    /// </summary>
    public void ShowCapture(BitmapSource image, string? historyPath)
    {
        if (WindowState == WindowState.Minimized) WindowState = _visibleState;
        _annotator.CommitTextEditing();
        if (_annotator.CanUndo)
        {
            AskSwitch(new Pending(historyPath, image), "새 캡처가 들어왔습니다. 지금 편집을 버리고 열까요?");
            return;
        }
        OpenCapture(image, historyPath);
    }

    /// <summary>닫으면 사라질 편집 내용이 있는지.</summary>
    public bool HasEdits => _annotator.CanUndo;

    /// <summary>텍스트 상자에 남은 포커스를 걷어 도구 키·Enter·Esc가 창으로 오게 한다.</summary>
    public void FocusCanvas()
    {
        _annotator.CommitTextEditing();
        Focus();
    }

    private void OpenCapture(BitmapSource image, string? historyPath)
    {
        HideConfirm();
        _annotator.Load(image);
        _currentPath = historyPath;
        _userZoom = null; // 새 캡처는 창에 맞춤으로 시작
        ApplyZoom();
        MarkCurrentThumb();
    }

    // ─── 창 조절(커스텀 제목줄) ───────────────────────────────

    private void BuildCaption()
    {
        BtnMin.Click += (_, _) => WindowState = WindowState.Minimized;
        BtnMax.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        BtnClose.Click += (_, _) => Close();
    }

    private void ApplyWindowState()
    {
        if (WindowState != WindowState.Minimized) _visibleState = WindowState;
        bool max = WindowState == WindowState.Maximized;
        // WindowChrome 창은 최대화하면 크기 조절 테두리만큼 화면 밖으로 밀린다. 그만큼 안쪽 여백을 준다.
        Root.Margin = max ? new Thickness(8) : new Thickness(0);
        BtnMax.Content = max ? "" : "";
        BtnMax.ToolTip = max ? "이전 크기로" : "최대화";
    }

    // ─── 배율 ─────────────────────────────────────────────────

    private void ApplyZoom(double dpi)
    {
        _dpiK = 96.0 / dpi;
        _annotator.CursorScale = dpi / 96.0;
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

    private void BuildToolRow()
    {
        foreach (var d in Tools)
        {
            var b = new ToggleButton
            {
                Style = (Style)FindResource("ToolSeg"),
                Content = Icons.Make(d.Icon, 19),
                Tag = d.Key,
                ToolTip = $"{d.Label} ({d.Key}) · 이미 그린 요소를 누르면 선택·이동, Ctrl+드래그는 그 위에 새로 그리기",
            };
            b.Click += (_, _) => SetTool(d.Tool);
            ToolRow.Children.Add(b);
            _toolButtons.Add((b, d.Tool));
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
        for (int i = 0; i < ThicknessSteps.Length; i++)
        {
            double v = ThicknessSteps[i];
            var b = new ToggleButton
            {
                Style = (Style)FindResource("ThickSeg"),
                Content = new Rectangle { Width = 14, Height = v, RadiusX = 1.5, RadiusY = 1.5, Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)) },
                Tag = v,
                ToolTip = $"{ThicknessLabels[i]} (굵기 {v}) · 마우스 휠로 변경",
                Margin = new Thickness(1, 0, 1, 0),
            };
            b.Click += (_, _) => SetThickness(v);
            ThickRow.Children.Add(b);
            _thickButtons.Add(b);
        }
    }

    private void BuildActions()
    {
        // 삭제·되돌리기·다시 버튼은 두지 않는다(Delete, Ctrl+Z/Y, 우클릭 메뉴. 2026-11-08 사용자 결정)
        var copy = NewPill("copy", "복사", "Ctrl+C", "편집 결과를 클립보드로 (Ctrl+C) · Enter는 복사 후 닫기");
        copy.Click += (_, _) => CopyToClipboard();
        var save = NewPill("save", "저장", "Ctrl+S", "PNG로 저장 (Ctrl+S)");
        save.Click += (_, _) => SaveAs();
        var settings = NewPill("gear", "설정", "", "shotbox 설정");
        settings.Click += (_, _) => App.Current.OpenSettings();
        ActionRow.Children.Add(copy);
        ActionRow.Children.Add(save);
        ActionRow.Children.Add(settings);
    }

    private Button NewPill(string icon, string label, string key, string tooltip)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Icons.Make(icon, 15));
        sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        if (key.Length > 0)
            sp.Children.Add(new TextBlock { Text = key, FontSize = 10.5, Foreground = (Brush)FindResource("KeyFg"), Margin = new Thickness(6, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return new Button { Style = (Style)FindResource("Pill"), Content = sp, ToolTip = tooltip };
    }

    private void BuildStrip()
    {
        BtnStripLeft.Content = Icons.Make("left", 14, 1.5, (Brush)FindResource("FgDim"));
        BtnStripRight.Content = Icons.Make("right", 14, 1.5, (Brush)FindResource("FgDim"));
        BtnStripLeft.Click += (_, _) => ThumbScroller.ScrollToHorizontalOffset(ThumbScroller.HorizontalOffset - 300);
        BtnStripRight.Click += (_, _) => ThumbScroller.ScrollToHorizontalOffset(ThumbScroller.HorizontalOffset + 300);
        ThumbScroller.PreviewMouseWheel += (_, e) =>
        {
            ThumbScroller.ScrollToHorizontalOffset(ThumbScroller.HorizontalOffset - Math.Sign(e.Delta) * 100);
            e.Handled = true;
        };
        HelpIcon.Child = Icons.Make("help", 14, 1.5, (Brush)FindResource("FgDim"));
        HelpIcon.ToolTip = new TextBlock { Text = ShortcutHelp, FontSize = 12, LineHeight = 20 };
        BtnConfirmOpen.Click += (_, _) => OpenPending();
        BtnConfirmCancel.Click += (_, _) => HideConfirm();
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
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && _userZoom is not null)
        {
            // 확대 모드에서 Shift+휠: 가로 스크롤
            Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - Math.Sign(e.Delta) * 60);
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
        // 캔버스 우클릭: 색 고르기(Flameshot 방식) + 선택 요소 삭제
        var menu = new ContextMenu();
        if (_annotator.HasSelection)
        {
            var del = new MenuItem { Header = "선택 삭제", InputGestureText = "Delete" };
            del.Click += (_, _) => _annotator.DeleteSelected();
            menu.Items.Add(del);
            menu.Items.Add(new Separator());
        }
        foreach (var hex in PaletteColors)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            bool cur = c == _annotator.Color;
            var item = new MenuItem
            {
                Header = cur ? $"{hex}  (현재)" : hex,
                Icon = new Rectangle { Width = 14, Height = 14, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(c), Stroke = cur ? Brushes.Black : Brushes.Gray, StrokeThickness = cur ? 2 : 0.5 },
            };
            item.Click += (_, _) => SetColor(c);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        for (int i = 0; i < ThicknessSteps.Length; i++)
        {
            double v = ThicknessSteps[i];
            var item = new MenuItem { Header = $"굵기 {ThicknessLabels[i]}", IsChecked = Math.Abs(v - _annotator.Thickness) < 0.01 };
            item.Click += (_, _) => SetThickness(v);
            menu.Items.Add(item);
        }
        menu.PlacementTarget = Stage;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void RefreshState()
    {
        foreach (var (b, t) in _toolButtons) b.IsChecked = t == _annotator.Tool;
        foreach (var b in _thickButtons) b.IsChecked = Math.Abs((double)b.Tag - _annotator.Thickness) < 0.01;
        foreach (var child in Palette.Children.OfType<Button>())
        {
            bool sel = child.Tag is Color c && c == _annotator.Color;
            child.BorderBrush = sel ? Brushes.White : Brushes.Transparent;
        }

        var crop = _annotator.Crop;
        string cropText = crop.Width == _annotator.ImageWidth && crop.Height == _annotator.ImageHeight
            ? $"{_annotator.ImageWidth}×{_annotator.ImageHeight}"
            : $"크롭 {crop.Width}×{crop.Height} (원본 {_annotator.ImageWidth}×{_annotator.ImageHeight})";
        string zoomText = _userZoom is null ? $"{Math.Round(DisplayedScale() * 100)}% 맞춤" : $"{Math.Round(DisplayedScale() * 100)}%";
        SubText.Text = $"{cropText} · {zoomText}";
        Title = $"shotbox — {cropText} px";

        Mouse.UpdateCursor(); // 도구·색·굵기·다음 번호가 커서에 보이므로 함께 갱신
        StatusText.Text = _annotator.HasSelection
            ? "선택 · 드래그 이동 · 핸들 크기 · Delete 삭제 · 방향키 이동 · Esc 해제"
            : $"{ToolLabel(_annotator.Tool)} · 클릭=선택 · Ctrl+드래그=새로 · 휠 굵기 · Ctrl+휠 배율 · 우클릭 색";
    }

    /// <summary>Ctrl을 누르거나 떼면 요소 위에서 선택/새로 그리기가 바뀌므로 마우스를 움직이지 않아도 커서를 다시 정한다.</summary>
    private static void OnCtrlChanged(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) Mouse.UpdateCursor();
    }

    private static string ToolLabel(Tool t) => Tools.FirstOrDefault(d => d.Tool == t)?.Label ?? t.ToString();

    // ─── 키보드 ────────────────────────────────────────────────

    private void OnKey(object sender, KeyEventArgs e)
    {
        // 한글 IME가 한글 모드면 R/L/A… 가 ImeProcessed로 들어온다. 실제 키로 바꿔 본다(코드검수 K1).
        var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        bool editingText = Keyboard.FocusedElement is TextBox tb && Board.Children.Contains(tb);
        if (editingText)
        {
            // Esc 또는 Ctrl+Enter로 입력 끝(Enter는 줄바꿈)
            if (key == Key.Escape || (ctrl && key == Key.Enter))
            {
                _annotator.CommitTextEditing();
                Focus();
                e.Handled = true;
            }
            return; // 텍스트 상자 안에서는 단축키를 가로채지 않는다
        }

        if (ConfirmBand.Visibility == Visibility.Visible)
        {
            if (key == Key.Escape) { HideConfirm(); e.Handled = true; return; }
            if (key == Key.Enter) { OpenPending(); e.Handled = true; return; }
            if (!ctrl) return; // 띠가 떠 있는 동안 도구 키는 무시, Ctrl 조합(복사·되돌리기 등)은 통과
        }

        if (ctrl)
        {
            switch (key)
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
        switch (key)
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
            // 방향키: 선택이 있으면 이동, 없어도 삼킨다(Window 기본 처리로 포커스가 버튼으로 옮겨가는 것 방지)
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
        var img = _annotator.Render(); // 대화상자가 떠 있는 동안 새 캡처가 이 창에 들어올 수 있어 먼저 만들어 둔다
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
            ImageIO.SavePng(img, dlg.FileName);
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
        _thumbs.Clear();
        _thumbCells.Clear();
        var paths = App.Current.History.List();
        foreach (var stale in ThumbCache.Keys.Except(paths, StringComparer.OrdinalIgnoreCase).ToList()) ThumbCache.Remove(stale);
        foreach (var p in paths)
        {
            try
            {
                if (!ThumbCache.TryGetValue(p, out var thumb))
                {
                    thumb = ImageIO.LoadThumbnail(p, 120);
                    ThumbCache[p] = thumb;
                }
                var item = new ThumbItem(p, thumb, MakeThumbCell);
                _thumbs.Add(item);
                _thumbCells.Add(item.Cell);
            }
            catch (Exception ex) { ErrorLog.Write("thumb", ex); }
        }
        Dispatcher.BeginInvoke(MarkCurrentThumb, System.Windows.Threading.DispatcherPriority.Loaded); // 새 셀이 레이아웃된 뒤 BringIntoView
        if (_pending is { Image: null, Path: { } pending } && !paths.Contains(pending, StringComparer.OrdinalIgnoreCase)) HideConfirm();
    }

    private FrameworkElement MakeThumbCell(ThumbItem item)
    {
        var cell = new Border
        {
            Width = 92, Height = 58, Margin = new Thickness(4, 0, 4, 0),
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromRgb(22, 22, 22)),
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = item.Name,
            Tag = item,
            Child = new Image { Source = item.Thumb, Stretch = Stretch.Uniform, Margin = new Thickness(1) },
        };
        cell.Clip = new RectangleGeometry(new Rect(0, 0, 92, 58), 7, 7);
        bool pressed = false;
        cell.MouseLeftButtonDown += (_, _) => pressed = true;
        cell.MouseLeave += (_, _) => pressed = false;
        cell.MouseLeftButtonUp += (_, _) => { if (pressed) { pressed = false; RequestOpen(item.Path); } };
        return cell;
    }

    private void MarkCurrentThumb()
    {
        var ring = new SolidColorBrush(Color.FromRgb(0x2D, 0x7D, 0xFF));
        foreach (var t in _thumbs)
        {
            bool cur = string.Equals(t.Path, _currentPath, StringComparison.OrdinalIgnoreCase);
            t.Cell.BorderBrush = cur ? ring : Brushes.Transparent;
            if (cur) t.Cell.BringIntoView();
        }
    }

    /// <summary>섬네일 클릭. 편집 내용이 있으면 전환 보호 띠로 먼저 묻는다(P11).</summary>
    private void RequestOpen(string path)
    {
        if (string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase)) { HideConfirm(); return; }
        _annotator.CommitTextEditing();
        if (_annotator.CanUndo)
        {
            AskSwitch(new Pending(path, null), "편집 내용이 있습니다. 버리고 다른 캡처를 열까요?");
            return;
        }
        HideConfirm();
        OpenFromHistory(path);
    }

    private void AskSwitch(Pending pending, string text)
    {
        _pending = pending;
        ConfirmText.Text = text;
        ConfirmBand.Visibility = Visibility.Visible;
    }

    private void OpenPending()
    {
        var p = _pending;
        HideConfirm();
        if (p?.Image is not null) OpenCapture(p.Image, p.Path);
        else if (p?.Path is not null) OpenFromHistory(p.Path);
    }

    private void HideConfirm()
    {
        _pending = null;
        ConfirmBand.Visibility = Visibility.Collapsed;
    }

    private void OpenFromHistory(string path)
    {
        try
        {
            _annotator.Load(ImageIO.Load(path));
            _currentPath = path;
            MarkCurrentThumb();
            RefreshState();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("thumb load", ex);
            StatusText.Text = "이미지를 열지 못했습니다.";
        }
    }

    private sealed class ThumbItem
    {
        public ThumbItem(string path, BitmapSource thumb, Func<ThumbItem, FrameworkElement> cellFactory)
        {
            Path = path; Thumb = thumb; Cell = (Border)cellFactory(this);
        }
        public string Path { get; }
        public BitmapSource Thumb { get; }
        public Border Cell { get; }
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    }
}
