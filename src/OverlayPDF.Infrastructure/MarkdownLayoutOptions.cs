using OverlayPDF.Domain;

namespace OverlayPDF;

/// <summary>Per-template Markdown layout. Defaults reproduce the original CSS.</summary>
public sealed record MarkdownLayoutOptions
{
    /// <summary>Standalone paper format; stationery always determines branded page dimensions.</summary>
    public MarkdownPageFormat PageFormat { get; set; } = MarkdownPageFormat.A4;

    /// <summary>Use landscape orientation for standalone Markdown.</summary>
    public bool Landscape { get; set; }

    /// <summary>Custom paper width in points, required for Custom.</summary>
    public float? CustomWidthPoints { get; set; }

    /// <summary>Custom paper height in points, required for Custom.</summary>
    public float? CustomHeightPoints { get; set; }

    /// <summary>Body text size in points.</summary>
    public float BodyFontSizePoints { get; set; } = 11f;

    /// <summary>Unitless body line height.</summary>
    public float BodyLineHeight { get; set; } = 1.45f;

    /// <summary>Body text colour.</summary>
    public string BodyColor { get; set; } = "#222";

    /// <summary>Level-one heading style.</summary>
    public MarkdownHeadingStyle Heading1 { get; set; } = new() { FontSizePoints = 22f, MarginBottomPixels = 12f };

    /// <summary>Level-two heading style.</summary>
    public MarkdownHeadingStyle Heading2 { get; set; } = new() { FontSizePoints = 16f, Color = "#444", MarginTopPixels = 24f, MarginBottomPixels = 10f };

    /// <summary>Level-three heading style.</summary>
    public MarkdownHeadingStyle Heading3 { get; set; } = new() { FontSizePoints = 13f, Color = "#555", MarginTopPixels = 18f };

    /// <summary>Optional level-four heading style; omitted preserves renderer defaults.</summary>
    public MarkdownHeadingStyle? Heading4 { get; set; }

    /// <summary>Optional level-five heading style.</summary>
    public MarkdownHeadingStyle? Heading5 { get; set; }

    /// <summary>Optional level-six heading style.</summary>
    public MarkdownHeadingStyle? Heading6 { get; set; }

    /// <summary>Number top-level Markdown headings without changing their link destinations.</summary>
    public bool NumberHeadings { get; set; }

    /// <summary>Table font size in points.</summary>
    public float TableFontSizePoints { get; set; } = 10.5f;

    /// <summary>Table cell padding in CSS pixels.</summary>
    public float TableCellPaddingPixels { get; set; } = 8f;

    /// <summary>Optional solid header background; omitted preserves translucent legacy styling.</summary>
    public string? TableHeaderColor { get; set; }

    /// <summary>Header bottom border colour.</summary>
    public string TableHeaderBorderColor { get; set; } = "#cccccc";

    /// <summary>Header bottom border width in CSS pixels.</summary>
    public float TableHeaderBorderWidthPixels { get; set; } = 2f;

    /// <summary>Cell bottom border colour.</summary>
    public string TableCellBorderColor { get; set; } = "#dddddd";

    /// <summary>Cell bottom border width in CSS pixels.</summary>
    public float TableCellBorderWidthPixels { get; set; } = 1f;

    /// <summary>Assign the existing even-row CSS class to alternate Markdown table body rows.</summary>
    public bool StripeTableRows { get; set; }

    /// <summary>Optional solid even-row background.</summary>
    public string? TableEvenRowColor { get; set; }

    /// <summary>CSS font family list for code.</summary>
    public string CodeFontFamily { get; set; } = "Consolas, \"Courier New\", monospace";

    /// <summary>Code font size in points.</summary>
    public float CodeFontSizePoints { get; set; } = 9f;

    /// <summary>Optional solid code background.</summary>
    public string? CodeBackgroundColor { get; set; }

    /// <summary>Code block border colour.</summary>
    public string CodeBorderColor { get; set; } = "#e0e0e0";

    /// <summary>Code block border width in CSS pixels.</summary>
    public float CodeBorderWidthPixels { get; set; } = 1f;

    /// <summary>Optional linked table of contents and cross-references.</summary>
    public MarkdownStructureOptions Structure { get; set; } = new();

    /// <summary>Widget appearance for explicitly requested digital signature fields.</summary>
    public DigitalSignatureOptions DigitalSignatures { get; set; } = new();

