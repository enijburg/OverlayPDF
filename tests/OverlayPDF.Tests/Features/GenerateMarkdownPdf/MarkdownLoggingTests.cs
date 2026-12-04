using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf;

[TestClass]
public sealed class MarkdownLoggingTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMarkdown_LoggingEnabledOrDisabled_PreservesDocumentAndStructuredDiagnostics(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "document.pdf");
            var fonts = Directory.CreateDirectory(Path.Combine(directory.FullName, "fonts")).FullName;
            File.WriteAllText(input, """
                # First Page

                First page text.

                ```signatures
                ## Approval

                | Field | Manager |
                |-------|---------|
                | **Name** | ... |
                ```

                ----

                # Second Page

                Second page text.
                """);

            var logger = new RecordingLogger<PdfGenerator>(enabled);
            var options = PdfTestFixtures.CreateOptions() with { TemplateDirectory = directory.FullName, AddPageNumbers = true };
            CreateGenerator(logger, options).GeneratePdfFromMarkdown(input, output, PageSize.A4);

            using var result = new PdfDocument(new PdfReader(output));
            var pages = result.GetNumberOfPages();
            Assert.IsGreaterThanOrEqualTo(2, pages);
            Assert.Contains("First page text.", PdfTextExtractor.GetTextFromPage(result.GetPage(1)));
            var form = PdfAcroForm.GetAcroForm(result, false);
            Assert.IsNotNull(form);
            Assert.Contains("Approval_Manager_Name", form.GetAllFormFields().Keys);
            if (!enabled)
            {
                Assert.IsEmpty(logger.Entries);
                return;
            }

            Assert.Contains(entry => entry is { Level: LogLevel.Debug, Template: "AcroForm creation enabled due to signature blocks in markdown" }, logger.Entries);
            var fontLog = logger.Entries.Single(entry => entry.Template == "Registered fonts from directory: {FontsDir}");
            Assert.AreEqual(fonts, fontLog.Properties["FontsDir"]);
            var outlineLog = logger.Entries.Single(entry => entry.Template == "Added {Count} outline entry/entries to PDF");
            Assert.IsInstanceOfType<int>(outlineLog.Properties["Count"]);
            var pageLog = logger.Entries.Single(entry => entry.Template == "Added page numbers to {Count} page(s)");
            Assert.AreEqual(pages - 1, pageLog.Properties["Count"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void GenerateTemplatedMarkdown_DebugLogging_ReportsOutlineCount()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "document.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            File.WriteAllText(input, "# Heading\n\nDocument text.");
            var logger = new RecordingLogger<PdfGenerator>(true);

            CreateGenerator(logger, PdfTestFixtures.CreateOptions()).GeneratePdfFromMarkdownWithTemplates(input, output, template, template);

            var entry = logger.Entries.Single(item => item.Template == "Added {Count} outline entry/entries to output PDF");
            Assert.AreEqual(LogLevel.Debug, entry.Level);
            Assert.AreEqual(1, entry.Properties["Count"]);
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual("Heading", result.GetOutlines(false).GetAllChildren().Single().GetTitle());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfGenerator CreateGenerator(ILogger<PdfGenerator> logger, PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), logger);
}
