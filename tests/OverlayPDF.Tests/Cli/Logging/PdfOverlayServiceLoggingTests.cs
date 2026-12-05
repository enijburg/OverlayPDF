using iText.Kernel.Geom;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application;
using OverlayPDF.Cli;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Application;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli.Logging;

[TestClass]
public sealed class PdfOverlayServiceLoggingTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Execute_OutputPublicationFailure_ReportsExceptionAndPreservesDestination(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(input, "# Document\n\nContent.");
            Directory.CreateDirectory(output);
            var marker = Path.Combine(output, "marker.txt");
            File.WriteAllText(marker, "Keep existing destination.");

            var options = PdfTestFixtures.CreateOptions();
            var logger = new RecordingLogger<PdfOverlayService>(enabled);
            var generator = CreateGenerator(NullLogger<PdfGenerator>.Instance, options);
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options));
            var service = new PdfOverlayService(logger, new(generator), new(merger), new(new RecordingRenderer()));
            var request = new CliRequest(DocumentInput.Create(input), PdfOutput.Create(output), options, null);

            Assert.AreEqual(CliExitCode.OutputUnavailable, service.Execute(request));
            Assert.AreEqual("Keep existing destination.", File.ReadAllText(marker));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
            if (enabled)
            {
                var entry = logger.Entries.Single();
                Assert.AreEqual(LogLevel.Error, entry.Level);
                Assert.AreEqual("Unable to publish output: {Output}", entry.Template);
                Assert.AreEqual(output, entry.Properties["Output"]);
                Assert.IsInstanceOfType<OutputPublicationException>(entry.Exception);
            }
            else
            {
                Assert.IsEmpty(logger.Entries);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Execute_ProcessingFailure_ReportsInputAndException(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "invalid.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            File.WriteAllText(input, "Not a PDF.");
            File.WriteAllText(output, "Previous output.");
            PdfTestFixtures.CreatePdf(template, PageSize.A4);

            var options = PdfTestFixtures.CreateOptions();
            var logger = new RecordingLogger<PdfOverlayService>(enabled);
            var service = new PdfOverlayService(logger,
                new(CreateGenerator(NullLogger<PdfGenerator>.Instance, options)),
                new(new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options))),
                new(new RecordingRenderer()));
            var stationery = new StationeryTemplates(DocumentPath.Create(template), DocumentPath.Create(template));
            var request = new CliRequest(DocumentInput.Create(input), PdfOutput.Create(output), options, stationery);

            Assert.AreEqual(CliExitCode.ProcessingFailed, service.Execute(request));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            if (enabled)
            {
                var entry = logger.Entries.Single();
                Assert.AreEqual(LogLevel.Error, entry.Level);
                Assert.AreEqual("PDF processing failed: {Input}", entry.Template);
                Assert.AreEqual(input, entry.Properties["Input"]);
                Assert.IsNotNull(entry.Exception);
            }
            else
            {
                Assert.IsEmpty(logger.Entries);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfGenerator CreateGenerator(ILogger<PdfGenerator> logger, PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), logger);
}
