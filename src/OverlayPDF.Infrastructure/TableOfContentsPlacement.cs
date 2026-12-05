namespace OverlayPDF;

/// <summary>Placement of the generated Markdown table of contents.</summary>
public enum TableOfContentsPlacement
{
    /// <summary>Before the first document block.</summary>
    Beginning,

    /// <summary>Immediately after the first top-level heading.</summary>
    AfterFirstHeading,

    /// <summary>Replace exactly one complete, empty top-level toc fence.</summary>
    Placeholder
}
