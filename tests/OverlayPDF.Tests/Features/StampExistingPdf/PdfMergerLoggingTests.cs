using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.StampExistingPdf;

[TestClass]
public sealed class PdfMergerLoggingTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Merge_LoggingEnabledOrDisabled_PreservesPagesAndReportsEachPage(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.A4, 2);
            PdfTestFixtures.CreatePdf(template, PageSize.A4);

            var logger = new RecordingLogger<PdfMerger>(enabled);
            var merger = new PdfMerger(logger, Options.Create(PdfTestFixtures.CreateOptions() with { AddPageNumbers = true }));
            merger.MergePdfsWithTwoTemplates(input, output, template, template);

            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(2, result.GetNumberOfPages());
            Assert.AreEqual("2", PdfTextExtractor.GetTextFromPage(result.GetPage(2)).Trim());
            if (!enabled)
            {
                Assert.IsEmpty(logger.Entries);
                return;
            }

            Assert.Contains(entry => entry.Level == LogLevel.Warning &&
                entry.Template.StartsWith("Existing PDF content is preserved", StringComparison.Ordinal), logger.Entries);
            var pageLogs = logger.Entries.Where(entry => entry.Template == "Applied stationery to page {Page}").ToArray();
            Assert.HasCount(2, pageLogs);
            Assert.AreEqual(LogLevel.Information, pageLogs[0].Level);
            Assert.AreEqual(1, pageLogs[0].Properties["Page"]);
            Assert.AreEqual(2, pageLogs[1].Properties["Page"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
