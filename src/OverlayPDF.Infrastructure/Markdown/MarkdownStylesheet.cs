namespace OverlayPDF.Markdown;

internal static class MarkdownStylesheet
{
    internal static string? ResolvePath(PdfOverlayOptions options)
    {
        if (options.MarkdownLayout.StylesheetPath is not { } stylesheet)
            return null;
        var directory = string.IsNullOrEmpty(options.TemplateDirectory)
            ? AppContext.BaseDirectory
            : options.TemplateDirectory;
        return Path.GetFullPath(stylesheet, Path.GetFullPath(directory));
    }

    internal static string Read(string path, CancellationToken cancellationToken)
    {
        var css = MarkdownSourceReader.Read(path, cancellationToken);
        if (css.Contains("</style", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A custom stylesheet must contain CSS, not HTML style elements.");
        return css;
    }
}
