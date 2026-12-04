using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Markdown;

[TestClass]
public sealed class MarkdownProcessorCancellationTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("# Document")]
    public void ProcessMarkdown_PreCancelled_RejectsEvenEmptyInput(string markdown)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            processor.ProcessMarkdown(markdown, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    [TestMethod]
    public void ProcessMarkdown_CancelDuringDiagramRendering_DoesNotReturnFallbackOrContinue()
    {
        using var cancellation = new CancellationTokenSource();
        var logger = new RecordingLogger<MermaidRenderer>(true, _ => cancellation.Cancel());
        var processor = new MarkdownProcessor(new MermaidRenderer(logger));
        const string markdown = """
            ```mermaid
            sequenceDiagram
            A->>B: first
            ```

            ```mermaid
            sequenceDiagram
            B->>A: second
            ```
            """;

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            processor.ProcessMarkdown(markdown, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.HasCount(1, logger.Entries);
    }
}
