using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ShotBox.Editor;

public enum Tool { Rect, Line, Arrow, Text, Mosaic, Number, Crop }

/// <summary>
/// 편집 보드. Board(Canvas)는 이미지 픽셀 좌표계이고, Viewport(Grid)가 크롭 창 역할을 한다.
/// 선택 표시(테두리·핸들)는 Viewport 바깥의 SelLayer에 그려 내보내기에 섞이지 않는다.
/// 내보내기는 Viewport를 VisualBrush로 그려 크롭 크기의 비트맵을 1:1로 만든다.
/// </summary>
public sealed class Annotator
{
    private readonly Canvas _board;
    private readonly Grid _viewport;
    private readonly Canvas _selLayer;
    private readonly Image _image;
    private readonly Stack<IEditAction> _undo = new();
    private readonly Stack<IEditAction> _redo = new();

    private BitmapSource? _source;
    private Int32Rect _crop;
    private int _numberCounter = 1;

    // 그리기 드래그
    private Point _start;
    private Shape? _live;
    private Rectangle? _marquee;

    // 선택·이동·크기 조절
    private enum DragMode { None, Draw, Move, Handle }
    private DragMode _mode = DragMode.None;
    private UIElement? _selected;
    private readonly List<Rectangle> _handles = new();
    private Rectangle? _outline;
    private int _handleIndex;
    private ElemState? _dragBefore;

    private const double HandleSize = 10;

    public Tool Tool { get; set; } = Tool.Rect;
    public Color Color { get; set; } = (Color)ColorConverter.ConvertFromString("#FF3B30");
    public double Thickness { get; set; } = 4;

    public Int32Rect Crop => _crop;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int ImageWidth => _source?.PixelWidth ?? 0;
    public int ImageHeight => _source?.PixelHeight ?? 0;
    public bool HasSelection => _selected is not null;

    /// <summary>커서 이미지를 그릴 모니터 배율(1.5 = 150%).</summary>
    public double CursorScale { get; set; } = 1;

    public event Action? Changed;

    public Annotator(Canvas board, Grid viewport, Canvas selLayer, Image image)
    {
        _board = board;
        _viewport = viewport;
        _selLayer = selLayer;
        _image = image;
        _board.Background = Brushes.Transparent;
        _selLayer.Background = null; // 자식(핸들)만 히트테스트

        _board.PreviewMouseLeftButtonDown += OnDown;
        _board.MouseMove += OnMove;
        _board.AddHandler(Mouse.QueryCursorEvent, new QueryCursorEventHandler(OnQueryCursor), handledEventsToo: true);
        _board.MouseLeftButtonUp += OnUp;
        _board.LostMouseCapture += (_, _) => { if (_mode != DragMode.None) EndDrag(null); };

        _selLayer.MouseMove += OnMove;
        _selLayer.MouseLeftButtonUp += OnUp;
        _selLayer.LostMouseCapture += (_, _) => { if (_mode != DragMode.None) EndDrag(null); };
    }

