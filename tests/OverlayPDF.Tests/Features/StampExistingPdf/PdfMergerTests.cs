using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Navigation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.StampExistingPdf;

[TestClass]
public sealed class PdfMergerTests
{
    [TestMethod]
    public void Merge_ExistingDocument_PreservesAnnotationsFormsBookmarksAndMetadata()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-merge-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            CreateTemplate(template, PageSize.A4);
            using (var document = new PdfDocument(new PdfWriter(input)))
            {
                var page = document.AddNewPage(PageSize.A4);
                document.GetDocumentInfo().SetTitle("Original document");
                var destination = PdfExplicitDestination.CreateFit(page);
                document.GetOutlines(false).AddOutline("Original bookmark").AddDestination(destination);
                document.GetCatalog().GetNameTree(PdfName.Dests).AddEntry(new PdfString("original"), destination.GetPdfObject());

                var link = new PdfLinkAnnotation(new Rectangle(30, 200, 80, 20));
                link.SetAction(PdfAction.CreateURI("https://example.com/"));
                page.AddAnnotation(link);

                var field = new TextFormFieldBuilder(document, "customer")
                    .SetWidgetRectangle(new Rectangle(30, 150, 100, 20))
                    .CreateText();
                field.SetValue("Customer name");
                PdfAcroForm.GetAcroForm(document, true).AddField(field, page);
            }

            var original = File.ReadAllBytes(input);
            CreateMerger().MergePdfsWithTwoTemplates(input, output, template, template);

