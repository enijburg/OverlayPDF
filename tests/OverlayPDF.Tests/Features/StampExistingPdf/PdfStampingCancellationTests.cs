using iText.Kernel.Geom;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.StampExistingPdf;

[TestClass]
public sealed class PdfStampingCancellationTests
{
    [TestMethod]
    public void Merge_PreCancelled_DoesNotOpenMissingSource()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var source = Path.Combine(directory.FullName, "missing.pdf");
            var template = Path.Combine(directory.FullName, "missing-template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(PdfTestFixtures.CreateOptions()));

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                merger.MergePdfsWithTwoTemplates(source, output, template, template, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.IsEmpty(directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Merge_CancelAfterPage_DiscardsAllStagedPagesAndPreservesDestination(int cancelAfterPage)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var source = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(source, PageSize.A4, 2);
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            var original = File.ReadAllBytes(source);
            File.WriteAllText(output, "Previous output.");

            var logger = new RecordingLogger<PdfMerger>(true, entry =>
            {
                if (entry.Template == "Applied stationery to page {Page}" &&
                    entry.Properties["Page"] is int page && page == cancelAfterPage)
                    cancellation.Cancel();
            });
            var merger = new PdfMerger(logger, Options.Create(PdfTestFixtures.CreateOptions() with { AddPageNumbers = true }));

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                merger.MergePdfsWithTwoTemplates(source, output, template, template, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            var pageLogs = logger.Entries.Where(entry => entry.Template == "Applied stationery to page {Page}").ToArray();
            Assert.HasCount(cancelAfterPage, pageLogs);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.AreSequenceEqual(original, File.ReadAllBytes(source));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
