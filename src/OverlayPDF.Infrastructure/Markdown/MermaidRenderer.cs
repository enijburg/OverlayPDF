using Microsoft.Extensions.Logging;

namespace OverlayPDF.Markdown;

/// <summary>
/// Renders Mermaid diagram definitions to inline SVG using native renderers.
/// Flowcharts retain their original renderer; supported sequence, state, class, ER and Gantt subsets use extended native renderers.
/// Unsupported diagram types or syntax are returned as preformatted HTML fallbacks.
/// </summary>
public partial class MermaidRenderer(ILogger<MermaidRenderer> logger)
{
    /// <summary>
    /// Converts a Mermaid diagram definition to an inline SVG string.
    /// </summary>
    /// <param name="mermaidDefinition">The raw Mermaid markup (without the fenced code block delimiters).</param>
    /// <returns>An SVG element that can be embedded in HTML, or a <c>&lt;pre&gt;</c> fallback on failure.</returns>
    public string RenderToSvg(string mermaidDefinition) =>
        RenderToSvg(mermaidDefinition, new(), CancellationToken.None);

    internal string RenderToSvg(string mermaidDefinition, MermaidDiagramOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(mermaidDefinition))
            return string.Empty;

        if (FlowchartRenderer.CanRender(mermaidDefinition))
        {
            try
            {
                var svg = FlowchartRenderer.RenderToSvg(mermaidDefinition);
                cancellationToken.ThrowIfCancellationRequested();
                return svg;
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                LogNativeFlowchartFailed(ex);
                cancellationToken.ThrowIfCancellationRequested();
                return FallbackHtml(mermaidDefinition);
            }
        }

        var kind = MermaidSource.Detect(mermaidDefinition, cancellationToken);
        if (kind == MermaidKind.Unsupported)
        {
            LogUnsupportedDiagram();
            cancellationToken.ThrowIfCancellationRequested();
            return FallbackHtml(mermaidDefinition);
        }

        options.Validate();
        try
        {
            var lines = MermaidSource.Read(mermaidDefinition, cancellationToken);
            var svg = kind switch
            {
                MermaidKind.Sequence => MermaidSequenceRenderer.Render(lines, options, cancellationToken),
                MermaidKind.Gantt => MermaidGanttRenderer.Render(lines, options, cancellationToken),
                _ => MermaidRelationshipRenderer.Render(kind, lines, options, cancellationToken)
            };
            cancellationToken.ThrowIfCancellationRequested();
            return svg;
        }
        catch (InvalidDataException ex)
        {
            LogInvalidDiagram(kind, ex.Message);
            cancellationToken.ThrowIfCancellationRequested();
            return FallbackHtml(mermaidDefinition);
        }
    }

    private static string FallbackHtml(string mermaidDefinition) =>
        $"<pre>{System.Security.SecurityElement.Escape(mermaidDefinition)}</pre>";

    [LoggerMessage(LogLevel.Warning, "Native flowchart rendering failed")]
    partial void LogNativeFlowchartFailed(Exception exception);

    [LoggerMessage(LogLevel.Warning, "Unsupported Mermaid diagram type; native support is limited to flowchart, sequence, state, class, ER and Gantt subsets")]
    partial void LogUnsupportedDiagram();

    [LoggerMessage(LogLevel.Warning, "Native Mermaid {DiagramKind} diagram cannot be rendered: {Reason}")]
    partial void LogInvalidDiagram(MermaidKind diagramKind, string reason);
}
