using System.Text.RegularExpressions;

namespace OverlayPDF.Markdown;

/// <summary>
/// Handles markdown preprocessing, placeholder replacement, and special block transformations.
/// </summary>
public partial class MarkdownProcessor(MermaidRenderer mermaidRenderer)
{
    // Compiled regex patterns for better performance
    [GeneratedRegex(@"(?s)```signatures\s*(.*?)```", RegexOptions.Multiline)]
    private static partial Regex SignaturesBlockRegex();

    [GeneratedRegex(@"(?s)```timeline\s*(.*?)```", RegexOptions.Multiline)]
    private static partial Regex TimelineBlockRegex();

    [GeneratedRegex(@"(?s)```mermaid\s*(.*?)```", RegexOptions.Multiline)]
    private static partial Regex MermaidBlockRegex();

    [GeneratedRegex(@"(?m)^[ \t]*-{4,}[ \t]*(?:\n|$)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex HorizontalRuleRegex();

    /// <summary>
    /// Processes markdown content by replacing placeholders and transforming special blocks.
    /// </summary>
    public string ProcessMarkdown(string markdown, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(markdown)) return markdown;

        // Replace [Date] with current date in short date format
        var result = markdown.Replace("[Date]", DateTime.Now.ToString("d"));

        // Preserve Unicode scalars and original code/link contents; glyph selection belongs to the PDF font provider.

        // Normalize newlines to LF so regex matching is consistent across platforms
        result = result.Replace("\r\n", "\n").Replace("\r", "\n");

        // Convert fenced ```signatures blocks into HTML forms with AcroForm field placeholders
        result = SignaturesBlockRegex().Replace(result, match =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = match.Groups[1].Value;
            try
            {
                return SignatureBlockRenderer.ProcessSignatureBlock(content);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                return "<pre>Failed to render signature block</pre>";
            }
        });

        // Convert fenced ```timeline blocks into inline SVG HTML
        result = TimelineBlockRegex().Replace(result, match =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = match.Groups[1].Value;
            try
            {
                return TimelineRenderer.GenerateTimelineSvg(content);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                return "<pre>Failed to render timeline</pre>";
            }
        });

        // Convert fenced ```mermaid blocks into inline SVG via the Mermaid CLI
        result = MermaidBlockRegex().Replace(result, match =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = match.Groups[1].Value;
            try
            {
                return mermaidRenderer.RenderToSvg(content);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                return "<pre>Failed to render mermaid diagram</pre>";
            }
        });

        cancellationToken.ThrowIfCancellationRequested();

        // Treat Markdown horizontal rules (----) as explicit page breaks
        result = HorizontalRuleRegex().Replace(
            result,
            "<div style=\"page-break-after: always;\"></div>\n");

        // Restore platform newline if needed
        if (Environment.NewLine != "\n")
        {
            result = result.Replace("\n", Environment.NewLine);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
