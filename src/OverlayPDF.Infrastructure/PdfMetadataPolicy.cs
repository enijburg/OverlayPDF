namespace OverlayPDF;

/// <summary>Controls changes to the supported descriptive document metadata.</summary>
public enum PdfMetadataPolicy
{
    /// <summary>Update configured properties and retain unspecified metadata.</summary>
    Merge,

    /// <summary>Keep the original renderer and library metadata behavior without explicit changes.</summary>
    Preserve,

    /// <summary>Replace title, author, subject and keywords; retain other properties unless explicitly updated.</summary>
    Replace
}
