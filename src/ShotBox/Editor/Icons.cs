using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ShotBox.Editor;

/// <summary>
/// 툴바 아이콘. 20×20 좌표계의 선 그림(목업 build_ux_e_variants.py와 같은 모양)을 Path로 그린다.
/// 글꼴 글리프 대신 직접 그려서 배율·글꼴 유무와 무관하게 같은 모양이 나온다.
/// </summary>
internal static class Icons
{
    private sealed record Prim(Geometry Geo, bool Fill = false, double? Stroke = null);

    private static readonly Dictionary<string, Prim[]> Defs = new()
    {
        ["rect"] = new[] { new Prim(new RectangleGeometry(new Rect(3, 5, 14, 10), 2.5, 2.5)) },
        ["line"] = new[] { P("M4 16 L16 4") },
        ["arrow"] = new[] { P("M4 16 L15 5 M9 5 h6 v6") },
        ["text"] = new[] { P("M5 5 h10 M10 5 v10 M8 15 h4") },
        ["mosaic"] = new[]
        {
            new Prim(new RectangleGeometry(new Rect(2.5, 2.5, 15, 15), 1.5, 1.5)),
            P("M2.5 7.5h15M2.5 12.5h15M7.5 2.5v15M12.5 2.5v15", stroke: 1),
            new Prim(Geometry.Parse("M2.5 2.5h5v5h-5zM12.5 2.5h5v5h-5zM7.5 7.5h5v5h-5zM2.5 12.5h5v5h-5zM12.5 12.5h5v5h-5z"), Fill: true),
        },
        ["number"] = new[] { new Prim(new EllipseGeometry(new Point(10, 10), 7, 7)), P("M8.5 8 L10.5 6.5 V13.5") },
        ["crop"] = new[] { P("M6 2v12h12 M2 6h12v12") },
        ["save"] = new[] { P("M4 3h9l3 3v11H4z M7 3v5h6V3 M7 16v-5h6v5") },
        ["copy"] = new[] { new Prim(new RectangleGeometry(new Rect(7, 7, 10, 10), 1.5, 1.5)), P("M3 13V4a1 1 0 0 1 1-1h9") },
        ["gear"] = new[] { new Prim(new EllipseGeometry(new Point(10, 10), 2.5, 2.5)), P("M10 2.5v2.2M10 15.3v2.2M2.5 10h2.2M15.3 10h2.2M4.7 4.7l1.6 1.6M13.7 13.7l1.6 1.6M4.7 15.3l1.6-1.6M13.7 6.3l1.6-1.6") },
        ["left"] = new[] { P("M12 5 l-5 5 5 5") },
        ["right"] = new[] { P("M8 5 l5 5-5 5") },
        ["help"] = new[] { new Prim(new EllipseGeometry(new Point(10, 10), 7.5, 7.5)), P("M8 8a2 2 0 1 1 3 1.7c-.8.5-1 1-1 1.8 M10 14.5v.1") },
    };

    private static Prim P(string d, double? stroke = null) => new(Geometry.Parse(d), Stroke: stroke);

    private static readonly Brush DefaultBrush = Frozen(new SolidColorBrush(Color.FromRgb(240, 240, 242)));
    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    static Icons()
    {
        foreach (var prims in Defs.Values)
            foreach (var prim in prims)
                if (prim.Geo.CanFreeze) prim.Geo.Freeze();
    }

    /// <summary>같은 선 그림을 DrawingContext에 바로 그린다(커서 이미지용).</summary>
    public static void Draw(DrawingContext dc, string name, Color color, double strokeThickness)
    {
        var brush = new SolidColorBrush(color);
        foreach (var prim in Defs[name])
        {
            if (prim.Fill) { dc.DrawGeometry(brush, null, prim.Geo); continue; }
            // 얇게 지정된 선(모자이크 격자)은 같은 비율로 얇게
            double w = prim.Stroke is double s ? strokeThickness * s / 1.5 : strokeThickness;
            dc.DrawGeometry(null, new Pen(brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, prim.Geo);
        }
    }

    public static FrameworkElement Make(string name, double size = 20, double strokeThickness = 1.5, Brush? brush = null)
    {
        brush ??= DefaultBrush;
        var canvas = new Canvas { Width = 20, Height = 20 };
        foreach (var prim in Defs[name])
        {
            var path = new Path { Data = prim.Geo, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            if (prim.Fill) { path.Fill = brush; path.Opacity = 0.55; }
            else { path.Stroke = brush; path.StrokeThickness = prim.Stroke ?? strokeThickness; }
            canvas.Children.Add(path);
        }
        return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
    }
}
