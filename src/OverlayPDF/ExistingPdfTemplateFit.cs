namespace OverlayPDF;

/// <summary>Controls how stationery is fitted to the unchanged geometry of an existing PDF.</summary>
public enum ExistingPdfTemplateFit
{
    /// <summary>Require matching crop dimensions and page rotation.</summary>
    RequireMatchingPageGeometry,
    /// <summary>Scale the stationery proportionally and center it on the existing page.</summary>
    ScaleTemplateToFit
}
