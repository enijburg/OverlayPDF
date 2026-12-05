namespace OverlayPDF.Markdown;

internal sealed record RenderedMarkdownContent(
    IReadOnlyList<(int Level, string Text, string Id)> Headings,
    IReadOnlyList<string> DigitalSignatureFieldNames);
