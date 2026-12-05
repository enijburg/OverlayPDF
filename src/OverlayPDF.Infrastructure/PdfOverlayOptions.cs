using OverlayPDF.Domain;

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

    /// <summary>When true, page numbers are printed at the bottom of pages, normally excluding the first.</summary>
    public bool AddPageNumbers { get; set; } = false;

    /// <summary>Controls the horizontal alignment of the page number (Left, Center, Right). Default is Center.</summary>
    public PageNumberAlignment PageNumberAlignment { get; set; } = PageNumberAlignment.Center;

    /// <summary>Layout for Markdown generation; existing PDFs retain their content and geometry.</summary>
    public MarkdownLayoutOptions MarkdownLayout { get; set; } = new();

    /// <summary>Optional document information and XMP metadata for the final PDF.</summary>
    public PdfMetadataOptions Metadata { get; set; } = new();

    /// <summary>Include the first page when page numbering is enabled.</summary>
    public bool NumberFirstPage { get; set; }

    /// <summary>Logical number of the first physical page.</summary>
    public int PageNumberStart { get; set; } = 1;

    /// <summary>Printable ASCII format with {page} and optional {total} tokens.</summary>
    public string PageNumberFormat { get; set; } = "{page}";

    /// <summary>Page number font size in PDF points.</summary>
    public float PageNumberFontSizePoints { get; set; } = 9f;

    /// <summary>Page number baseline measured from the visible bottom edge in points.</summary>
    public float PageNumberBottomOffsetPoints { get; set; } = Utilities.PdfPageRenderer.PageNumberY;

    /// <summary>Controls how stationery is fitted to the existing PDF page without changing its content geometry.</summary>
    public ExistingPdfTemplateFit ExistingPdfTemplateFit { get; set; } = ExistingPdfTemplateFit.RequireMatchingPageGeometry;

    /// <summary>Validates configured rendering settings before use.</summary>
    public void Validate() => _ = ValidateLayout();

    /// <summary>Validates rendering settings and content margins for standalone Markdown geometry.</summary>
    public void ValidateStandalone()
    {
        var margins = ValidateLayout();
        var geometry = MarkdownLayout.ResolveStandaloneGeometry();
        margins.ValidateForPage(geometry.Width, geometry.Height);
    }

    internal PageMargins ValidateLayout()
    {
        var margins = PageMargins.Create(FirstPageTopMarginPoints, FirstPageBottomMarginPoints,
            ContinuationTopMarginPoints, ContinuationBottomMarginPoints, LeftMarginPoints, RightMarginPoints);
        if (string.IsNullOrWhiteSpace(DefaultFontFamily))
            throw new InvalidOperationException("A default font family is required.");
        if (!Enum.IsDefined(PageNumberAlignment))
            throw new InvalidOperationException("Unknown page-number alignment.");
        if (!Enum.IsDefined(ExistingPdfTemplateFit))
            throw new InvalidOperationException("Unknown existing PDF template-fit policy.");

        MarkdownLayout.Validate();
        Metadata.Validate();
        MarkdownLayoutOptions.ValidatePositive(PageNumberFontSizePoints, nameof(PageNumberFontSizePoints));
        MarkdownLayoutOptions.ValidateNonNegative(PageNumberBottomOffsetPoints, nameof(PageNumberBottomOffsetPoints));
        if (PageNumberStart < 1)
            throw new InvalidOperationException("PageNumberStart must be positive.");
        if (string.IsNullOrEmpty(PageNumberFormat))
            throw new InvalidOperationException("PageNumberFormat must not be empty.");
        var literalFormat = PageNumberFormat.Replace("{page}", string.Empty, StringComparison.Ordinal)
            .Replace("{total}", string.Empty, StringComparison.Ordinal);
        if (PageNumberFormat.Length > 128 || !PageNumberFormat.Contains("{page}", StringComparison.Ordinal) ||
            literalFormat.Any(character => character is < ' ' or > '~' or '{' or '}'))
            throw new InvalidOperationException("PageNumberFormat must contain {page}, optional {total}, and printable ASCII text.");

        return margins;
    }

    internal PageMargins ValidateForPage(float width, float height)
    {
        var margins = ValidateLayout();
        margins.ValidateForPage(width, height);
        return margins;
    }
}