    /// <summary>Appearance of extended native Mermaid diagrams; legacy flowcharts are unchanged.</summary>
    public MermaidDiagramOptions Mermaid { get; set; } = new();

    /// <summary>Optional trusted stylesheet path; relative to the template directory or executable directory.</summary>
    public string? StylesheetPath { get; set; }

    internal PageGeometry ResolveStandaloneGeometry()
    {
        if (PageFormat != MarkdownPageFormat.Custom && (CustomWidthPoints.HasValue || CustomHeightPoints.HasValue))
            throw new InvalidOperationException("Custom dimensions require MarkdownLayout:PageFormat=Custom.");

        (float width, float height) = PageFormat switch
        {
            MarkdownPageFormat.A4 => (595f, 842f),
            MarkdownPageFormat.A3 => (842f, 1191f),
            MarkdownPageFormat.Letter => (612f, 792f),
            MarkdownPageFormat.Legal => (612f, 1008f),
            MarkdownPageFormat.Custom => (CustomWidthPoints ?? 0f, CustomHeightPoints ?? 0f),
            _ => throw new InvalidOperationException("Unknown Markdown paper format.")
        };
        ValidatePositive(width, nameof(CustomWidthPoints));
        ValidatePositive(height, nameof(CustomHeightPoints));
        var shorter = Math.Min(width, height);
        var longer = Math.Max(width, height);
        return Landscape
            ? PageGeometry.Create(0, 0, longer, shorter, 0)
            : PageGeometry.Create(0, 0, shorter, longer, 0);
    }

    internal void Validate()
    {
        _ = ResolveStandaloneGeometry();
        Structure.Validate();
        DigitalSignatures.Validate();
        Mermaid.Validate();
        ValidatePositive(BodyFontSizePoints, nameof(BodyFontSizePoints));
        ValidatePositive(BodyLineHeight, nameof(BodyLineHeight));
        ValidateColor(BodyColor, nameof(BodyColor));
        Heading1.Validate();
        Heading2.Validate();
        Heading3.Validate();
        Heading4?.Validate();
        Heading5?.Validate();
        Heading6?.Validate();
        ValidatePositive(TableFontSizePoints, nameof(TableFontSizePoints));
        ValidateNonNegative(TableCellPaddingPixels, nameof(TableCellPaddingPixels));
        ValidateOptionalColor(TableHeaderColor, nameof(TableHeaderColor));
        ValidateColor(TableHeaderBorderColor, nameof(TableHeaderBorderColor));
        ValidateNonNegative(TableHeaderBorderWidthPixels, nameof(TableHeaderBorderWidthPixels));
        ValidateColor(TableCellBorderColor, nameof(TableCellBorderColor));
        ValidateNonNegative(TableCellBorderWidthPixels, nameof(TableCellBorderWidthPixels));
        ValidateOptionalColor(TableEvenRowColor, nameof(TableEvenRowColor));
        if (string.IsNullOrWhiteSpace(CodeFontFamily))
            throw new InvalidOperationException("A code font family is required.");
        ValidatePositive(CodeFontSizePoints, nameof(CodeFontSizePoints));
        ValidateOptionalColor(CodeBackgroundColor, nameof(CodeBackgroundColor));
        ValidateColor(CodeBorderColor, nameof(CodeBorderColor));
        ValidateNonNegative(CodeBorderWidthPixels, nameof(CodeBorderWidthPixels));
        if (StylesheetPath is not null && string.IsNullOrWhiteSpace(StylesheetPath))
            throw new InvalidOperationException("StylesheetPath must be omitted or a non-empty local path.");
    }

    internal static void ValidatePositive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0)
            throw new InvalidOperationException($"{name} must be finite and positive.");
    }

    internal static void ValidateNonNegative(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0)
            throw new InvalidOperationException($"{name} must be finite and non-negative.");
    }

    internal static void ValidateColor(string? value, string name)
    {
        if (value is null || value.Length is not (4 or 7) || value[0] != '#' || !value.Skip(1).All(Uri.IsHexDigit))
            throw new InvalidOperationException($"{name} must be a three- or six-digit hexadecimal CSS colour.");
    }

    private static void ValidateOptionalColor(string? value, string name)
    {
        if (value is not null)
            ValidateColor(value, name);
    }
}
