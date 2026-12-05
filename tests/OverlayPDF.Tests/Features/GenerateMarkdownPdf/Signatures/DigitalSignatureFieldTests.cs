using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Signatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Signatures;

[TestClass]
public sealed class DigitalSignatureFieldTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void Render_MixedFieldsRemainIndependentAndPreserveNavigation(bool templated, bool numberedToc)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-digital-signatures-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            File.WriteAllText(source, """
                # Document

                See [approval](#approval).

                ```signatures
                ## Review

                | Field | Reviewer |
                | --- | --- |
                | Signature | ... |
                ```

                ----

                ## Approval

                ```digital-signatures
                ## Review

                | Field | Reviewer |
                | --- | --- |
                | Name | ... |
                | Signature | ... |
                | Signature | ... |
                | Date | 2026-12-05 |
                ```
                """);

            var options = PdfTestFixtures.CreateOptions() with
            {
                AddPageNumbers = true,
                MarkdownLayout = new()
                {
                    DigitalSignatures = new()
                    {
                        WidthPercent = 85,
                        HeightPoints = 48,
                        BorderWidthPoints = 2,
                        BorderColor = "#123456",
                        BackgroundColor = "#eee"
                    },
                    Structure = new()
                    {
                        GenerateTableOfContents = numberedToc,
                        TocPageNumbers = numberedToc,
                        TocPageBreakAfter = numberedToc
                    }
                }
            };
            var generator = CreateGenerator(options);
            if (templated)
            {
                PdfTestFixtures.CreatePdf(template, PageSize.A4);
                generator.GeneratePdfFromMarkdownWithTemplates(source, output, template, template);
            }
            else
                generator.GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using var pdf = new PdfDocument(new PdfReader(output));
            var finalPage = numberedToc ? 3 : 2;
            Assert.AreEqual(finalPage, pdf.GetNumberOfPages());
            var form = PdfAcroForm.GetAcroForm(pdf, false);
            Assert.IsNotNull(form);
            var fields = form.GetAllFormFields();
            Assert.HasCount(4, fields);
            Assert.IsExactInstanceOfType<PdfTextFormField>(fields["Review_Reviewer_Signature"]);
            Assert.IsExactInstanceOfType<PdfTextFormField>(fields["Review_Reviewer_Name"]);

            string[] nativeNames = ["Review_Reviewer_Signature_2", "Review_Reviewer_Signature_3"];
            foreach (var name in nativeNames)
            {
                var field = fields[name];
                Assert.IsExactInstanceOfType<PdfSignatureFormField>(field);
                Assert.AreEqual(PdfName.Sig, field.GetFormType());
                Assert.IsFalse(field.GetPdfObject().ContainsKey(PdfName.V));

                var widget = field.GetWidgets().Single();
                var page = widget.GetPage();
                Assert.IsNotNull(page);
                Assert.AreEqual(finalPage, pdf.GetPageNumber(page));
                var rect = widget.GetRectangle().ToRectangle();
                Assert.AreEqual(48f, rect.GetHeight(), 2f);
                Assert.IsGreaterThan(0f, rect.GetWidth());
                Assert.IsTrue(DigitalSignatureFieldFinalizer.FitsPage(rect, page.GetCropBox(), 2f));
                Assert.AreEqual(2f, widget.GetBorderStyle().GetAsNumber(PdfName.W).FloatValue());
                var characteristics = widget.GetAppearanceCharacteristics();
                Assert.IsNotNull(characteristics);
                var color = characteristics.GetAsArray(PdfName.BC);
                Assert.IsNotNull(color);
                Assert.AreEqual(18f / 255, color.GetAsNumber(0).FloatValue(), 0.001f);
                Assert.AreEqual(52f / 255, color.GetAsNumber(1).FloatValue(), 0.001f);
                Assert.AreEqual(86f / 255, color.GetAsNumber(2).FloatValue(), 0.001f);
                Assert.IsNotNull(characteristics.GetAsArray(PdfName.BG));
                Assert.IsNotNull(widget.GetAppearanceDictionary().GetAsStream(PdfName.N));
                Assert.IsTrue(widget.HasFlag(PdfAnnotation.PRINT));
            }

            var signatures = new SignatureUtil(pdf);
            Assert.IsEmpty(signatures.GetSignatureNames());
            Assert.AreSequenceEqual<string>([.. nativeNames.Order(StringComparer.Ordinal)],
                [.. signatures.GetBlankSignatureNames().Order(StringComparer.Ordinal)]);
            Assert.AreEqual(PdfAcroForm.SIGNATURE_EXIST, form.GetSignatureFlags());
            Assert.HasCount(3, pdf.GetPage(finalPage).GetAnnotations().OfType<PdfWidgetAnnotation>().ToArray());
            Assert.Contains("2026-12-05", PdfTextExtractor.GetTextFromPage(pdf.GetPage(finalPage)));

            var heading = pdf.GetOutlines(false).GetAllChildren().Single();
            Assert.AreEqual("Document", heading.GetTitle());
            Assert.AreEqual("Approval", heading.GetAllChildren().Single().GetTitle());
            Assert.Contains("approval", pdf.GetCatalog().GetNameTree(PdfName.Dests).GetNames().Keys.Select(key => key.GetValue()));
            var linkPage = pdf.GetPage(numberedToc ? 2 : 1);
            Assert.Contains("approval", linkPage.GetAnnotations().OfType<PdfLinkAnnotation>()
                .Where(link => PdfName.GoTo.Equals(link.GetAction()?.Get(PdfName.S)))
                .Select(link => link.GetAction()?.GetAsString(PdfName.D)?.GetValue()));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Render_OnlyDigitalBlockWithoutHeadings_FinalizesEvenWithoutBookmarksOrPageNumbers()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-digital-signatures-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(source, """
                ```digital-signatures
                | Field | Reviewer |
                | --- | --- |
                | Signature | ... |
                ```
                """);
            var options = PdfTestFixtures.CreateOptions() with
            {
                MarkdownLayout = new() { DigitalSignatures = new() { BorderWidthPoints = 0 } }
            };
            CreateGenerator(options).GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using var pdf = new PdfDocument(new PdfReader(output));
            var form = PdfAcroForm.GetAcroForm(pdf, false);
            Assert.IsNotNull(form);
            var signature = form.GetAllFormFields().Single().Value;
            Assert.IsExactInstanceOfType<PdfSignatureFormField>(signature);
            Assert.AreEqual("Unknown_Reviewer_Signature", signature.GetFieldName().GetValue());
            var widget = signature.GetWidgets().Single();
            Assert.AreEqual(0f, widget.GetBorderStyle().GetAsNumber(PdfName.W).FloatValue());
            var characteristics = widget.GetAppearanceCharacteristics();
            Assert.IsNotNull(characteristics);
            Assert.IsFalse(characteristics.ContainsKey(PdfName.BG));
            Assert.IsFalse(characteristics.ContainsKey(PdfName.BC));
            Assert.IsNotNull(widget.GetAppearanceDictionary().GetAsStream(PdfName.N));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Render_ConfiguredDimensions_AffectWidgetRectangle()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-digital-signatures-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            File.WriteAllText(source, "```digital-signatures\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |\n```");
            var small = RenderRectangle(source, Path.Combine(directory.FullName, "small.pdf"), 50, 36);
            var large = RenderRectangle(source, Path.Combine(directory.FullName, "large.pdf"), 98, 75);

            Assert.IsGreaterThan(small.GetWidth(), large.GetWidth());
            Assert.IsGreaterThan(small.GetHeight(), large.GetHeight());
            Assert.AreEqual(36f, small.GetHeight(), 2f);
            Assert.AreEqual(75f, large.GetHeight(), 2f);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Render_InvalidDigitalBlockOrMissingWidget_PreservesExistingDestination(bool missingWidget)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-digital-signatures-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var markdown = missingWidget
                ? "```digital-signatures\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |\n```"
                : "```digital-signatures\n## Missing table\n```";
            File.WriteAllText(source, markdown);
            File.WriteAllText(output, "previous destination");
            var stylesheet = Path.Combine(directory.FullName, "layout.css");
            if (missingWidget)
                File.WriteAllText(stylesheet, "input { display: none !important; }");
            var options = PdfTestFixtures.CreateOptions() with
            {
                MarkdownLayout = new() { StylesheetPath = missingWidget ? stylesheet : null }
            };

            Assert.ThrowsExactly<InvalidDataException>(() =>
                CreateGenerator(options).GeneratePdfFromMarkdown(source, output, PageSize.A4));

            Assert.AreEqual("previous destination", File.ReadAllText(output));
            Assert.HasCount(missingWidget ? 3 : 2, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Rectangle RenderRectangle(string source, string destination, float width, float height)
    {
        var options = PdfTestFixtures.CreateOptions() with
        {
            MarkdownLayout = new()
            {
                DigitalSignatures = new() { WidthPercent = width, HeightPoints = height }
            }
        };
        CreateGenerator(options).GeneratePdfFromMarkdown(source, destination, PageSize.A4);
        using var pdf = new PdfDocument(new PdfReader(destination));
        var form = PdfAcroForm.GetAcroForm(pdf, false);
        Assert.IsNotNull(form);
        return form.GetAllFormFields().Single().Value.GetWidgets().Single().GetRectangle().ToRectangle();
    }

    private static PdfGenerator CreateGenerator(PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
            NullLogger<PdfGenerator>.Instance);
}
