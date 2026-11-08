using System;
using System.Collections.Generic;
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
/// 내보내기는 Viewport를 VisualBrush로 그려 크롭 크기의 비트맵을 1:1로 만든다.
/// </summary>
public sealed class Annotator
{
    private readonly Canvas _board;
    private readonly Grid _viewport;
    private readonly Image _image;
    private readonly Stack<IEditAction> _undo = new();
    private readonly Stack<IEditAction> _redo = new();

    private BitmapSource? _source;
    private Int32Rect _crop;
    private int _numberCounter = 1;

    private Point _start;
    private Shape? _live;
    private Rectangle? _marquee;
    private bool _dragging;

    public Tool Tool { get; set; } = Tool.Rect;
    public Color Color { get; set; } = (Color)ColorConverter.ConvertFromString("#FF3B30");
    public double Thickness { get; set; } = 4;

    public Int32Rect Crop => _crop;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int ImageWidth => _source?.PixelWidth ?? 0;
    public int ImageHeight => _source?.PixelHeight ?? 0;

    public event Action? Changed;

    public Annotator(Canvas board, Grid viewport, Image image)
    {
        _board = board;
        _viewport = viewport;
        _image = image;
        _board.Background = Brushes.Transparent;
        _board.MouseLeftButtonDown += OnDown;
        _board.MouseMove += OnMove;
        _board.MouseLeftButtonUp += OnUp;
        _board.LostMouseCapture += (_, _) => { if (_dragging) FinishDrag(null); };
    }

    public void Load(BitmapSource source)
    {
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
        _board.RenderTransform = new TranslateTransform(-c.X, -c.Y);
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        var a = _undo.Pop();
        a.Undo();
        _redo.Push(a);
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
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

    /// <summary>현재 크롭 범위를 1:1 픽셀로 렌더링한다.</summary>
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

    // ─── 마우스 ────────────────────────────────────────────────

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (_source is null) return;
        if (e.OriginalSource is TextBox) return; // 기존 텍스트 편집
        CommitTextEditing();

        var p = Clamp(e.GetPosition(_board));
        _start = p;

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
                _live = new Path { Stroke = Brush, Fill = Brush, StrokeThickness = Thickness, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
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
        _dragging = true;
        _board.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = Clamp(e.GetPosition(_board));
        UpdateDrag(p);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        var p = Clamp(e.GetPosition(_board));
        UpdateDrag(p); // 이동 이벤트가 빠졌어도 마지막 좌표로 도형을 맞춘다
        _dragging = false; // ReleaseMouseCapture가 LostMouseCapture를 동기 호출하므로 그 전에 끈다
        _board.ReleaseMouseCapture();
        FinishDrag(p);
        e.Handled = true;
    }

    private void UpdateDrag(Point p)
    {
        var r = RectOf(_start, p);
        switch (_live)
        {
            case Rectangle rect:
                Canvas.SetLeft(rect, r.X); Canvas.SetTop(rect, r.Y);
                rect.Width = r.Width; rect.Height = r.Height;
                break;
            case Line line:
                line.X1 = _start.X; line.Y1 = _start.Y; line.X2 = p.X; line.Y2 = p.Y;
                break;
            case Path path:
                path.Data = ArrowGeometry(_start, p, Thickness);
                break;
        }
        if (_marquee is not null)
        {
            Canvas.SetLeft(_marquee, r.X); Canvas.SetTop(_marquee, r.Y);
            _marquee.Width = r.Width; _marquee.Height = r.Height;
        }
    }

    private void FinishDrag(Point? end)
    {
        _dragging = false;
        var p = end ?? _start;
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

    // ─── 도구 ─────────────────────────────────────────────────

    private void AddText(Point p)
    {
        var brush = Brush;
        var tb = new TextBox
        {
            FontSize = 12 + Thickness * 3,
            FontFamily = new FontFamily("Malgun Gothic"),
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
        tb.LostKeyboardFocus += (_, _) =>
        {
            tb.BorderThickness = new Thickness(0);
            if (string.IsNullOrWhiteSpace(tb.Text))
            {
                _board.Children.Remove(tb);
                RemoveActionFor(tb);
            }
        };
        Canvas.SetLeft(tb, p.X);
        Canvas.SetTop(tb, p.Y - tb.FontSize * 0.7);
        _board.Children.Add(tb);
        Push(new AddElementAction(_board, tb));
        tb.Loaded += (_, _) => { tb.Focus(); Keyboard.Focus(tb); };
        if (tb.IsLoaded) { tb.Focus(); Keyboard.Focus(tb); }
    }

    private void RemoveActionFor(UIElement el)
    {
        // 빈 텍스트 상자는 되돌리기 목록에서도 지운다.
        var items = _undo.ToArray();
        _undo.Clear();
        for (int i = items.Length - 1; i >= 0; i--)
        {
            if (items[i] is AddElementAction a && ReferenceEquals(a.Element, el)) continue;
            _undo.Push(items[i]);
        }
        Changed?.Invoke();
    }

    private void AddNumber(Point p)
    {
        double d = 24 + Thickness * 2;
        var g = new Grid { Width = d, Height = d };
        g.Children.Add(new Ellipse { Fill = Brush, Stroke = Brushes.White, StrokeThickness = 1.5 });
        g.Children.Add(new TextBlock
        {
            Text = _numberCounter.ToString(),
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = d * 0.55,
            FontFamily = new FontFamily("Segoe UI"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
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

    // ─── 되돌리기 ─────────────────────────────────────────────

    private interface IEditAction
    {
        void Undo();
        void Redo();
    }

    private class AddElementAction : IEditAction
    {
        private readonly Canvas _board;
        public UIElement Element { get; }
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

    private sealed class CropAction : IEditAction
    {
        private readonly Annotator _a;
        private readonly Int32Rect _before, _after;
        public CropAction(Annotator a, Int32Rect before, Int32Rect after) { _a = a; _before = before; _after = after; }
        public void Undo() => _a.ApplyCrop(_before);
        public void Redo() => _a.ApplyCrop(_after);
    }
}
