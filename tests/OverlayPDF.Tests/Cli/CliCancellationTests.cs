using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Cli;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Application;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliCancellationTests
{
    [TestMethod]
    public void ConsoleScope_CancellationRequests_AreIdempotent()
    {
        using var scope = new ConsoleCancellationScope();
        Assert.IsFalse(scope.Token.IsCancellationRequested);
        scope.RequestCancellation();
        scope.RequestCancellation();
        Assert.IsTrue(scope.Token.IsCancellationRequested);
    }

    [TestMethod]
    public void ConsoleScope_DisposedScope_IgnoresLateRequests()
    {
        using var scope = new ConsoleCancellationScope();
        var token = scope.Token;

        scope.Dispose();
        scope.RequestCancellation();

        Assert.IsFalse(token.IsCancellationRequested);
    }

    [TestMethod]
    public void Run_PreCancelled_ReturnsExitCode130WithoutChangingOutput()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "source_no-template.pdf");
            File.WriteAllText(input, "# Document");
            File.WriteAllText(output, "Previous output.");
            using var scope = new ConsoleCancellationScope();
            scope.RequestCancellation();

            var result = CliApplication.Run(["--no-template", input], cancellationToken: scope.Token);

            Assert.AreEqual(CliExitCode.Cancelled, result);
            Assert.AreEqual(130, (int)result);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.HasCount(2, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Execute_PreCancelled_DoesNotInvokeEitherUseCase()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var renderer = new RecordingRenderer();
        var service = new PdfOverlayService(NullLogger<PdfOverlayService>.Instance, new(renderer), new(renderer), new(renderer));
        var request = new CliRequest(DocumentInput.Create("source.md"), PdfOutput.Create("output.pdf"), PdfTestFixtures.CreateOptions(), null);

        Assert.AreEqual(CliExitCode.Cancelled, service.Execute(request, cancellation.Token));
        Assert.IsNull(renderer.Operation);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Execute_CancellationAfterPublication_ReportsSuccess(bool existingPdf)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var input = Path.Combine(directory.FullName, existingPdf ? "source.pdf" : "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            StationeryTemplates? stationery = null;
            if (existingPdf)
            {
                var template = Path.Combine(directory.FullName, "template.pdf");
                PdfTestFixtures.CreatePdf(input, PageSize.A4);
                PdfTestFixtures.CreatePdf(template, PageSize.A4);
                var location = DocumentPath.Create(template);
                stationery = new(location, location);
            }
            else
            {
                File.WriteAllText(input, "# Document\n\nBody.");
            }

            var logger = new RecordingLogger<PdfOverlayService>(true, entry =>
            {
                if (entry.Template == "Generated PDF: {Output}")
                    cancellation.Cancel();
            });
            var options = PdfTestFixtures.CreateOptions();
            var generator = new PdfGenerator(Options.Create(options),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), NullLogger<PdfGenerator>.Instance);
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options));
            var service = new PdfOverlayService(logger, new(generator), new(merger), new(new RecordingRenderer()));
            var request = new CliRequest(DocumentInput.Create(input), PdfOutput.Create(output), options, stationery);

            Assert.AreEqual(CliExitCode.Success, service.Execute(request, cancellation.Token));
            Assert.IsTrue(cancellation.IsCancellationRequested);
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(1, result.GetNumberOfPages());
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
