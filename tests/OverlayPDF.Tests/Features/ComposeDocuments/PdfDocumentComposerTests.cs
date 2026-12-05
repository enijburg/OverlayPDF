using iText.Forms;
using iText.Forms.Fields;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Navigation;
using iText.Signatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Composition;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.ComposeDocuments;

[TestClass]
public sealed class PdfDocumentComposerTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Compose_MixedDocuments_PreserveFormsNavigationOrderAndGlobalDecoration(bool withStationery, bool withToc)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-composition-");
        try
        {
            var markdown = Path.Combine(directory.FullName, "first.md");
            var pdf = Path.Combine(directory.FullName, "second.pdf");
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(markdown, """
                # Overview

                See [details](#details).

                ----

                ## Details

                ```digital-signatures
                ## Review

                | Field | Reviewer |
                | --- | --- |
                | Name | ... |
                | Signature | ... |
                ```
                """);
            CreateExistingPdf(pdf);
            var originalMarkdown = File.ReadAllBytes(markdown);
            var originalPdf = File.ReadAllBytes(pdf);

            StationeryTemplates? stationery = null;
            if (withStationery)
            {
                var first = Path.Combine(directory.FullName, "first-template.pdf");
                var continuation = Path.Combine(directory.FullName, "continuation-template.pdf");
                CreateTextPdf(first, "FIRST STATIONERY");
                CreateTextPdf(continuation, "CONT STATIONERY");
                stationery = new(DocumentPath.Create(first), DocumentPath.Create(continuation));
            }

            var options = PdfTestFixtures.CreateOptions() with
            {
                AddPageNumbers = true,
                NumberFirstPage = true,
                PageNumberStart = 10,
                PageNumberFormat = "Page {page} of {total}",
                MarkdownLayout = new()
                {
                    Structure = new()
                    {
                        GenerateTableOfContents = withToc,
                        TocTitle = "Master contents",
                        TocPageNumbers = withToc
                    }
                }
            };
            var command = new ComposeDocumentsCommand([DocumentInput.Create(markdown), DocumentInput.Create(pdf)],
                PdfOutput.Create(output), stationery);
            CreateComposer(options).Compose(command, CancellationToken.None);

            Assert.AreSequenceEqual(originalMarkdown, File.ReadAllBytes(markdown));
            Assert.AreSequenceEqual(originalPdf, File.ReadAllBytes(pdf));

            using var document = new PdfDocument(new PdfReader(output));
            var offset = withToc ? 1 : 0;
            var total = offset + 4;
            Assert.AreEqual(total, document.GetNumberOfPages());
            Assert.Contains("Overview", Text(document, offset + 1));
            Assert.Contains("Details", Text(document, offset + 2));
            Assert.Contains("Original PDF first", Text(document, offset + 3));
            Assert.Contains("Original PDF second", Text(document, offset + 4));
            for (var page = 1; page <= total; page++)
            {
                var text = Text(document, page);
                Assert.Contains(FormattableString.Invariant($"Page {9 + page} of {total}"), text);
                if (withStationery)
                {
                    Assert.Contains(page == 1 ? "FIRST STATIONERY" : "CONT STATIONERY", text);
                    Assert.DoesNotContain(page == 1 ? "CONT STATIONERY" : "FIRST STATIONERY", text);
                }
            }

            if (withToc)
            {
                var text = string.Join(" ", Text(document, 1).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                Assert.Contains("Master contents", text);
                Assert.Contains("first 11", text);
                Assert.Contains("second 13", text);
                var destinations = LocalLinkPages(document, 1);
                Assert.Contains(2, destinations);
                Assert.Contains(3, destinations);
                Assert.Contains(4, destinations);
                Assert.Contains(5, destinations);
            }

            Assert.Contains(offset + 2, LocalLinkPages(document, offset + 1));
            Assert.Contains(offset + 4, LocalLinkPages(document, offset + 3));
            Assert.Contains("https://example.com/", document.GetPage(offset + 3).GetAnnotations().OfType<PdfLinkAnnotation>()
                .Select(link => link.GetAction()?.GetAsString(PdfName.URI)?.ToUnicodeString()));

            var named = document.GetCatalog().GetNameTree(PdfName.Dests).GetNames();
            Assert.AreEqual(offset + 2, CompositionNavigation.Resolve(document,
                named.Single(entry => entry.Key.ToUnicodeString() == "part1_details").Value).Page);
            Assert.AreEqual(offset + 4, CompositionNavigation.Resolve(document,
                named.Single(entry => entry.Key.ToUnicodeString() == "part2_details").Value).Page);

            var outlines = document.GetOutlines(false).GetAllChildren();
            Assert.HasCount(2, outlines);
            Assert.AreEqual("first", outlines[0].GetTitle());
            Assert.AreEqual("Overview", outlines[0].GetAllChildren().Single().GetTitle());
            Assert.AreEqual("second", outlines[1].GetTitle());
            Assert.AreEqual("PDF details", outlines[1].GetAllChildren().Single().GetTitle());
            Assert.AreEqual(offset + 4, CompositionNavigation.Resolve(document,
                outlines[1].GetAllChildren().Single().GetDestination().GetPdfObject()).Page);

            var form = PdfAcroForm.GetAcroForm(document, false);
            Assert.IsNotNull(form);
            var fields = form.GetAllFormFields();
            Assert.HasCount(4, fields);
            Assert.AreEqual("Existing value", fields["part2_Review_Reviewer_Name"].GetValueAsString());
            Assert.AreEqual(string.Empty, fields["part1_Review_Reviewer_Name"].GetValueAsString());
            for (var part = 1; part <= 2; part++)
            {
                var field = fields[FormattableString.Invariant($"part{part}_Review_Reviewer_Signature")];
                Assert.IsExactInstanceOfType<PdfSignatureFormField>(field);
                Assert.IsFalse(field.GetPdfObject().ContainsKey(PdfName.V));
                var widget = field.GetWidgets().Single();
                Assert.AreEqual(offset + part * 2, document.GetPageNumber(widget.GetPage()));
                Assert.IsGreaterThan(0f, widget.GetRectangle().ToRectangle().GetHeight());
            }

            var signatures = new SignatureUtil(document);
            Assert.IsEmpty(signatures.GetSignatureNames());
            Assert.HasCount(2, signatures.GetBlankSignatureNames());
            Assert.AreEqual(PdfAcroForm.SIGNATURE_EXIST, form.GetSignatureFlags());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Compose_RepeatedPdfAndMixedGeometry_PreservesPageSizesAndIsolatesFieldNames()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-composition-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.pdf");
            var output = Path.Combine(directory.FullName, "result.pdf");
            using (var pdf = new PdfDocument(new PdfWriter(source)))
            {
                var page = pdf.AddNewPage(PageSize.LETTER);
                pdf.AddNewPage(PageSize.A4).SetRotation(90);
                var form = PdfAcroForm.GetAcroForm(pdf, true);
                form.AddField(new TextFormFieldBuilder(pdf, "Name").SetWidgetRectangle(new Rectangle(100, 100, 80, 20))
                    .SetPage(page).CreateText(), page);
                form.AddField(new TextFormFieldBuilder(pdf, "part1_Name").SetWidgetRectangle(new Rectangle(100, 150, 80, 20))
                    .SetPage(page).CreateText(), page);
            }

            var command = new ComposeDocumentsCommand([DocumentInput.Create(source), DocumentInput.Create(source)],
                PdfOutput.Create(output));
            CreateComposer(PdfTestFixtures.CreateOptions()).Compose(command, CancellationToken.None);
            using var document = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(4, document.GetNumberOfPages());
            Assert.AreEqual(612f, document.GetPage(1).GetPageSize().GetWidth());
            Assert.AreEqual(90, document.GetPage(2).GetRotation());
            Assert.AreEqual(612f, document.GetPage(3).GetPageSize().GetWidth());
            Assert.AreEqual(90, document.GetPage(4).GetRotation());
            var result = PdfAcroForm.GetAcroForm(document, false);
            Assert.IsNotNull(result);
            Assert.HasCount(4, result.GetAllFormFields());
            Assert.Contains("part1_Name", result.GetAllFormFields().Keys);
            Assert.Contains("part1_part1_Name", result.GetAllFormFields().Keys);
            Assert.Contains("part2_Name", result.GetAllFormFields().Keys);
            Assert.Contains("part2_part1_Name", result.GetAllFormFields().Keys);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("certified")]
    [DataRow("invalid-link")]
    [DataRow("incompatible-stationery")]
    [DataRow("invalid-pdf")]
    public void Compose_FailureInLaterInput_PreservesDestination(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-composition-");
        try
        {
            var first = Path.Combine(directory.FullName, "first.md");
            var second = Path.Combine(directory.FullName, "second.pdf");
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(first, "# First source");
            File.WriteAllText(output, "Previous output.");
            if (scenario == "invalid-pdf")
                File.WriteAllText(second, "Not a PDF.");
            else
            {
                using var pdf = new PdfDocument(new PdfWriter(second));
                var page = pdf.AddNewPage(scenario == "incompatible-stationery" ? PageSize.LETTER : PageSize.A4);
                if (scenario == "certified")
                {
                    var permissions = new PdfDictionary();
                    permissions.Put(PdfName.DocMDP, new PdfDictionary());
                    pdf.GetCatalog().GetPdfObject().Put(PdfName.Perms, permissions);
                }
                else if (scenario == "invalid-link")
                    page.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 100, 80, 20))
                        .SetAction(PdfAction.CreateGoTo("missing")));
            }

            StationeryTemplates? stationery = null;
            if (scenario == "incompatible-stationery")
            {
                var template = Path.Combine(directory.FullName, "template.pdf");
                PdfTestFixtures.CreatePdf(template, PageSize.A4);
                stationery = new(DocumentPath.Create(template), DocumentPath.Create(template));
            }

            var command = new ComposeDocumentsCommand([DocumentInput.Create(first), DocumentInput.Create(second)],
                PdfOutput.Create(output), stationery);
            var composer = CreateComposer(PdfTestFixtures.CreateOptions());
            if (scenario == "invalid-pdf")
                Assert.Throws<Exception>(() => composer.Compose(command, CancellationToken.None));
            else
                Assert.ThrowsExactly<InvalidDataException>(() => composer.Compose(command, CancellationToken.None));

            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Compose_PreCancelled_PreservesDestinationWithoutOpeningInputs()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-composition-");
        try
        {
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(output, "Previous output.");
            var command = new ComposeDocumentsCommand(
                [DocumentInput.Create(Path.Combine(directory.FullName, "missing.md")),
                    DocumentInput.Create(Path.Combine(directory.FullName, "missing.pdf"))],
                PdfOutput.Create(output));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                CreateComposer(PdfTestFixtures.CreateOptions()).Compose(command, cancellation.Token));

            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfDocumentComposer CreateComposer(PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
            NullLogger<PdfGenerator>.Instance);

    private static string Text(PdfDocument document, int page) => PdfTextExtractor.GetTextFromPage(document.GetPage(page));

    private static int[] LocalLinkPages(PdfDocument document, int page) =>
        [.. document.GetPage(page).GetAnnotations().OfType<PdfLinkAnnotation>()
            .Select(link => link.GetAction() is { } action && PdfName.GoTo.Equals(action.GetAsName(PdfName.S))
                ? action.Get(PdfName.D) : link.GetPdfObject().Get(PdfName.Dest))
            .OfType<PdfObject>().Select(destination => CompositionNavigation.Resolve(document, destination).Page)];

    private static void CreateExistingPdf(string path)
    {
        using var pdf = new PdfDocument(new PdfWriter(path));
        var first = pdf.AddNewPage(PageSize.A4);
        var second = pdf.AddNewPage(PageSize.A4);
        WriteText(first, "Original PDF first");
        WriteText(second, "Original PDF second");
        var destination = PdfExplicitDestination.CreateFit(second);
        pdf.AddNamedDestination("details", destination.GetPdfObject());
        first.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 500, 100, 20))
            .SetAction(PdfAction.CreateGoTo("details")));
        first.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 460, 100, 20))
            .SetAction(PdfAction.CreateURI("https://example.com/")));
        pdf.InitializeOutlines();
        pdf.GetOutlines(false).AddOutline("PDF details").AddDestination(new PdfStringDestination("details"));

        var form = PdfAcroForm.GetAcroForm(pdf, true);
        var name = new TextFormFieldBuilder(pdf, "Review_Reviewer_Name")
            .SetWidgetRectangle(new Rectangle(100, 250, 160, 20)).SetPage(second).CreateText();
        name.SetValue("Existing value");
        form.AddField(name, second);
        var signature = new SignatureFormFieldBuilder(pdf, "Review_Reviewer_Signature")
            .SetWidgetRectangle(new Rectangle(100, 150, 160, 75)).SetPage(second).CreateSignature();
        form.AddField(signature, second);
    }

    private static void CreateTextPdf(string path, string text)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        WriteText(document.AddNewPage(PageSize.A4), text);
    }

    private static void WriteText(PdfPage page, string text)
    {
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFontAndSize(PdfFontFactory.CreateFont(StandardFonts.HELVETICA), 10)
            .MoveText(60, 810).ShowText(text).EndText();
        canvas.Release();
    }
}
