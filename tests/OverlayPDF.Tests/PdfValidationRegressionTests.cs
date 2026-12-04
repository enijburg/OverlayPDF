using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests;

[TestClass]
public sealed class PdfValidationRegressionTests
{
    [TestMethod]
    [DataRow("multiple-pages")]
    [DataRow("different-size")]
    [DataRow("different-rotation")]
    public void GenerateTemplatedMarkdown_InvalidStationery_PreservesExistingDestination(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validation-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.md");
            var first = Path.Combine(directory.FullName, "first.pdf");
            var continuation = Path.Combine(directory.FullName, "continuation.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(input, "# Example\n\nDocument.");
            File.WriteAllText(output, "Previous output.");
            CreatePdf(first, PageSize.A4);
            CreatePdf(continuation, scenario == "different-size" ? PageSize.LETTER : PageSize.A4,
                scenario == "multiple-pages" ? 2 : 1, scenario == "different-rotation" ? 90 : 0);

            var generator = new PdfGenerator(Options.Create(CreateOptions()),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), NullLogger<PdfGenerator>.Instance);
            Assert.ThrowsExactly<InvalidDataException>(() =>
                generator.GeneratePdfFromMarkdownWithTemplates(input, output, first, continuation));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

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

            CreatePdf(template, PageSize.A4);
            File.WriteAllText(output, "Previous output.");
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(CreateOptions()));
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
            CreatePdf(input, PageSize.A4, 2);
            CreatePdf(template, PageSize.A4);
            File.WriteAllText(output, "Previous output.");
            var options = CreateOptions() with { AddPageNumbers = true, LeftMarginPoints = 300, RightMarginPoints = 300 };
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
            CreatePdf(input, PageSize.A4);
            CreatePdf(template, PageSize.A4, rotation: 90);
            var options = CreateOptions() with { ExistingPdfTemplateFit = ExistingPdfTemplateFit.ScaleTemplateToFit };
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

    private static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };

    private static void CreatePdf(string path, PageSize size, int pages = 1, int rotation = 0)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        for (var i = 0; i < pages; i++)
            document.AddNewPage(size).SetRotation(rotation);
    }
}
