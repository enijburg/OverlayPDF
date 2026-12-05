using System.Globalization;
using System.Text;

namespace OverlayPDF.Markdown;

internal enum MermaidArrow
{
    None,
    Open,
    FilledTriangle,
    HollowTriangle,
    FilledDiamond,
    HollowDiamond
}

internal readonly record struct MermaidPoint(double X, double Y);

/// <summary>Small SVG drawing surface with invariant geometry and escaped text.</summary>
internal sealed class MermaidSvg
{
    private readonly StringBuilder _svg = new();
    private readonly MermaidDiagramOptions _options;

    internal MermaidSvg(double width, double height, MermaidDiagramOptions options)
    {
        _options = options;
        var scale = Math.Min(1, Math.Min(options.MaximumWidthPixels / width, options.MaximumHeightPixels / height));
        if (options.FontSizePixels * scale < 6)
            throw new InvalidDataException("The diagram does not fit the configured dimensions at the minimum six-pixel label size. Split it or increase its dimensions.");
        Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width * scale:0.##}\" height=\"{height * scale:0.##}\" viewBox=\"0 0 {width:0.##} {height:0.##}\">");
        if (options.BackgroundColor is { } background)
            Rect(0, 0, width, height, background, "none");
    }

    internal int Font => _options.FontSizePixels;
    internal double LineHeight => Font + 5;
    internal string Fill => _options.NodeFillColor;
    internal string Stroke => _options.StrokeColor;
    internal string Accent => _options.AccentColor;
    internal string LabelBackground => _options.BackgroundColor ?? "#ffffff";

    internal static string[] Wrap(string text, int columns = 32)
    {
        List<string> lines = [];
        while (text.Length > columns)
        {
            var end = text.LastIndexOf(' ', columns);
            if (end <= 0)
            {
                end = columns;
                if (char.IsHighSurrogate(text[end - 1]))
                    end--;
            }

            lines.Add(text[..end].TrimEnd());
            text = text[end..].TrimStart();
        }
        if (text.Length > 0)
            lines.Add(text);
        return [.. lines];
    }

    // Conservative text measurement; complex-script glyph coverage still depends on the PDF font.
    internal static double TextWidth(IEnumerable<string> lines, int font) =>
        lines.Select(line => line.Length * font * 0.9).DefaultIfEmpty().Max();

    internal void Rect(double x, double y, double width, double height, string fill, string stroke, double radius = 0) =>
        Append($"<rect x=\"{x:0.##}\" y=\"{y:0.##}\" width=\"{width:0.##}\" height=\"{height:0.##}\" rx=\"{radius:0.##}\" fill=\"{fill}\" stroke=\"{stroke}\" stroke-width=\"1.5\" />");

    internal void Circle(double x, double y, double radius, string fill) =>
        Append($"<circle cx=\"{x:0.##}\" cy=\"{y:0.##}\" r=\"{radius:0.##}\" fill=\"{fill}\" stroke=\"{Stroke}\" stroke-width=\"1.5\" />");

    internal void Line(MermaidPoint from, MermaidPoint to, bool dashed = false) =>
        Polyline([from, to], dashed);

    internal void Polyline(IReadOnlyList<MermaidPoint> points, bool dashed = false)
    {
        var dash = dashed ? " stroke-dasharray=\"5 4\"" : string.Empty;
        Append($"<polyline points=\"{Points(points)}\" fill=\"none\" stroke=\"{Stroke}\" stroke-width=\"1.5\"{dash} />");
    }

    internal void Polygon(IReadOnlyList<MermaidPoint> points, string fill) =>
        Append($"<polygon points=\"{Points(points)}\" fill=\"{fill}\" stroke=\"{Stroke}\" stroke-width=\"1.5\" />");

    internal void Text(double x, double y, string value, string anchor = "start", bool bold = false)
    {
        var weight = bold ? " font-weight=\"bold\"" : string.Empty;
        var text = System.Security.SecurityElement.Escape(value)?.Replace("\\", "&#92;", StringComparison.Ordinal);
        Append($"<text x=\"{x:0.##}\" y=\"{y:0.##}\" text-anchor=\"{anchor}\" font-family=\"sans-serif\" font-size=\"{Font}\" fill=\"{_options.TextColor}\"{weight}>{text}</text>");
    }

    internal void TextBlock(double x, double baseline, IReadOnlyList<string> lines, string anchor = "start", bool bold = false)
    {
        for (var index = 0; index < lines.Count; index++)
            Text(x, baseline + index * LineHeight, lines[index], anchor, bold);
    }

    internal void Arrow(MermaidPoint tip, MermaidPoint outside, MermaidArrow arrow)
    {
        if (arrow == MermaidArrow.None)
            return;

        var dx = outside.X - tip.X;
        var dy = outside.Y - tip.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= 0)
            throw new InvalidDataException("A diagram relationship has no marker direction.");

        dx /= length;
        dy /= length;
        MermaidPoint At(double distance, double side) => new(tip.X + dx * distance - dy * side,
            tip.Y + dy * distance + dx * side);

        var left = At(11, 5);
        var right = At(11, -5);
        switch (arrow)
        {
            case MermaidArrow.Open:
                Polyline([left, tip, right]);
                break;
            case MermaidArrow.FilledTriangle:
            case MermaidArrow.HollowTriangle:
                Polygon([tip, left, right], arrow == MermaidArrow.FilledTriangle ? Stroke : LabelBackground);
                break;
            case MermaidArrow.FilledDiamond:
            case MermaidArrow.HollowDiamond:
                Polygon([tip, At(9, 5), At(18, 0), At(9, -5)],
                    arrow == MermaidArrow.FilledDiamond ? Stroke : LabelBackground);
                break;
        }
    }

    internal string Complete()
    {
        _svg.Append("</svg>");
        return _svg.ToString();
    }

    private static string Points(IEnumerable<MermaidPoint> points) =>
        string.Join(" ", points.Select(point => FormattableString.Invariant($"{point.X:0.##},{point.Y:0.##}")));

    private void Append(FormattableString line) => _svg.AppendLine(line.ToString(CultureInfo.InvariantCulture));
}
