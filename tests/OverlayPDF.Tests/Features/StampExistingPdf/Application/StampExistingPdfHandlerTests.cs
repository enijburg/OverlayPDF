using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Domain;
using OverlayPDF.Tests.Shared.Application;

namespace OverlayPDF.Tests.Features.StampExistingPdf.Application;

[TestClass]
public sealed class StampExistingPdfHandlerTests
{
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

    private static StationeryTemplates CreateTemplates() => new(DocumentPath.Create("first.pdf"), DocumentPath.Create("continuation.pdf"));
}
