namespace OverlayPDF;

/// <summary>Paper size for Markdown rendered without stationery.</summary>
public enum MarkdownPageFormat
{
    /// <summary>ISO A4, the legacy default.</summary>
    A4,
    /// <summary>ISO A3.</summary>
    A3,
    /// <summary>US Letter.</summary>
    Letter,
    /// <summary>US Legal.</summary>
    Legal,
    /// <summary>Explicit width and height in PDF points.</summary>
    Custom
}
