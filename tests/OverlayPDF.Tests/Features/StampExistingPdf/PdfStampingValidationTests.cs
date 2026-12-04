using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.StampExistingPdf;

[TestClass]
public sealed class PdfStampingValidationTests
{
    [TestMethod]
    public void Merge_DocumentWithCertificationMarker_RejectsModification()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validation-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            using (var document = new PdfDocument(new PdfWriter(input)))
            {
                document.AddNewPage(PageSize.A4);
                // A synthetic certification marker exercises the conservative rejection policy.
                // This is not a cryptographically signed test document.
                var permissions = new PdfDictionary();
                permissions.Put(PdfName.DocMDP, new PdfDictionary());
                document.GetCatalog().GetPdfObject().Put(PdfName.Perms, permissions);
            }

            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            File.WriteAllText(output, "Previous output.");
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(PdfTestFixtures.CreateOptions()));
            var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
                merger.MergePdfsWithTwoTemplates(input, output, template, template));

            Assert.Contains("Signed or certified PDFs", exception.Message);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Merge_MarginsConsumeFooterWidth_RejectsAndPreservesOutput()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validation-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.A4, 2);
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            File.WriteAllText(output, "Previous output.");
            var options = PdfTestFixtures.CreateOptions() with { AddPageNumbers = true, LeftMarginPoints = 300, RightMarginPoints = 300 };
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options));

            var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
                merger.MergePdfsWithTwoTemplates(input, output, template, template));

            Assert.Contains("no usable page-number area", exception.Message);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Merge_StationeryRotationMismatch_RejectsEvenWhenScalingIsEnabled()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validation-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.A4);
            PdfTestFixtures.CreatePdf(template, PageSize.A4, rotation: 90);
            var options = PdfTestFixtures.CreateOptions() with { ExistingPdfTemplateFit = ExistingPdfTemplateFit.ScaleTemplateToFit };
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options));

            var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
                merger.MergePdfsWithTwoTemplates(input, output, template, template));

            Assert.Contains("different rotations", exception.Message);
            Assert.IsFalse(File.Exists(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
