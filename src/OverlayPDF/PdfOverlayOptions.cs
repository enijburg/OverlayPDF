namespace OverlayPDF;

/// <summary>Configuration for stationery templates, document margins, fonts and page numbers.</summary>
public record PdfOverlayOptions
{
    /// <summary>Directory containing the configured stationery templates.</summary>
    public required string TemplateDirectory { get; set; }
    /// <summary>PDF template for the first page.</summary>
    public required string FirstPageTemplate { get; set; }
    /// <summary>PDF template for subsequent pages.</summary>
    public required string ContinuationPageTemplate { get; set; }

    /// <summary>Top margin (in points) to apply to first page so content is pushed down below headers.</summary>
    public float FirstPageTopMarginPoints { get; set; } = 0f;

    /// <summary>Bottom margin (in points) to reserve on first page so content does not touch footer.</summary>
    public float FirstPageBottomMarginPoints { get; set; } = 0f;

    /// <summary>Top margin (in points) to apply to continuation pages so content is pushed down below headers.</summary>
    public float ContinuationTopMarginPoints { get; set; } = 72f;

    /// <summary>Bottom margin (in points) to reserve on continuation pages so content does not touch footer.</summary>
    public float ContinuationBottomMarginPoints { get; set; } = 36f;

    /// <summary>Left margin (in points) to apply to all pages so content has space from the left edge.</summary>
    public float LeftMarginPoints { get; set; } = 60f;

    /// <summary>Right margin (in points) to apply to all pages so content has space from the right edge.</summary>
    public float RightMarginPoints { get; set; } = 60f;

    /// <summary>Optional directory with font files (TTF/OTF). If provided, these will be registered for pdfHTML.</summary>
    public string? FontsDirectory { get; set; }

    /// <summary>Default CSS font-family to use when rendering HTML (e.g. "Poppins, sans-serif").</summary>
    public required string DefaultFontFamily { get; set; }

    /// <summary>When true, a page number is printed at the bottom of every page except the first.</summary>
    public bool AddPageNumbers { get; set; } = false;

    /// <summary>Controls the horizontal alignment of the page number (Left, Center, Right). Default is Center.</summary>
    public PageNumberAlignment PageNumberAlignment { get; set; } = PageNumberAlignment.Center;

    /// <summary>Controls how stationery is fitted to the existing PDF page without changing its content geometry.</summary>
    public ExistingPdfTemplateFit ExistingPdfTemplateFit { get; set; } = ExistingPdfTemplateFit.RequireMatchingPageGeometry;

    internal void Validate()
    {
        float[] margins = [FirstPageTopMarginPoints, FirstPageBottomMarginPoints, ContinuationTopMarginPoints,
            ContinuationBottomMarginPoints, LeftMarginPoints, RightMarginPoints];
        if (margins.Any(margin => !float.IsFinite(margin) || margin < 0))
            throw new InvalidOperationException("Page margins must be finite and non-negative.");
        if (string.IsNullOrWhiteSpace(DefaultFontFamily))
            throw new InvalidOperationException("A default font family is required.");
        if (!Enum.IsDefined(PageNumberAlignment))
            throw new InvalidOperationException("Unknown page-number alignment.");
        if (!Enum.IsDefined(ExistingPdfTemplateFit))
            throw new InvalidOperationException("Unknown existing PDF template-fit policy.");
    }

    internal void ValidateForPage(float width, float height)
    {
        Validate();
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0 || height <= 0 ||
            LeftMarginPoints + RightMarginPoints >= width ||
            FirstPageTopMarginPoints + FirstPageBottomMarginPoints >= height ||
            ContinuationTopMarginPoints + ContinuationBottomMarginPoints >= height)
            throw new InvalidOperationException("Page margins leave no usable content area.");
    }
}
