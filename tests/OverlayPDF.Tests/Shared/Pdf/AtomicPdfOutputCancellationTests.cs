using iText.Kernel.Geom;
using OverlayPDF.Utilities;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Shared.Pdf;

[TestClass]
public sealed class AtomicPdfOutputCancellationTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Write_PreCancelled_DoesNotCreateStagingOrInvokeRenderer(bool overwriteExisting)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var target = Path.Combine(directory.FullName, "output.pdf");
            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                AtomicPdfOutput.Write(target, _ => Assert.Fail("Cancelled work must not start."), overwriteExisting, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.IsEmpty(directory.GetFileSystemInfos());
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
    public void Write_CancelAfterRendering_DiscardsValidStagingPdf(bool destinationExists, bool overwriteExisting)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var target = Path.Combine(directory.FullName, "output.pdf");
            if (destinationExists)
                File.WriteAllText(target, "Existing output.");

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                AtomicPdfOutput.Write(target, staging =>
                {
                    PdfTestFixtures.CreatePdf(staging, PageSize.A4);
                    cancellation.Cancel();
                }, overwriteExisting, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            if (destinationExists)
                Assert.AreEqual("Existing output.", File.ReadAllText(target));
            else
                Assert.IsFalse(File.Exists(target));

            Assert.HasCount(destinationExists ? 1 : 0, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Write_LibraryWrapsCancellation_RetainsInnerErrorAndDiscardsStage()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var target = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(target, "Existing output.");
            var libraryError = new InvalidDataException("Simulated synchronous library wrapper.");

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                AtomicPdfOutput.Write(target, staging =>
                {
                    File.WriteAllText(staging, "Partial document.");
                    cancellation.Cancel();
                    throw libraryError;
                }, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.AreSame(libraryError, exception.InnerException);
            Assert.AreEqual("Existing output.", File.ReadAllText(target));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
