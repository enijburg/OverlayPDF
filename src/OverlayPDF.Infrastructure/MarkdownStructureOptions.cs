namespace OverlayPDF;

/// <summary>Optional navigation content for generated Markdown PDFs.</summary>
public sealed record MarkdownStructureOptions
{
    /// <summary>Generate a linked table of contents from the document headings.</summary>
    public bool GenerateTableOfContents { get; set; }

    /// <summary>First heading level included in the table of contents.</summary>
    public int TocMinimumHeadingLevel { get; set; } = 1;

    /// <summary>Last heading level included in the table of contents.</summary>
    public int TocMaximumHeadingLevel { get; set; } = 3;

    /// <summary>Placement of the generated table of contents.</summary>
    public TableOfContentsPlacement TocPlacement { get; set; }

    /// <summary>Visible title of the table of contents, not a document heading.</summary>
    public string TocTitle { get; set; } = "Contents";

    /// <summary>Include the logical page number of each heading in the table of contents.</summary>
    public bool TocPageNumbers { get; set; }

    /// <summary>Start a new page after the generated table of contents.</summary>
    public bool TocPageBreakAfter { get; set; }

    /// <summary>Resolve explicit Markdown links with xref: destinations to numbered heading titles.</summary>
    public bool EnableCrossReferences { get; set; }

    internal void Validate()
    {
        if (TocMinimumHeadingLevel is < 1 or > 6 ||
            TocMaximumHeadingLevel is < 1 or > 6 ||
            TocMinimumHeadingLevel > TocMaximumHeadingLevel)
            throw new InvalidOperationException("Table of contents heading levels must form an ordered range between 1 and 6.");
        if (!Enum.IsDefined(TocPlacement))
            throw new InvalidOperationException("Unknown table of contents placement.");
        if (string.IsNullOrWhiteSpace(TocTitle))
            throw new InvalidOperationException("A table of contents title is required.");
    }
}
