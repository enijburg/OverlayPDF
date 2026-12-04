using iText.Kernel.Geom;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf;

[TestClass]
public sealed class MarkdownCancellationTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Generate_PreCancelled_DoesNotOpenSourcesOrPublishOutput(bool templated)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var input = Path.Combine(directory.FullName, "missing.md");
            var template = Path.Combine(directory.FullName, "missing-template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(output, "Previous output.");
            var generator = new PdfGenerator(Options.Create(PdfTestFixtures.CreateOptions()),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
                NullLogger<PdfGenerator>.Instance);

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            {
                if (templated)
                    generator.GeneratePdfFromMarkdownWithTemplates(input, output, template, template, cancellation.Token);
                else
                    generator.GeneratePdfFromMarkdown(input, output, PageSize.A4, cancellation.Token);
            });

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(true, false)]
    public void Generate_CancellationDuringRendering_PreservesDestination(bool templated, bool beforeConversion)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var input = Path.Combine(directory.FullName, "source.md");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            Directory.CreateDirectory(Path.Combine(directory.FullName, "fonts"));
            File.WriteAllText(input, "# First page\n\nBody.\n\n----\n\n# Second page\n\nBody.");
            File.WriteAllText(output, "Previous output.");
            if (templated)
                PdfTestFixtures.CreatePdf(template, PageSize.A4);

            var cancelAt = beforeConversion ? "Registered fonts from directory: {FontsDir}" :
                templated ? "Added {Count} outline entry/entries to output PDF" : "Added page numbers to {Count} page(s)";
            var logger = new RecordingLogger<PdfGenerator>(true, entry =>
            {
                if (entry.Template == cancelAt)
                    cancellation.Cancel();
            });
            var options = PdfTestFixtures.CreateOptions() with { TemplateDirectory = directory.FullName, AddPageNumbers = true };
            var generator = new PdfGenerator(Options.Create(options),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), logger);

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            {
                if (templated)
                    generator.GeneratePdfFromMarkdownWithTemplates(input, output, template, template, cancellation.Token);
                else
                    generator.GeneratePdfFromMarkdown(input, output, PageSize.A4, cancellation.Token);
            });

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.Contains(entry => entry.Template == cancelAt, logger.Entries);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
