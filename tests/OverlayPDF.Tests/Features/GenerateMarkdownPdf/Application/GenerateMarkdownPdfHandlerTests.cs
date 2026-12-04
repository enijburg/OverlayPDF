using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Domain;
using OverlayPDF.Tests.Shared.Application;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Application;

[TestClass]
public sealed class GenerateMarkdownPdfHandlerTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateMarkdown_OptionalStationery_SelectsCorrectPort(bool withStationery)
    {
        using var cancellation = new CancellationTokenSource();
        var renderer = new RecordingRenderer();
        var input = DocumentInput.Create("source.md");
        var output = PdfOutput.Create("result.pdf");
        var templates = withStationery ? CreateTemplates() : null;

        new GenerateMarkdownPdfHandler(renderer).Execute(new(input, output, templates), cancellation.Token);

        Assert.AreEqual(withStationery ? "markdown-with-stationery" : "markdown-standalone", renderer.Operation);
        Assert.AreEqual(input.Path, renderer.Source);
        Assert.AreEqual(output, renderer.Output);
        Assert.AreEqual(templates, renderer.Stationery);
        Assert.AreEqual(cancellation.Token, renderer.Token);
    }

    [TestMethod]
    public void GenerateMarkdown_PdfInput_IsRejectedBeforeRendering()
    {
        var renderer = new RecordingRenderer();
        var command = new GenerateMarkdownPdfCommand(DocumentInput.Create("source.pdf"), PdfOutput.Create("result.pdf"));

        Assert.ThrowsExactly<ArgumentException>(() => new GenerateMarkdownPdfHandler(renderer).Execute(command));
        Assert.IsNull(renderer.Operation);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Execute_PreCancelled_DoesNotInvokeRenderingPort(bool withStationery)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var renderer = new RecordingRenderer();
        var command = new GenerateMarkdownPdfCommand(DocumentInput.Create("source.md"), PdfOutput.Create("result.pdf"),
            withStationery ? CreateTemplates() : null);

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            new GenerateMarkdownPdfHandler(renderer).Execute(command, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsNull(renderer.Operation);
        Assert.AreEqual(CancellationToken.None, renderer.Token);
    }

    private static StationeryTemplates CreateTemplates() => new(DocumentPath.Create("first.pdf"), DocumentPath.Create("continuation.pdf"));
}
