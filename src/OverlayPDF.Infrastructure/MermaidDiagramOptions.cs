namespace OverlayPDF;

/// <summary>Appearance and maximum SVG dimensions for the extended native Mermaid renderers.</summary>
public sealed record MermaidDiagramOptions
{
    /// <summary>Maximum rendered width in CSS pixels. Diagrams retain their aspect ratio.</summary>
    public int MaximumWidthPixels { get; set; } = 960;

    /// <summary>Maximum rendered height in CSS pixels.</summary>
    public int MaximumHeightPixels { get; set; } = 1100;

    /// <summary>Unscaled diagram label font size in CSS pixels.</summary>
    public int FontSizePixels { get; set; } = 13;

    /// <summary>Fill colour of participants, states, classes, entities and notes.</summary>
    public string NodeFillColor { get; set; } = "#eef3f8";

    /// <summary>Colour of borders, lifelines and relationships.</summary>
    public string StrokeColor { get; set; } = "#425466";

    /// <summary>Colour of text labels.</summary>
    public string TextColor { get; set; } = "#223344";

    /// <summary>Accent colour of task bars and filled markers.</summary>
    public string AccentColor { get; set; } = "#3478ba";

    /// <summary>Optional SVG background colour; null leaves the background transparent.</summary>
    public string? BackgroundColor { get; set; }

    internal void Validate()
    {
        if (MaximumWidthPixels is < 100 or > 4000 || MaximumHeightPixels is < 100 or > 4000)
            throw new InvalidOperationException("Mermaid maximum dimensions must be between 100 and 4000 pixels.");
        if (FontSizePixels is < 8 or > 24)
            throw new InvalidOperationException("Mermaid font size must be between 8 and 24 pixels.");

        MarkdownLayoutOptions.ValidateColor(NodeFillColor, nameof(NodeFillColor));
        MarkdownLayoutOptions.ValidateColor(StrokeColor, nameof(StrokeColor));
        MarkdownLayoutOptions.ValidateColor(TextColor, nameof(TextColor));
        MarkdownLayoutOptions.ValidateColor(AccentColor, nameof(AccentColor));
        if (BackgroundColor is not null)
            MarkdownLayoutOptions.ValidateColor(BackgroundColor, nameof(BackgroundColor));
    }
}
