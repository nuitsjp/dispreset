using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DisPreset.View;

public sealed class LayoutPreview : FrameworkElement
{
    private const double Padding = 24;
    private static readonly DrawingBrush _grid = CreateGrid();
    private static readonly SolidColorBrush _primarySurface = CreateBrush(40, 89, 217);
    private static readonly SolidColorBrush _secondarySurface = CreateBrush(51, 71, 99);
    private static readonly SolidColorBrush _detailText = CreateBrush(222, 232, 255);
    private static readonly Typeface _regular = new("Segoe UI");
    private static readonly Typeface _semibold = new(
        new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private IReadOnlyList<DisplayInfo> _displays = Array.Empty<DisplayInfo>();

    internal void Show(IReadOnlyList<DisplayInfo> displays)
    {
        _displays = displays;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(Math.Min(availableSize.Width, 520), Math.Min(availableSize.Height, 240));

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 2 * Padding || ActualHeight <= 2 * Padding)
        {
            return;
        }

        drawingContext.DrawRectangle(_grid, null, new Rect(12, 12, ActualWidth - 24, ActualHeight - 24));

        var bounds = Rect.Empty;
        foreach (var display in _displays)
        {
            bounds.Union(new Rect(display.X, display.Y, display.Width, display.Height));
        }

        if (bounds.IsEmpty)
        {
            return;
        }

        var scale = Math.Min((ActualWidth - 2 * Padding) / bounds.Width,
            (ActualHeight - 2 * Padding) / bounds.Height);
        var offsetX = (ActualWidth - bounds.Width * scale) / 2;
        var offsetY = (ActualHeight - bounds.Height * scale) / 2;
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        foreach (var group in _displays.GroupBy(display => new Rect(display.X, display.Y, display.Width, display.Height)))
        {
            var source = group.Key;
            var scaledWidth = source.Width * scale;
            var scaledHeight = source.Height * scale;
            var width = Math.Max(2, scaledWidth - 4);
            var height = Math.Max(2, scaledHeight - 4);
            var rect = new Rect(
                offsetX + (source.X - bounds.X) * scale + (scaledWidth - width) / 2,
                offsetY + (source.Y - bounds.Y) * scale + (scaledHeight - height) / 2,
                width,
                height);
            var primary = group.Any(display => display.Primary);
            var corner = Math.Min(9, Math.Min(rect.Width, rect.Height) / 4);
            drawingContext.DrawRoundedRectangle(primary ? _primarySurface : _secondarySurface, null, rect, corner, corner);

            var numbers = string.Join(" | ", group.Select(display => display.Number).OrderBy(number => number));
            DrawLabel(drawingContext, rect, numbers, primary, source.Size, pixelsPerDip);
        }
    }

    private static void DrawLabel(DrawingContext context, Rect rect, string numbers, bool primary,
        Size resolution, double pixelsPerDip)
    {
        var availableWidth = rect.Width - 4;
        var fontSize = Math.Min(26, Math.Min(rect.Height * 0.58, availableWidth / (numbers.Length * 0.56)));
        if (fontSize < 8)
        {
            return;
        }

        var number = Format(numbers, _semibold, fontSize, Brushes.White, pixelsPerDip);
        if (number.Width > availableWidth)
        {
            return;
        }

        var dimensions = Format($"{resolution.Width} × {resolution.Height}", _regular, 11, _detailText, pixelsPerDip);
        var caption = primary ? Format("メイン", _semibold, 10, _detailText, pixelsPerDip) : null;
        var showDimensions = FitsDetailText(dimensions, rect, number.Height);
        var totalHeight = number.Height + (showDimensions ? dimensions.Height + 2 : 0);
        var showCaption = caption is not null && FitsDetailText(caption, rect, totalHeight);
        if (showCaption)
        {
            totalHeight += caption!.Height + 3;
        }

        var y = rect.Y + (rect.Height - totalHeight) / 2;
        DrawCenteredText(context, number, rect, y);
        y += number.Height;
        if (showDimensions)
        {
            DrawCenteredText(context, dimensions, rect, y + 2);
            y += dimensions.Height + 2;
        }
        if (showCaption)
        {
            DrawCenteredText(context, caption!, rect, y + 3);
        }
    }

    private static bool FitsDetailText(FormattedText text, Rect rect, double occupiedHeight) =>
        text.Width + 12 <= rect.Width && occupiedHeight + text.Height + 12 <= rect.Height;

    private static FormattedText Format(string value, Typeface typeface, double size, SolidColorBrush brush, double pixelsPerDip) =>
        new(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush, pixelsPerDip);

    private static void DrawCenteredText(DrawingContext context, FormattedText text, Rect rect, double y) =>
        context.DrawText(text, new Point(rect.X + (rect.Width - text.Width) / 2, y));

    private static DrawingBrush CreateGrid()
    {
        var dot = new GeometryDrawing(CreateBrush(203, 215, 232), null, new EllipseGeometry(new Point(8, 8), 0.8, 0.8));
        var grid = new DrawingBrush(dot)
        {
            Viewbox = new Rect(0, 0, 16, 16),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 16, 16),
            ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile
        };
        grid.Freeze();
        return grid;
    }

    private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
