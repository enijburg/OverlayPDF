using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Cli;
using OverlayPDF.Domain;
using OverlayPDF.Tests.Shared.Application;
using OverlayPDF.Tests.Shared.Pdf;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class PdfOverlayServiceTests
{
    [TestMethod]
    public void Execute_ExistingPdfWithoutStationery_ReturnsProcessingFailure()
    {
        var renderer = new RecordingRenderer();
        var service = new PdfOverlayService(NullLogger<PdfOverlayService>.Instance, new(renderer), new(renderer), new(renderer));
        var request = new CliRequest(DocumentInput.Create("source.pdf"), PdfOutput.Create("result.pdf"), PdfTestFixtures.CreateOptions(), null);

        Assert.AreEqual(CliExitCode.ProcessingFailed, service.Execute(request));
        Assert.IsNull(renderer.Operation);
    }

    [TestMethod]
    public void Execute_RendererCancels_ReturnsCancellationExitCode()
    {
        var renderer = new RecordingRenderer { Cancel = true };
        var service = new PdfOverlayService(NullLogger<PdfOverlayService>.Instance, new(renderer), new(renderer), new(renderer));
        var request = new CliRequest(DocumentInput.Create("source.md"), PdfOutput.Create("result.pdf"), PdfTestFixtures.CreateOptions(), null);

        Assert.AreEqual(CliExitCode.Cancelled, service.Execute(request));
    }
}