            Assert.AreSequenceEqual(original, File.ReadAllBytes(input));
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual("Original document", result.GetDocumentInfo().GetTitle());
            Assert.AreEqual(1, result.GetNumberOfPages());
            var outline = result.GetOutlines(false).GetAllChildren().Single();
            Assert.AreEqual("Original bookmark", outline.GetTitle());
            Assert.Contains("original", result.GetCatalog().GetNameTree(PdfName.Dests).GetNames().Keys.Select(key => key.GetValue()));
            var actualLink = result.GetPage(1).GetAnnotations().OfType<PdfLinkAnnotation>().Single();
            Assert.AreEqual("https://example.com/", actualLink.GetAction().GetAsString(PdfName.URI).GetValue());
            var form = PdfAcroForm.GetAcroForm(result, false);
            Assert.IsNotNull(form);
            Assert.AreEqual("Customer name", form.GetField("customer").GetValueAsString());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Merge_ConfiguredPageNumbers_PreservesSourceGeometry()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-stamp-layout-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.LETTER, 2);
            PdfTestFixtures.CreatePdf(template, PageSize.LETTER);
            var original = File.ReadAllBytes(input);
            var options = PdfTestFixtures.CreateOptions() with
            {
                MarkdownLayout = new() { PageFormat = MarkdownPageFormat.A3, Landscape = true },
                AddPageNumbers = true,
                NumberFirstPage = true,
                PageNumberStart = 5,
                PageNumberFormat = "Page {page}"
            };

            PdfMerger merger = new(NullLogger<PdfMerger>.Instance, Options.Create(options));
            merger.MergePdfsWithTwoTemplates(input, output, template, template);

            Assert.AreSequenceEqual(original, File.ReadAllBytes(input));
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(2, result.GetNumberOfPages());
            Assert.AreEqual(PageSize.LETTER.GetWidth(), result.GetPage(1).GetPageSize().GetWidth());
            Assert.AreEqual(PageSize.LETTER.GetHeight(), result.GetPage(1).GetPageSize().GetHeight());
            Assert.Contains("Page 5", PdfTextExtractor.GetTextFromPage(result.GetPage(1)));
            Assert.Contains("Page 6", PdfTextExtractor.GetTextFromPage(result.GetPage(2)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Merge_PageNumberCannotFit_PreservesDestination(bool excessiveOffset)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-stamp-footer-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.A4);
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            File.WriteAllText(output, "previous destination");
            var options = PdfTestFixtures.CreateOptions() with
            {
                AddPageNumbers = true,
                NumberFirstPage = true,
                PageNumberFormat = "Page {page}",
                PageNumberFontSizePoints = excessiveOffset ? 9f : 1000f,
                PageNumberBottomOffsetPoints = excessiveOffset ? 900f : 18f
            };

            PdfMerger merger = new(NullLogger<PdfMerger>.Instance, Options.Create(options));
            Assert.ThrowsExactly<InvalidDataException>(() => merger.MergePdfsWithTwoTemplates(input, output, template, template));
            Assert.AreEqual("previous destination", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Merge_MismatchedTemplate_RejectsAndPreservesDestination()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-merge-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            CreateTemplate(input, PageSize.A4);
            CreateTemplate(template, PageSize.LETTER);
            CreateTemplate(output, PageSize.A5);
            var original = File.ReadAllBytes(output);

            Assert.ThrowsExactly<InvalidDataException>(() =>
                CreateMerger().MergePdfsWithTwoTemplates(input, output, template, template));
            Assert.AreSequenceEqual(original, File.ReadAllBytes(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Merge_ExplicitTemplateScaling_RetainsSourcePageDimensions()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-merge-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            CreateTemplate(input, PageSize.A4);
            CreateTemplate(template, PageSize.LETTER);

            CreateMerger(ExistingPdfTemplateFit.ScaleTemplateToFit)
                .MergePdfsWithTwoTemplates(input, output, template, template);

            using var result = new PdfDocument(new PdfReader(output));
            var size = result.GetPage(1).GetPageSize();
            Assert.AreEqual(PageSize.A4.GetWidth(), size.GetWidth());
            Assert.AreEqual(PageSize.A4.GetHeight(), size.GetHeight());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(90)]
    [DataRow(180)]
    [DataRow(270)]
    public void Merge_RotatedPages_RetainsRotationAndRendersPageNumber(int rotation)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-merge-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            CreateTemplate(template, PageSize.A4, rotation: rotation);
            using (var document = new PdfDocument(new PdfWriter(input)))
            {
                document.AddNewPage(PageSize.A4).SetRotation(rotation);
                document.AddNewPage(PageSize.A4).SetRotation(rotation);
            }

            CreateMerger(addPageNumbers: true).MergePdfsWithTwoTemplates(input, output, template, template);

            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(rotation, result.GetPage(1).GetRotation());
            Assert.AreEqual(rotation, result.GetPage(2).GetRotation());
            Assert.IsEmpty(PdfTextExtractor.GetTextFromPage(result.GetPage(1)).Trim());
            Assert.AreEqual("2", PdfTextExtractor.GetTextFromPage(result.GetPage(2)).Trim());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(90)]
    [DataRow(180)]
    [DataRow(270)]
    public void Merge_MultipleDocuments_ReuseOnePageNumberFontPerDocument(int rotation)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-stamp-font-");
        try
        {
            const int pageCount = 12;
            var input = Path.Combine(directory.FullName, "input.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            PdfTestFixtures.CreatePdf(input, PageSize.A4, pageCount, rotation);
            PdfTestFixtures.CreatePdf(template, PageSize.A4, rotation: rotation);
            var original = File.ReadAllBytes(input);
            var merger = CreateMerger(addPageNumbers: true);

            for (var run = 1; run <= 2; run++)
            {
                var output = Path.Combine(directory.FullName, $"output-{run}.pdf");
                merger.MergePdfsWithTwoTemplates(input, output, template, template);

                using var document = new PdfDocument(new PdfReader(output));
                Assert.AreEqual(pageCount, document.GetNumberOfPages());
                Assert.IsEmpty(PdfTextExtractor.GetTextFromPage(document.GetPage(1)).Trim());
                for (var i = 1; i <= pageCount; i++)
                    Assert.AreEqual(rotation, document.GetPage(i).GetRotation());

                PdfPageNumberAssertions.AssertSharedFont(document);
            }

            Assert.AreSequenceEqual(original, File.ReadAllBytes(input));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfMerger CreateMerger(ExistingPdfTemplateFit fit = ExistingPdfTemplateFit.RequireMatchingPageGeometry,
        bool addPageNumbers = false) => new(NullLogger<PdfMerger>.Instance, Options.Create(new PdfOverlayOptions
        {
            TemplateDirectory = string.Empty,
            FirstPageTemplate = string.Empty,
            ContinuationPageTemplate = string.Empty,
            DefaultFontFamily = "Helvetica",
            ExistingPdfTemplateFit = fit,
            AddPageNumbers = addPageNumbers
        }));

    private static void CreateTemplate(string path, PageSize size, int rotation = 0)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        var page = document.AddNewPage(size).SetRotation(rotation);
        var canvas = new PdfCanvas(page);
        canvas.Rectangle(0, 0, 10, 10).Stroke();
    }
}
