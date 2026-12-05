namespace OverlayPDF;

/// <summary>Optional heading typography and spacing overrides.</summary>
public sealed record MarkdownHeadingStyle
{
    /// <summary>Font size in points.</summary>
    public float FontSizePoints { get; set; } = 11f;

    /// <summary>Text colour as a three- or six-digit hexadecimal CSS colour.</summary>
    public string Color { get; set; } = "#333";

    /// <summary>Space above the heading in CSS pixels.</summary>
    public float MarginTopPixels { get; set; }

    /// <summary>Space below the heading in CSS pixels.</summary>
    public float MarginBottomPixels { get; set; } = 6f;

    internal void Validate()
    {
        MarkdownLayoutOptions.ValidatePositive(FontSizePoints, nameof(FontSizePoints));
        MarkdownLayoutOptions.ValidateColor(Color, nameof(Color));
        MarkdownLayoutOptions.ValidateNonNegative(MarginTopPixels, nameof(MarginTopPixels));
        MarkdownLayoutOptions.ValidateNonNegative(MarginBottomPixels, nameof(MarginBottomPixels));
    }
}
