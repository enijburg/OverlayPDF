namespace OverlayPDF;

/// <summary>Layout and unsigned appearance of explicitly requested digital signature widgets.</summary>
public sealed record DigitalSignatureOptions
{
    /// <summary>Percentage of the available signatory table cell width reserved for the widget.</summary>
    public float WidthPercent { get; set; } = 98f;

    /// <summary>Requested widget height in PDF points.</summary>
    public float HeightPoints { get; set; } = 75f;

    /// <summary>Unsigned widget border width in PDF points; zero disables the border.</summary>
    public float BorderWidthPoints { get; set; } = 1f;

    /// <summary>Unsigned widget border colour as a hexadecimal RGB colour.</summary>
    public string BorderColor { get; set; } = "#777777";

    /// <summary>Optional unsigned widget background colour; null leaves stationery visible.</summary>
    public string? BackgroundColor { get; set; }

    internal void Validate()
    {
        MarkdownLayoutOptions.ValidatePositive(WidthPercent, nameof(WidthPercent));
        if (WidthPercent > 100)
            throw new InvalidOperationException("Digital signature width must not exceed 100 percent.");

        MarkdownLayoutOptions.ValidatePositive(HeightPoints, nameof(HeightPoints));
        MarkdownLayoutOptions.ValidateNonNegative(BorderWidthPoints, nameof(BorderWidthPoints));
        if (BorderWidthPoints >= HeightPoints / 2)
            throw new InvalidOperationException("Digital signature border must fit inside the requested widget height.");

        MarkdownLayoutOptions.ValidateColor(BorderColor, nameof(BorderColor));
        if (BackgroundColor is not null)
            MarkdownLayoutOptions.ValidateColor(BackgroundColor, nameof(BackgroundColor));
    }
}
