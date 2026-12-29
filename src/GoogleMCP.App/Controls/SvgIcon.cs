using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Platform;

namespace GoogleMCP.App.Controls;

// Kontrol vektor ringan untuk merender ikon SVG Hugeicons embedded dari Assets/Icons/{IconName}.svg
public sealed class SvgIcon : Control
{
    private sealed class ParsedSvgIcon
    {
        public double ViewBoxX { get; init; }
        public double ViewBoxY { get; init; }
        public double ViewBoxWidth { get; init; } = 24.0;
        public double ViewBoxHeight { get; init; } = 24.0;
        public IReadOnlyList<Geometry> Geometries { get; init; } = [];
    }

    private static readonly ConcurrentDictionary<string, ParsedSvgIcon> IconCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static readonly StyledProperty<string> IconNameProperty =
        AvaloniaProperty.Register<SvgIcon, string>(nameof(IconName), defaultValue: "info");

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<SvgIcon>();

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<SvgIcon, double>(nameof(StrokeThickness), defaultValue: 1.65);

    public string IconName
    {
        get => GetValue(IconNameProperty);
        set => SetValue(IconNameProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    static SvgIcon()
    {
        AffectsRender<SvgIcon>(IconNameProperty, ForegroundProperty, StrokeThicknessProperty);
        WidthProperty.OverrideDefaultValue<SvgIcon>(15);
        HeightProperty.OverrideDefaultValue<SvgIcon>(15);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (string.IsNullOrWhiteSpace(IconName) || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var parsed = IconCache.GetOrAdd(IconName.Trim(), LoadIcon);
        if (parsed.Geometries.Count == 0)
        {
            return;
        }

        var vw = parsed.ViewBoxWidth > 0 ? parsed.ViewBoxWidth : 24.0;
        var vh = parsed.ViewBoxHeight > 0 ? parsed.ViewBoxHeight : 24.0;
        var scale = Math.Min(Bounds.Width / vw, Bounds.Height / vh);
        var offsetX = (Bounds.Width - vw * scale) / 2.0;
        var offsetY = (Bounds.Height - vh * scale) / 2.0;

        var matrix = Matrix.CreateTranslation(-parsed.ViewBoxX, -parsed.ViewBoxY)
                     * Matrix.CreateScale(scale, scale)
                     * Matrix.CreateTranslation(offsetX, offsetY);

        var brush = Foreground ?? Brushes.White;
        var pen = new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        using (context.PushTransform(matrix))
        {
            foreach (var geo in parsed.Geometries)
            {
                context.DrawGeometry(null, pen, geo);
            }
        }
    }

    private static ParsedSvgIcon LoadIcon(string iconName)
    {
        var list = new List<Geometry>();
        var uri = new Uri($"avares://GoogleMCP/Assets/Icons/{iconName}.svg");
        double vx = 0, vy = 0, vw = 24, vh = 24;

        try
        {
            if (!AssetLoader.Exists(uri))
            {
                return new ParsedSvgIcon();
            }

            using var stream = AssetLoader.Open(uri);
            var doc = XDocument.Load(stream);
            if (doc.Root is null) return new ParsedSvgIcon();

            var viewBox = doc.Root.Attribute("viewBox")?.Value;
            if (!string.IsNullOrWhiteSpace(viewBox))
            {
                var parts = viewBox.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 4)
                {
                    vx = ParseDouble(parts[0]);
                    vy = ParseDouble(parts[1]);
                    var w = ParseDouble(parts[2], 24);
                    var h = ParseDouble(parts[3], 24);
                    if (w > 0 && h > 0)
                    {
                        vw = w;
                        vh = h;
                    }
                }
            }

            foreach (var el in doc.Root.Descendants())
            {
                var local = el.Name.LocalName.ToLowerInvariant();
                var geo = BuildGeometry(el, local);
                if (geo is not null) list.Add(geo);
            }
        }
        catch
        {
            // Abaikan error parsing SVG agar UI tetap stabil
        }

        return new ParsedSvgIcon
        {
            ViewBoxX = vx,
            ViewBoxY = vy,
            ViewBoxWidth = vw,
            ViewBoxHeight = vh,
            Geometries = list
        };
    }

    private static Geometry? BuildGeometry(XElement el, string local)
    {
        try
        {
            switch (local)
            {
                case "path":
                {
                    var d = el.Attribute("d")?.Value;
                    if (!string.IsNullOrWhiteSpace(d) &&
                        !d.Replace(" ", "").Equals("M00h24v24H0z", StringComparison.OrdinalIgnoreCase))
                    {
                        return Geometry.Parse(d);
                    }
                    return null;
                }
                case "circle":
                {
                    var cx = ParseDouble(el.Attribute("cx")?.Value);
                    var cy = ParseDouble(el.Attribute("cy")?.Value);
                    var r = ParseDouble(el.Attribute("r")?.Value);
                    return r > 0 ? new EllipseGeometry(new Rect(cx - r, cy - r, r * 2, r * 2)) : null;
                }
                case "ellipse":
                {
                    var cx = ParseDouble(el.Attribute("cx")?.Value);
                    var cy = ParseDouble(el.Attribute("cy")?.Value);
                    var rx = ParseDouble(el.Attribute("rx")?.Value);
                    var ry = ParseDouble(el.Attribute("ry")?.Value);
                    return rx > 0 && ry > 0 ? new EllipseGeometry(new Rect(cx - rx, cy - ry, rx * 2, ry * 2)) : null;
                }
                case "line":
                    return new LineGeometry(
                        new Point(ParseDouble(el.Attribute("x1")?.Value), ParseDouble(el.Attribute("y1")?.Value)),
                        new Point(ParseDouble(el.Attribute("x2")?.Value), ParseDouble(el.Attribute("y2")?.Value)));
                case "rect":
                {
                    var x = ParseDouble(el.Attribute("x")?.Value);
                    var y = ParseDouble(el.Attribute("y")?.Value);
                    var w = ParseDouble(el.Attribute("width")?.Value);
                    var h = ParseDouble(el.Attribute("height")?.Value);
                    var rx = ParseDouble(el.Attribute("rx")?.Value);
                    var ry = ParseDouble(el.Attribute("ry")?.Value, rx);
                    return w > 0 && h > 0 ? new RectangleGeometry(new Rect(x, y, w, h), rx, ry) : null;
                }
                case "polyline":
                case "polygon":
                {
                    var pts = el.Attribute("points")?.Value;
                    if (string.IsNullOrWhiteSpace(pts)) return null;
                    var coords = pts.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                    if (coords.Length < 4) return null;
                    var path = $"M {coords[0]},{coords[1]}";
                    for (var i = 2; i + 1 < coords.Length; i += 2)
                    {
                        path += $" L {coords[i]},{coords[i + 1]}";
                    }
                    if (local == "polygon") path += " Z";
                    return Geometry.Parse(path);
                }
            }
        }
        catch { }

        return null;
    }

    private static double ParseDouble(string? raw, double fallback = 0.0)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var cleaned = raw.Trim().TrimEnd('p', 'x', '%');
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) ? val : fallback;
    }
}
