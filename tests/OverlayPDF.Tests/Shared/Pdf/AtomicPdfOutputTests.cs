using iText.Kernel.Pdf;
using OverlayPDF.Application;
using OverlayPDF.Utilities;

namespace OverlayPDF.Tests.Shared.Pdf;

[TestClass]
public sealed class AtomicPdfOutputTests
{
    [TestMethod]
    public void Write_RenderFails_PreservesExistingDestinationAndRemovesStage()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-");
        try
        {
            var target = Path.Combine(directory.FullName, "document.pdf");
            CreatePdf(target, 1);
            var original = File.ReadAllBytes(target);

            Assert.ThrowsExactly<InvalidOperationException>(() => AtomicPdfOutput.Write(target, staging =>
            {
                File.WriteAllText(staging, "partial output");
                throw new InvalidOperationException("Simulated rendering failure.");
            }));

            Assert.AreSequenceEqual(original, File.ReadAllBytes(target));
            Assert.HasCount(1, directory.GetFiles());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Write_ValidPdf_ReplacesDestination()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-");
        try
        {
            var target = Path.Combine(directory.FullName, "document.pdf");
            CreatePdf(target, 1);

            AtomicPdfOutput.Write(target, staging => CreatePdf(staging, 2));

            using var document = new PdfDocument(new PdfReader(target));
            Assert.AreEqual(2, document.GetNumberOfPages());
            Assert.HasCount(1, directory.GetFiles());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void EnsureDistinct_DestinationEqualsSource_RejectsOperation()
    {
        var input = Path.Combine(Path.GetTempPath(), "document.pdf");
        Assert.ThrowsExactly<ArgumentException>(() => AtomicPdfOutput.EnsureDistinct(input, input));
    }

    [TestMethod]
    public void Write_MissingDestinationDirectory_RejectsBeforeRendering()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-");
        try
        {
            var target = Path.Combine(directory.FullName, "missing", "document.pdf");

            Assert.ThrowsExactly<OutputPublicationException>(() =>
                AtomicPdfOutput.Write(target, _ => Assert.Fail("Rendering must not start when staging fails.")));

            Assert.IsFalse(File.Exists(target));
            Assert.IsEmpty(directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Write_NoOverwriteWithExistingDestination_DoesNotStartRendering(bool isDirectory)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-no-overwrite-");
        try
        {
            var target = Path.Combine(directory.FullName, "document.pdf");
            if (isDirectory)
                Directory.CreateDirectory(target);
            else
                File.WriteAllText(target, "Existing output.");

            Assert.ThrowsExactly<OutputPublicationException>(() =>
                AtomicPdfOutput.Write(target, _ => Assert.Fail("Rendering must not start when overwriting is disabled."), false, CancellationToken.None));
            if (isDirectory)
                Assert.IsTrue(Directory.Exists(target));
            else
                Assert.AreEqual("Existing output.", File.ReadAllText(target));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Write_NoOverwriteWithNewDestination_PublishesPdf()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-no-overwrite-");
        try
        {
            var target = Path.Combine(directory.FullName, "document.pdf");

            AtomicPdfOutput.Write(target, staging => CreatePdf(staging, 2), false, CancellationToken.None);

            using var document = new PdfDocument(new PdfReader(target));
            Assert.AreEqual(2, document.GetNumberOfPages());
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Write_NoOverwriteWithDestinationCreatedDuringRendering_PreservesCompetingOutput()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-atomic-race-");
        try
        {
            var target = Path.Combine(directory.FullName, "document.pdf");

            Assert.ThrowsExactly<OutputPublicationException>(() =>
                AtomicPdfOutput.Write(target, staging =>
                {
                    CreatePdf(staging, 2);
                    // Create the competing destination deterministically before the publish step.
                    File.WriteAllText(target, "Competing output.");
                }, false, CancellationToken.None));

            Assert.AreEqual("Competing output.", File.ReadAllText(target));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void CreatePdf(string path, int pages)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        for (var i = 0; i < pages; i++)
            document.AddNewPage();
    }
}