    public void Load(BitmapSource source)
    {
        ClearSelection();
        _mode = DragMode.None;
        _live = null;
        _marquee = null;
        _dragBefore = null;
        if (_board.IsMouseCaptured) _board.ReleaseMouseCapture();
        if (_selLayer.IsMouseCaptured) _selLayer.ReleaseMouseCapture();
        _source = source;
        _image.Source = source;
        _image.Width = source.PixelWidth;
        _image.Height = source.PixelHeight;
        Canvas.SetLeft(_image, 0);
        Canvas.SetTop(_image, 0);
        _board.Width = source.PixelWidth;
        _board.Height = source.PixelHeight;

        for (int i = _board.Children.Count - 1; i >= 0; i--)
            if (!ReferenceEquals(_board.Children[i], _image)) _board.Children.RemoveAt(i);

        _undo.Clear();
        _redo.Clear();
        _numberCounter = 1;
        ApplyCrop(new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight));
        Changed?.Invoke();
    }

    internal void ApplyCrop(Int32Rect c)
    {
        _crop = c;
        _viewport.Width = c.Width;
        _viewport.Height = c.Height;
        _selLayer.Width = c.Width;
        _selLayer.Height = c.Height;
        var t = new TranslateTransform(-c.X, -c.Y);
        _board.RenderTransform = t;
        _selLayer.RenderTransform = t;
        UpdateSelectionVisuals();
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        ClearSelection();
        var a = _undo.Pop();
        a.Undo();
        _redo.Push(a);
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        ClearSelection();
        var a = _redo.Pop();
        a.Redo();
        _undo.Push(a);
        Changed?.Invoke();
    }

    private void Push(IEditAction a)
    {
        _undo.Push(a);
        _redo.Clear();
        Changed?.Invoke();
    }

    /// <summary>현재 크롭 범위를 1:1 픽셀로 렌더링한다. 선택 표시는 SelLayer에 있어 포함되지 않는다.</summary>
    public BitmapSource Render()
    {
        CommitTextEditing();
        _viewport.UpdateLayout();
        int w = Math.Max(1, _crop.Width), h = Math.Max(1, _crop.Height);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new VisualBrush(_viewport)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, w, h),
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public void CommitTextEditing()
    {
        if (Keyboard.FocusedElement is TextBox tb && _board.Children.Contains(tb))
        {
            Keyboard.ClearFocus();
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(tb), null);
        }
    }

    private Brush Brush => new SolidColorBrush(Color);

    /// <summary>히트한 시각 요소가 보드 안 텍스트 상자(의 내부)인지. e.OriginalSource는 TextBoxView라 'is TextBox'로는 못 잡는다.</summary>
    public TextBox? TextBoxAt(object? source)
    {
        var d = source as DependencyObject;
        while (d is not null)
        {
            if (d is TextBox tb) return _board.Children.Contains(tb) ? tb : null;
            if (ReferenceEquals(d, _board)) return null;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    // ─── 선택 ─────────────────────────────────────────────────

    public void Select(UIElement? el)
    {
        if (ReferenceEquals(_selected, el)) { UpdateSelectionVisuals(); return; }
        _selected = el;
        UpdateSelectionVisuals();
        Changed?.Invoke();
    }

    public void ClearSelection() => Select(null);

    /// <summary>선택된 요소를 지운다(되돌리기 가능, z순서 보존).</summary>
    public void DeleteSelected()
    {
        if (_selected is null) return;
        var el = _selected;
        int index = _board.Children.IndexOf(el);
        if (index < 0) return;
        ClearSelection();
        _board.Children.RemoveAt(index);
        Push(new DeleteAction(_board, el, index));
    }

    /// <summary>선택 요소를 dx,dy만큼 옮긴다(방향키).</summary>
    public void NudgeSelected(double dx, double dy)
    {
        if (_selected is null) return;
        var before = GetState(_selected);
        var after = before.Shifted(dx, dy);
        SetState(_selected, after);
        UpdateSelectionVisuals();
        Push(new StateAction(this, _selected, before, after));
    }

    /// <summary>현재 색·굵기를 선택 요소에 적용한다.</summary>
    public void ApplyStyleToSelected()
    {
        if (_selected is null) return;
        var el = _selected;
        var before = CaptureStyle(el);
        ApplyStyle(el, Color, Thickness);
        var after = CaptureStyle(el);
        if (StyleEquals(before, after)) return;
        Push(new DelegateAction(el, () => RestoreStyle(el, before), () => RestoreStyle(el, after)));
        UpdateSelectionVisuals();
    }

    private static bool IsAnnotation(UIElement el) => el is Rectangle or Line or Path or TextBox or Grid or Image;

    private UIElement? HitAt(Point p)
    {
        for (int i = _board.Children.Count - 1; i >= 0; i--)
        {
            var el = _board.Children[i];
            if (ReferenceEquals(el, _image) || ReferenceEquals(el, _live) || ReferenceEquals(el, _marquee)) continue;
            if (!IsAnnotation(el)) continue;
            var st = GetState(el);
            if (st.IsLine)
            {
                double thick = (el as Shape)?.StrokeThickness ?? 4;
                if (DistanceToSegment(p, st.P1, st.P2) <= thick / 2 + 8) return el; // 선·화살표: 굵기 절반 + 8px
            }
            else
            {
                var r = st.Box;
                r.Inflate(el is Rectangle or Image ? 8 : 6, el is Rectangle or Image ? 8 : 6); // 사각형·모자이크는 바깥 8px + 안쪽 전체, 텍스트·번호는 6px
                if (r.Contains(p)) return el;
            }
        }
        return null;
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var h in _handles) _selLayer.Children.Remove(h);
        _handles.Clear();
        if (_outline is not null) { _selLayer.Children.Remove(_outline); _outline = null; }
        if (_selected is null || !_board.Children.Contains(_selected)) { _selected = null; return; }

        var st = GetState(_selected);
        var points = new List<(Point P, Cursor C)>();
        if (st.IsLine)
        {
            points.Add((st.P1, Cursors.Cross));
            points.Add((st.P2, Cursors.Cross));
        }
        else
        {
            var r = st.Box;
            _outline = new Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromArgb(230, 45, 125, 255)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false,
                Width = Math.Max(1, r.Width + 6),
                Height = Math.Max(1, r.Height + 6),
            };
            Canvas.SetLeft(_outline, r.X - 3);
            Canvas.SetTop(_outline, r.Y - 3);
            _selLayer.Children.Add(_outline);
            if (st.Resizable)
            {
                points.Add((new Point(r.Left, r.Top), Cursors.SizeNWSE));
                points.Add((new Point(r.Left + r.Width / 2, r.Top), Cursors.SizeNS));
                points.Add((new Point(r.Right, r.Top), Cursors.SizeNESW));
                points.Add((new Point(r.Right, r.Top + r.Height / 2), Cursors.SizeWE));
                points.Add((new Point(r.Right, r.Bottom), Cursors.SizeNWSE));
                points.Add((new Point(r.Left + r.Width / 2, r.Bottom), Cursors.SizeNS));
                points.Add((new Point(r.Left, r.Bottom), Cursors.SizeNESW));
                points.Add((new Point(r.Left, r.Top + r.Height / 2), Cursors.SizeWE));
            }
        }
        for (int i = 0; i < points.Count; i++)
        {
            var h = new Rectangle
            {
                Width = HandleSize, Height = HandleSize,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(45, 125, 255)),
                StrokeThickness = 1.5,
                Cursor = points[i].C,
                Tag = i,
            };
            Canvas.SetLeft(h, points[i].P.X - HandleSize / 2);
            Canvas.SetTop(h, points[i].P.Y - HandleSize / 2);
            h.MouseLeftButtonDown += OnHandleDown;
            _selLayer.Children.Add(h);
            _handles.Add(h);
        }
    }

    private void OnHandleDown(object sender, MouseButtonEventArgs e)
    {
        if (_selected is null || sender is not Rectangle h) return;
        CommitTextEditing();
        _mode = DragMode.Handle;
        _handleIndex = (int)h.Tag;
        _dragBefore = GetState(_selected);
        _start = e.GetPosition(_board);
        _selLayer.CaptureMouse();
        e.Handled = true;
    }

    // ─── 커서 ─────────────────────────────────────────────────

    private void OnQueryCursor(object sender, QueryCursorEventArgs e)
    {
        var p = Clamp(e.GetPosition(_board));
        var c = CursorAt(new Point(Math.Round(p.X), Math.Round(p.Y)), e.OriginalSource); // OnDown과 같은 반올림
        if (c is null) return; // 텍스트 상자의 I빔을 그대로 둔다
        e.Cursor = c;
        e.Handled = true;
    }

    /// <summary>그 자리를 누르면 일어날 일에 맞는 커서. OnDown의 판정 순서와 같아야 한다.</summary>
    private Cursor? CursorAt(Point p, object? source)
    {
        if (_mode == DragMode.Draw) return ToolCursor.Plain(CursorScale);
        if (_mode != DragMode.None) return Cursors.SizeAll;
        bool forceDraw = (Keyboard.Modifiers & ModifierKeys.Control) != 0 || Tool == Tool.Crop;
        var hit = forceDraw ? null : HitAt(p);
        if (hit is TextBox tb && Keyboard.FocusedElement == tb) return Cursors.IBeam;
        if (hit is not null) return Cursors.SizeAll;
        if (TextBoxAt(source) is not null) return null;
        return ToolCursor.For(Tool, Color, Thickness, _numberCounter, CursorScale);
    }

    // ─── 마우스 ────────────────────────────────────────────────

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (_source is null || _mode != DragMode.None) return;
        var p = Clamp(e.GetPosition(_board));
        p = new Point(Math.Round(p.X), Math.Round(p.Y));
        _start = p;

        // 어떤 도구든, 이미 그린 요소 위를 누르면 선택·이동이다. Ctrl을 누른 채면 선택을 건너뛰고 그 자리에 새로 그린다.
        // 크롭은 영역 작업이라 예외: 선 위에서 드래그를 시작해도 크롭이다(2026-11-08 테스트에서 화살표 위 시작점이 선택으로 빠짐).
        bool forceDraw = (Keyboard.Modifiers & ModifierKeys.Control) != 0 || Tool == Tool.Crop;
        var hit = forceDraw ? null : HitAt(p);
        if (hit is not null)
        {
            if (hit is TextBox tb)
            {
                if (e.ClickCount == 2 || Keyboard.FocusedElement == tb)
                {
                    // 더블클릭(또는 이미 편집 중): 텍스트 편집
                    Select(tb);
                    tb.Focus();
                    Keyboard.Focus(tb);
                    return;
                }
            }
            CommitTextEditing();
            Select(hit);
            _mode = DragMode.Move;
            _dragBefore = GetState(hit);
            _board.CaptureMouse();
            e.Handled = true;
            return;
        }

        if (TextBoxAt(e.OriginalSource) is not null) return; // 편집 중인 텍스트 상자 안 클릭(캐럿 이동)
        CommitTextEditing();
        ClearSelection();

        switch (Tool)
        {
            case Tool.Text:
                AddText(p);
                e.Handled = true;
                return;
            case Tool.Number:
                AddNumber(p);
                e.Handled = true;
                return;
            case Tool.Rect:
                _live = new Rectangle { RadiusX = 6, RadiusY = 6, Stroke = Brush, StrokeThickness = Thickness, StrokeLineJoin = PenLineJoin.Round };
                break;
            case Tool.Line:
                _live = new Line { Stroke = Brush, StrokeThickness = Thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                break;
            case Tool.Arrow:
                _live = new Path { Stroke = Brush, Fill = Brush, StrokeThickness = Thickness, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Tag = new ArrowInfo(p, p) };
                break;
            case Tool.Mosaic:
            case Tool.Crop:
                _marquee = new Rectangle
                {
                    Stroke = Tool == Tool.Crop ? Brushes.White : Brushes.Gold,
                    StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 4, 3 },
                    Fill = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                };
                break;
        }

        if (_live is not null) _board.Children.Add(_live);
        if (_marquee is not null) _board.Children.Add(_marquee);
        _mode = DragMode.Draw;
        _board.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_mode == DragMode.None) return;
        var p = Clamp(e.GetPosition(_board));
        UpdateDrag(p);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_mode == DragMode.None) return;
        var p = Clamp(e.GetPosition(_board));
        UpdateDrag(p); // 이동 이벤트가 빠졌어도 마지막 좌표로 맞춘다
        var mode = _mode;
        _mode = DragMode.None; // ReleaseMouseCapture가 LostMouseCapture를 동기 호출하므로 그 전에 끈다
        _board.ReleaseMouseCapture();
        _selLayer.ReleaseMouseCapture();
        _mode = mode;
        EndDrag(p);
        Mouse.UpdateCursor();
        e.Handled = true;
    }

    private void UpdateDrag(Point p)
    {
        switch (_mode)
        {
            case DragMode.Draw:
                UpdateDraw(p);
                break;
            case DragMode.Move when _selected is not null && _dragBefore is not null:
                SetState(_selected, _dragBefore.Shifted(p.X - _start.X, p.Y - _start.Y));
                UpdateSelectionVisuals();
                break;
            case DragMode.Handle when _selected is not null && _dragBefore is not null:
                SetState(_selected, ResizeState(_dragBefore, _handleIndex, p));
                UpdateSelectionVisuals();
                break;
        }
    }

    private void UpdateDraw(Point p)
    {
        p = new Point(Math.Round(p.X), Math.Round(p.Y)); // 반 픽셀 떨림 방지
        var r = RectOf(_start, p);
        switch (_live)
        {
            case Rectangle rect:
                {
                    // 테두리가 드래그한 영역 안쪽에 놓이게 굵기의 절반만큼 들여 그린다(커서 아래 선이 반만 보이던 문제)
                    double t = rect.StrokeThickness;
                    double w = Math.Max(1, r.Width - t), h = Math.Max(1, r.Height - t);
                    Canvas.SetLeft(rect, r.X + t / 2); Canvas.SetTop(rect, r.Y + t / 2);
                    rect.Width = w; rect.Height = h;
                }
                break;
            case Line line:
                line.X1 = _start.X; line.Y1 = _start.Y; line.X2 = p.X; line.Y2 = p.Y;
                break;
            case Path path:
                path.Tag = new ArrowInfo(_start, p);
                path.Data = ArrowGeometry(_start, p, path.StrokeThickness);
                break;
        }
        if (_marquee is not null)
        {
            Canvas.SetLeft(_marquee, r.X); Canvas.SetTop(_marquee, r.Y);
            _marquee.Width = r.Width; _marquee.Height = r.Height;
        }
    }

    private void EndDrag(Point? end)
    {
        var mode = _mode;
        _mode = DragMode.None;
        var p = end ?? _start;

        if (mode is DragMode.Move or DragMode.Handle)
        {
            if (_selected is not null && _dragBefore is not null)
            {
                var after = GetState(_selected);
                if (!after.Equals(_dragBefore)) Push(new StateAction(this, _selected, _dragBefore, after));
            }
            _dragBefore = null;
            return;
        }

        var r = RectOf(_start, p);
        if (_live is not null)
        {
            var el = _live;
            _live = null;
            bool tooSmall = el is Rectangle ? (r.Width < 3 && r.Height < 3) : (Math.Abs(p.X - _start.X) < 3 && Math.Abs(p.Y - _start.Y) < 3);
            if (tooSmall) { _board.Children.Remove(el); return; }
            Push(new AddElementAction(_board, el));
            return;
        }

        if (_marquee is not null)
        {
            _board.Children.Remove(_marquee);
            _marquee = null;
            var ir = ToInt(r);
            if (ir.Width < 2 || ir.Height < 2) return;
            if (Tool == Tool.Crop)
            {
                var before = _crop;
                ApplyCrop(ir);
                Push(new CropAction(this, before, ir));
            }
            else
            {
                AddMosaic(ir);
            }
        }
    }

    // ─── 요소 상태(이동·크기) ───────────────────────────────────

    private sealed record ArrowInfo(Point A, Point B);

    private sealed class ElemState : IEquatable<ElemState>
    {
        public Rect Box;
        public Point P1, P2;
        public bool IsLine;
        public bool Resizable;
        public ElemState Shifted(double dx, double dy) => new()
        {
            Box = new Rect(Box.X + dx, Box.Y + dy, Box.Width, Box.Height),
            P1 = new Point(P1.X + dx, P1.Y + dy), P2 = new Point(P2.X + dx, P2.Y + dy),
            IsLine = IsLine, Resizable = Resizable,
        };
        public bool Equals(ElemState? o) => o is not null && Box == o.Box && P1 == o.P1 && P2 == o.P2;
        public override bool Equals(object? obj) => Equals(obj as ElemState);
        public override int GetHashCode() => HashCode.Combine(Box, P1, P2);
    }

    private static Size SizeOf(FrameworkElement fe) => new(
        double.IsNaN(fe.Width) ? fe.ActualWidth : fe.Width,
        double.IsNaN(fe.Height) ? fe.ActualHeight : fe.Height);

    private ElemState GetState(UIElement el)
    {
        switch (el)
        {
            case Line l:
                return new ElemState { IsLine = true, P1 = new Point(l.X1, l.Y1), P2 = new Point(l.X2, l.Y2) };
            case Path pth when pth.Tag is ArrowInfo a:
                return new ElemState { IsLine = true, P1 = a.A, P2 = a.B };
            case FrameworkElement fe:
                var s = SizeOf(fe);
                return new ElemState
                {
                    Box = new Rect(Canvas.GetLeft(fe), Canvas.GetTop(fe), s.Width, s.Height),
                    Resizable = fe is Rectangle or Image,
                };
            default:
                return new ElemState();
        }
    }

    private void SetState(UIElement el, ElemState s)
    {
        switch (el)
        {
            case Line l:
                l.X1 = s.P1.X; l.Y1 = s.P1.Y; l.X2 = s.P2.X; l.Y2 = s.P2.Y;
                break;
            case Path pth:
                pth.Tag = new ArrowInfo(s.P1, s.P2);
                pth.Data = ArrowGeometry(s.P1, s.P2, pth.StrokeThickness);
                break;
            case Image img when img.Tag is int cell && _source is not null:
                Canvas.SetLeft(img, s.Box.X); Canvas.SetTop(img, s.Box.Y);
                img.Width = s.Box.Width; img.Height = s.Box.Height;
                var ir = Monitors0.Clamp(ToInt(s.Box), new Int32Rect(0, 0, _source.PixelWidth, _source.PixelHeight));
                if (ir.Width >= 1 && ir.Height >= 1) img.Source = Mosaic(_source, ir, cell);
                break;
            case FrameworkElement fe:
                Canvas.SetLeft(fe, s.Box.X); Canvas.SetTop(fe, s.Box.Y);
                if (s.Resizable) { fe.Width = s.Box.Width; fe.Height = s.Box.Height; }
                break;
        }
    }

    private static ElemState ResizeState(ElemState before, int handle, Point p)
    {
        if (before.IsLine)
        {
            return new ElemState { IsLine = true, P1 = handle == 0 ? p : before.P1, P2 = handle == 1 ? p : before.P2 };
        }
        double l = before.Box.Left, t = before.Box.Top, r = before.Box.Right, b = before.Box.Bottom;
        switch (handle)
        {
            case 0: l = p.X; t = p.Y; break;
            case 1: t = p.Y; break;
            case 2: r = p.X; t = p.Y; break;
            case 3: r = p.X; break;
            case 4: r = p.X; b = p.Y; break;
            case 5: b = p.Y; break;
            case 6: l = p.X; b = p.Y; break;
            case 7: l = p.X; break;
        }
        double nl = Math.Min(l, r), nr = Math.Max(l, r), nt = Math.Min(t, b), nb = Math.Max(t, b);
        return new ElemState { Box = new Rect(nl, nt, Math.Max(4, nr - nl), Math.Max(4, nb - nt)), Resizable = true };
    }

    // ─── 스타일(색·굵기) ──────────────────────────────────────

    private static bool StyleEquals(object?[] a, object?[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] is SolidColorBrush ba && b[i] is SolidColorBrush bb) { if (ba.Color != bb.Color) return false; continue; }
            if (a[i] is double da && b[i] is double db) { if (Math.Abs(da - db) > 0.001) return false; continue; }
            if (!Equals(a[i], b[i])) return false;
        }
        return true;
    }

    private static object?[] CaptureStyle(UIElement el) => el switch
    {
        Path p => new object?[] { p.Stroke, p.Fill, p.StrokeThickness },
        Shape s => new object?[] { s.Stroke, s.StrokeThickness },
        TextBox tb => new object?[] { tb.Foreground, tb.FontSize },
        Grid g => new object?[] { g.Children.OfType<Ellipse>().FirstOrDefault()?.Fill },
        _ => Array.Empty<object?>(),
    };

    private static void RestoreStyle(UIElement el, object?[] st)
    {
        switch (el)
        {
            case Path p: p.Stroke = (Brush?)st[0]; p.Fill = (Brush?)st[1]; p.StrokeThickness = (double)st[2]!; if (p.Tag is ArrowInfo a) p.Data = ArrowGeometry(a.A, a.B, p.StrokeThickness); break;
            case Shape s: s.Stroke = (Brush?)st[0]; s.StrokeThickness = (double)st[1]!; break;
            case TextBox tb: tb.Foreground = (Brush?)st[0]; tb.CaretBrush = (Brush?)st[0]; tb.FontSize = (double)st[1]!; break;
            case Grid g: SetNumberFill(g, (Brush?)st[0]); break;
        }
    }

    private static void ApplyStyle(UIElement el, Color color, double thickness)
    {
        var brush = new SolidColorBrush(color);
        switch (el)
        {
            case Path p: p.Stroke = brush; p.Fill = brush; p.StrokeThickness = thickness; if (p.Tag is ArrowInfo a) p.Data = ArrowGeometry(a.A, a.B, thickness); break;
            case Shape s: s.Stroke = brush; s.StrokeThickness = thickness; break;
            case TextBox tb: tb.Foreground = brush; tb.CaretBrush = brush; tb.FontSize = 12 + thickness * 3; break;
            case Grid g: SetNumberFill(g, brush); break;
        }
    }

    /// <summary>번호 원의 색. 흰 원에서는 숫자가 안 보이므로 검은 숫자로 바꾼다(커서 미리보기와 같은 규칙).</summary>
    private static void SetNumberFill(Grid g, Brush? fill)
    {
        if (g.Children.OfType<Ellipse>().FirstOrDefault() is { } e) e.Fill = fill;
        if (g.Children.OfType<TextBlock>().FirstOrDefault() is { } t)
            t.Foreground = fill is SolidColorBrush { Color: var c } && c == Colors.White ? Brushes.Black : Brushes.White;
    }

    // ─── 도구 ─────────────────────────────────────────────────

    private void AddText(Point p)
    {
        var brush = Brush;
        var tb = new TextBox
        {
            FontSize = 12 + Thickness * 3,
            FontFamily = (FontFamily)Application.Current.FindResource("AppFont"),
            FontWeight = FontWeights.SemiBold,
            Foreground = brush,
            CaretBrush = brush,
            Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.FromArgb(160, 128, 128, 128)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3, 1, 3, 1),
            MinWidth = 40,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            Cursor = Cursors.IBeam,
        };
        tb.GotKeyboardFocus += (_, _) => tb.BorderThickness = new Thickness(1);
        tb.TextChanged += (_, _) => { if (ReferenceEquals(_selected, tb)) { tb.UpdateLayout(); UpdateSelectionVisuals(); } };
        tb.LostKeyboardFocus += (_, _) =>
        {
            tb.BorderThickness = new Thickness(0);
            if (string.IsNullOrWhiteSpace(tb.Text))
            {
                if (ReferenceEquals(_selected, tb)) ClearSelection();
                _board.Children.Remove(tb);
                RemoveActionsFor(tb);
            }
        };
        Canvas.SetLeft(tb, p.X);
        Canvas.SetTop(tb, p.Y - tb.FontSize * 0.7);
        _board.Children.Add(tb);
        Push(new AddElementAction(_board, tb));
        tb.Loaded += (_, _) => { tb.Focus(); Keyboard.Focus(tb); };
        if (tb.IsLoaded) { tb.Focus(); Keyboard.Focus(tb); }
    }

    private void RemoveActionsFor(UIElement el)
    {
        // 빈 텍스트 상자는 되돌리기·다시 실행 양쪽에서 그 요소를 가리키는 액션을 모두 지운다(유령 요소 방지).
        static void Purge(Stack<IEditAction> stack, UIElement target)
        {
            var items = stack.ToArray();
            stack.Clear();
            for (int i = items.Length - 1; i >= 0; i--)
            {
                if (ReferenceEquals(items[i].Target, target)) continue;
                stack.Push(items[i]);
            }
        }
        Purge(_undo, el);
        Purge(_redo, el);
        Changed?.Invoke();
    }

    private void AddNumber(Point p)
    {
        double d = 24 + Thickness * 2;
        var g = new Grid { Width = d, Height = d, Cursor = Cursors.Arrow };
        g.Children.Add(new Ellipse { Fill = Brush, Stroke = Brushes.White, StrokeThickness = 1.5 });
        g.Children.Add(new TextBlock
        {
            Text = _numberCounter.ToString(),
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = d * 0.55,
            FontFamily = (FontFamily)Application.Current.FindResource("AppFont"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        SetNumberFill(g, Brush);
        Canvas.SetLeft(g, p.X - d / 2);
        Canvas.SetTop(g, p.Y - d / 2);
        _board.Children.Add(g);
        _numberCounter++;
        Push(new NumberAction(this, _board, g));
    }

    private void AddMosaic(Int32Rect r)
    {
        if (_source is null) return;
        int cell = (int)(6 + Thickness * 2);
        var img = new Image
        {
            Source = Mosaic(_source, r, cell),
            Width = r.Width,
            Height = r.Height,
            Stretch = Stretch.Fill,
            Tag = cell,
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(img, r.X);
        Canvas.SetTop(img, r.Y);
        _board.Children.Add(img);
        Push(new AddElementAction(_board, img));
    }

    private static BitmapSource Mosaic(BitmapSource src, Int32Rect r, int cell)
    {
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int stride = r.Width * 4;
        var px = new byte[stride * r.Height];
        conv.CopyPixels(r, px, stride, 0);

        for (int by = 0; by < r.Height; by += cell)
        {
            int bh = Math.Min(cell, r.Height - by);
            for (int bx = 0; bx < r.Width; bx += cell)
            {
                int bw = Math.Min(cell, r.Width - bx);
                long b = 0, g = 0, rr = 0; int n = bw * bh;
                for (int y = 0; y < bh; y++)
                {
                    int row = (by + y) * stride + bx * 4;
                    for (int x = 0; x < bw; x++)
                    {
                        int i = row + x * 4;
                        b += px[i]; g += px[i + 1]; rr += px[i + 2];
                    }
                }
                byte ab = (byte)(b / n), ag = (byte)(g / n), ar = (byte)(rr / n);
                for (int y = 0; y < bh; y++)
                {
                    int row = (by + y) * stride + bx * 4;
                    for (int x = 0; x < bw; x++)
                    {
                        int i = row + x * 4;
                        px[i] = ab; px[i + 1] = ag; px[i + 2] = ar; px[i + 3] = 255;
                    }
                }
            }
        }
        var bs = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgra32, null, px, stride);
        bs.Freeze();
        return bs;
    }

    private static Geometry ArrowGeometry(Point a, Point b, double thick)
    {
        var v = b - a;
        double len = v.Length;
        if (len < 1) return new LineGeometry(a, b);
        v.Normalize();
        double headLen = Math.Max(12, thick * 4);
        double headHalf = headLen * 0.55;
        var basePt = b - v * headLen;
        var n = new Vector(-v.Y, v.X);

        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        group.Children.Add(new LineGeometry(a, basePt));
        var fig = new PathFigure { StartPoint = b, IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(basePt + n * headHalf, true));
        fig.Segments.Add(new LineSegment(basePt - n * headHalf, true));
        var tri = new PathGeometry();
        tri.Figures.Add(fig);
        group.Children.Add(tri);
        return group;
    }

    // ─── 유틸 ─────────────────────────────────────────────────

    private Point Clamp(Point p)
    {
        if (_source is null) return p;
        return new Point(Math.Clamp(p.X, 0, _source.PixelWidth), Math.Clamp(p.Y, 0, _source.PixelHeight));
    }

    private static Rect RectOf(Point a, Point b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));

    private static Int32Rect ToInt(Rect r) => new((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len2 = ab.LengthSquared;
        if (len2 < 0.0001) return (p - a).Length;
        double t = Math.Clamp(((p - a) * ab) / len2, 0, 1);
        var proj = a + ab * t;
        return (p - proj).Length;
    }

    /// <summary>Native.Monitors.Clamp와 같은 계산. Editor가 Native를 참조하지 않게 여기 둔다.</summary>
    private static class Monitors0
    {
        public static Int32Rect Clamp(Int32Rect r, Int32Rect bounds)
        {
            int x1 = Math.Max(r.X, bounds.X), y1 = Math.Max(r.Y, bounds.Y);
            int x2 = Math.Min(r.X + r.Width, bounds.X + bounds.Width), y2 = Math.Min(r.Y + r.Height, bounds.Y + bounds.Height);
            if (x2 <= x1 || y2 <= y1) return Int32Rect.Empty;
            return new Int32Rect(x1, y1, x2 - x1, y2 - y1);
        }
    }

    // ─── 되돌리기 ─────────────────────────────────────────────

    private interface IEditAction
    {
        /// <summary>이 액션이 가리키는 요소(없으면 null). 요소가 통째로 사라질 때 스택 정리에 쓴다.</summary>
        UIElement? Target { get; }
        void Undo();
        void Redo();
    }

    private class AddElementAction : IEditAction
    {
        private readonly Canvas _board;
        public UIElement Element { get; }
        public UIElement? Target => Element;
        public AddElementAction(Canvas board, UIElement el) { _board = board; Element = el; }
        public virtual void Undo() => _board.Children.Remove(Element);
        public virtual void Redo() { if (!_board.Children.Contains(Element)) _board.Children.Add(Element); }
    }

    private sealed class NumberAction : AddElementAction
    {
        private readonly Annotator _a;
        public NumberAction(Annotator a, Canvas board, UIElement el) : base(board, el) => _a = a;
        public override void Undo() { base.Undo(); _a._numberCounter = Math.Max(1, _a._numberCounter - 1); }
        public override void Redo() { base.Redo(); _a._numberCounter++; }
    }

    private sealed class DeleteAction : IEditAction
    {
        private readonly Canvas _board;
        private readonly UIElement _el;
        private readonly int _index;
        public UIElement? Target => _el;
        public DeleteAction(Canvas board, UIElement el, int index) { _board = board; _el = el; _index = index; }
        public void Undo() { if (!_board.Children.Contains(_el)) _board.Children.Insert(Math.Min(_index, _board.Children.Count), _el); }
        public void Redo() => _board.Children.Remove(_el);
    }

    private sealed class StateAction : IEditAction
    {
        private readonly Annotator _a;
        private readonly UIElement _el;
        private readonly ElemState _before, _after;
        public UIElement? Target => _el;
        public StateAction(Annotator a, UIElement el, ElemState before, ElemState after) { _a = a; _el = el; _before = before; _after = after; }
        public void Undo() => _a.SetState(_el, _before);
        public void Redo() => _a.SetState(_el, _after);
    }

    private sealed class DelegateAction : IEditAction
    {
        private readonly Action _undo, _redo;
        public UIElement? Target { get; }
        public DelegateAction(UIElement? target, Action undo, Action redo) { Target = target; _undo = undo; _redo = redo; }
        public void Undo() => _undo();
        public void Redo() => _redo();
    }

    private sealed class CropAction : IEditAction
    {
        private readonly Annotator _a;
        private readonly Int32Rect _before, _after;
        public UIElement? Target => null;
        public CropAction(Annotator a, Int32Rect before, Int32Rect after) { _a = a; _before = before; _after = after; }
        public void Undo() => _a.ApplyCrop(_before);
        public void Redo() => _a.ApplyCrop(_after);
    }
}
