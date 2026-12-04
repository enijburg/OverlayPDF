using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Cli;
using OverlayPDF.Domain;

namespace OverlayPDF.Tests.Application;

[TestClass]
public sealed class DocumentUseCaseTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateMarkdown_OptionalStationery_SelectsCorrectPort(bool withStationery)
    {
        var renderer = new RecordingRenderer();
        var input = DocumentInput.Create("source.md");
        var output = PdfOutput.Create("result.pdf");
        var templates = withStationery ? CreateTemplates() : null;

        new GenerateMarkdownPdfHandler(renderer).Execute(new(input, output, templates));

        Assert.AreEqual(withStationery ? "markdown-with-stationery" : "markdown-standalone", renderer.Operation);
        Assert.AreEqual(input.Path, renderer.Source);
        Assert.AreEqual(output, renderer.Output);
        Assert.AreEqual(templates, renderer.Stationery);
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
    public void StampPdf_ExistingPdf_DispatchesCompleteStationeryPair()
    {
        var renderer = new RecordingRenderer();
        var input = DocumentInput.Create("source.pdf");
        var output = PdfOutput.Create("result.pdf");
        var templates = CreateTemplates();

        new StampExistingPdfHandler(renderer).Execute(new(input, output, templates));

        Assert.AreEqual("stamp", renderer.Operation);
        Assert.AreEqual(input.Path, renderer.Source);
        Assert.AreEqual(output, renderer.Output);
        Assert.AreEqual(templates, renderer.Stationery);
    }

    [TestMethod]
    public void StampPdf_MarkdownInput_IsRejectedBeforeRendering()
    {
        var renderer = new RecordingRenderer();
        var command = new StampExistingPdfCommand(DocumentInput.Create("source.md"), PdfOutput.Create("result.pdf"), CreateTemplates());

        Assert.ThrowsExactly<ArgumentException>(() => new StampExistingPdfHandler(renderer).Execute(command));
        Assert.IsNull(renderer.Operation);
    }

    [TestMethod]
    public void Execute_ExistingPdfWithoutStationery_ReturnsProcessingFailure()
    {
        var renderer = new RecordingRenderer();
        var service = new PdfOverlayService(NullLogger<PdfOverlayService>.Instance, new(renderer), new(renderer));
        var request = new CliRequest(DocumentInput.Create("source.pdf"), PdfOutput.Create("result.pdf"), CreateOptions(), null);

        Assert.AreEqual(CliExitCode.ProcessingFailed, service.Execute(request));
        Assert.IsNull(renderer.Operation);
    }

    [TestMethod]
    public void Execute_RendererCancels_ReturnsCancellationExitCode()
    {
        var renderer = new RecordingRenderer { Cancel = true };
        var service = new PdfOverlayService(NullLogger<PdfOverlayService>.Instance, new(renderer), new(renderer));
        var request = new CliRequest(DocumentInput.Create("source.md"), PdfOutput.Create("result.pdf"), CreateOptions(), null);

        Assert.AreEqual(CliExitCode.Cancelled, service.Execute(request));
    }

    private static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };

    private static StationeryTemplates CreateTemplates() => new(DocumentPath.Create("first.pdf"), DocumentPath.Create("continuation.pdf"));

    private sealed class RecordingRenderer : IMarkdownPdfRenderer, IExistingPdfRenderer
    {
        internal string? Operation { get; private set; }
        internal DocumentPath? Source { get; private set; }
        internal PdfOutput? Output { get; private set; }
        internal StationeryTemplates? Stationery { get; private set; }
        internal bool Cancel { get; init; }

        public void RenderStandalone(DocumentPath source, PdfOutput output) =>
            Record("markdown-standalone", source, output, null);

        public void RenderWithStationery(DocumentPath source, PdfOutput output, StationeryTemplates stationery) =>
            Record("markdown-with-stationery", source, output, stationery);

        public void Stamp(DocumentPath source, PdfOutput output, StationeryTemplates stationery) =>
            Record("stamp", source, output, stationery);

        private void Record(string operation, DocumentPath source, PdfOutput output, StationeryTemplates? stationery)
        {
            if (Cancel)
                throw new OperationCanceledException();

            Operation = operation;
            Source = source;
            Output = output;
            Stationery = stationery;
        }
    }
}
