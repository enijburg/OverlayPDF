namespace OverlayPDF.Markdown;

internal readonly record struct MarkdownPreprocessingResult(
    string Text, bool HasSignatureBlocks, IReadOnlyList<string> DigitalSignatureFieldNames);
