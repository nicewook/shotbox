using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ShotBox.Services;

namespace ShotBox.Editor;

/// <summary>
/// 캔버스 커서: 십자 + 오른쪽 위 도구 표시(2026-12-16 사용자 결정, 후보 D+E 조합).
/// 둥근사각형·선·화살표·번호는 지금 색·굵기와 다음 번호로 그리고, 나머지는 툴바 아이콘을 붙인다.
/// 창에 따로 그리지 않고 커서 이미지 하나로 합쳐, 표시가 커서보다 늦게 따라오지 않게 한다.
/// </summary>
internal static class ToolCursor
{
    private const int Size = 48;                       // DIP. 200%에서 96px
    private static readonly Point Hot = new(14, 34);   // 십자 중심 = 클릭 지점
    private static readonly Color Dark = Color.FromRgb(0x1F, 0x20, 0x23);

    private readonly record struct Key(Tool? Tool, Color Color, double Thickness, int Number, double Scale);
    private static readonly Dictionary<Key, Cursor> Cache = new();

    /// <summary>드래그 중에 쓰는 십자만 있는 커서.</summary>
    public static Cursor Plain(double scale) => Get(new Key(null, default, 0, 0, scale));

    public static Cursor For(Tool tool, Color color, double thickness, int number, double scale)
    {
        bool styled = tool is Tool.Rect or Tool.Line or Tool.Arrow or Tool.Number;
        return Get(new Key(tool, styled ? color : default, styled && tool != Tool.Number ? thickness : 0, tool == Tool.Number ? number : 0, scale));
    }

    private static Cursor Get(Key k)
    {
        if (Cache.TryGetValue(k, out var c)) return c;
        try
        {
            using var ms = new MemoryStream();
            WriteCur(Render(k), ms, k.Scale);
            ms.Position = 0;
            c = new Cursor(ms);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("tool cursor", ex);
            c = Cursors.Cross;
        }
        Cache[k] = c;
        return c;
    }

    private static BitmapSource Render(Key k)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(k.Scale, k.Scale));
            var cross = Geometry.Parse("M14 24v7M14 37v7M4 34h7M17 34h7");
            dc.DrawGeometry(null, RoundPen(Colors.White, 4), cross);
            dc.DrawGeometry(null, RoundPen(Colors.Black, 1.7), cross);
            if (k.Tool is Tool t) DrawTool(dc, t, k);
            dc.Pop();
        }
        int px = (int)Math.Round(Size * k.Scale);
        var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
    }

    private static void DrawTool(DrawingContext dc, Tool tool, Key k)
    {
        // 밝은 색은 어두운 외곽선, 나머지는 흰 외곽선: 어떤 화면 위에서도 모양이 보이게
        double lum = (0.2126 * k.Color.R + 0.7152 * k.Color.G + 0.0722 * k.Color.B) / 255;
        var halo = lum > 0.6 ? Dark : Colors.White;
        double w = k.Thickness;
        switch (tool)
        {
            case Tool.Rect:
                var r = new Rect(20, 2, 26, 20);
                r.Inflate(-w / 2, -w / 2); // 굵기가 바뀌어도 바깥 크기는 같게
                dc.DrawRoundedRectangle(null, RoundPen(halo, w + 3), r, 4, 4);
                dc.DrawRoundedRectangle(null, RoundPen(k.Color, w), r, 4, 4);
                break;
            case Tool.Line:
                dc.DrawLine(RoundPen(halo, w + 3), new Point(23, 20), new Point(42, 6));
                dc.DrawLine(RoundPen(k.Color, w), new Point(23, 20), new Point(42, 6));
                break;
            case Tool.Arrow:
                Point tail = new(23, 20), tip = new(44, 4);
                var v = tip - tail;
                v.Normalize();
                double len = 9 + w, half = len * 0.55;
                var b = tip - v * len;
                var n = new Vector(-v.Y, v.X) * half;
                var head = new StreamGeometry();
                using (var g = head.Open())
                {
                    g.BeginFigure(tip, true, true);
                    g.LineTo(b + n, true, true);
                    g.LineTo(b - n, true, true);
                }
                dc.DrawLine(RoundPen(halo, w + 3), tail, b);
                dc.DrawGeometry(new SolidColorBrush(halo), RoundPen(halo, 3), head);
                dc.DrawLine(RoundPen(k.Color, w), tail, b);
                dc.DrawGeometry(new SolidColorBrush(k.Color), null, head);
                break;
            case Tool.Number:
                var center = new Point(34, 12.5);
                dc.DrawEllipse(new SolidColorBrush(Dark), null, center, 12, 12);
                dc.DrawEllipse(Brushes.White, null, center, 11.2, 11.2);
                dc.DrawEllipse(new SolidColorBrush(k.Color), null, center, 9.7, 9.7);
                var text = k.Number.ToString(CultureInfo.InvariantCulture);
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface((FontFamily)Application.Current.FindResource("AppFont"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    text.Length switch { 1 => 14, 2 => 12, _ => 9 }, k.Color == Colors.White ? Brushes.Black : Brushes.White, k.Scale);
                dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
                break;
            default:
                string icon = tool switch { Tool.Text => "text", Tool.Mosaic => "mosaic", _ => "crop" };
                dc.PushTransform(new TranslateTransform(24, 3));
                Icons.Draw(dc, icon, Colors.White, 4);
                Icons.Draw(dc, icon, Colors.Black, 1.7);
                dc.Pop();
                break;
        }
    }

    private static Pen RoundPen(Color c, double w) => new(new SolidColorBrush(c), w)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
    };

    /// <summary>32비트 알파 .cur 한 장을 쓴다(ICONDIR + BITMAPINFOHEADER + BGRA 아래줄부터 + 빈 AND 마스크).</summary>
    private static void WriteCur(BitmapSource bmp, Stream s, double scale)
    {
        int n = bmp.PixelWidth, stride = n * 4, maskStride = (n + 31) / 32 * 4;
        var px = new byte[stride * n];
        bmp.CopyPixels(px, stride, 0);
        int bytes = 40 + px.Length + maskStride * n;

        using var w = new BinaryWriter(s, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write((short)0); w.Write((short)2); w.Write((short)1);
        byte dim = (byte)(n >= 256 ? 0 : n);
        w.Write(dim); w.Write(dim); w.Write((byte)0); w.Write((byte)0);
        w.Write((short)Math.Round(Hot.X * scale)); w.Write((short)Math.Round(Hot.Y * scale));
        w.Write(bytes); w.Write(22);
        w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(px.Length + maskStride * n); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = n - 1; y >= 0; y--) w.Write(px, y * stride, stride);
        w.Write(new byte[maskStride * n]);
    }
}
