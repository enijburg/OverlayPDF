using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Annot;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Signatures;

[TestClass]
public sealed class DigitalSignatureFinalizerTests
{
    [TestMethod]
    [DataRow(100f, 100f, 80f, 50f, 1f, true)]
    [DataRow(float.NaN, 100f, 80f, 50f, 1f, false)]
    [DataRow(100f, float.PositiveInfinity, 80f, 50f, 1f, false)]
    [DataRow(100f, 100f, float.NaN, 50f, 1f, false)]
    [DataRow(100f, 100f, 80f, float.PositiveInfinity, 1f, false)]
    [DataRow(100f, 100f, 0f, 50f, 0f, false)]
    [DataRow(100f, 100f, 10f, 50f, 5f, false)]
    [DataRow(100f, 100f, 80f, 0f, 0f, false)]
    [DataRow(100f, 100f, 80f, 10f, 5f, false)]
    [DataRow(-1f, 100f, 80f, 50f, 1f, false)]
    [DataRow(100f, -1f, 80f, 50f, 1f, false)]
    [DataRow(550f, 100f, 80f, 50f, 1f, false)]
    [DataRow(100f, 810f, 80f, 50f, 1f, false)]
    public void FitsPage_RequiresVisibleUsableWidget(float x, float y, float width, float height, float border, bool expected)
    {
        Assert.AreEqual(expected, DigitalSignatureFieldFinalizer.FitsPage(
            new Rectangle(x, y, width, height), PageSize.A4, border));
    }

    [TestMethod]
    public void Apply_NoRequestedFields_LeavesDocumentWithoutAcroForm()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        document.AddNewPage();
        DigitalSignatureFieldFinalizer.Apply(document, [], new(), CancellationToken.None);
        Assert.IsNull(PdfAcroForm.GetAcroForm(document, false));
    }

    [TestMethod]
    [DataRow("no-form")]
    [DataRow("missing")]
    [DataRow("wrong-type")]
    [DataRow("populated")]
    [DataRow("multiple-widgets")]
    [DataRow("outside-page")]
    public void Apply_InvalidPlaceholders_AreRejected(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-digital-finalizer-");
        try
        {
            var path = Path.Combine(directory.FullName, "source.pdf");
            var target = Path.Combine(directory.FullName, "target.pdf");
            using (var document = new PdfDocument(new PdfWriter(path)))
            {
                var page = document.AddNewPage(PageSize.A4);
                if (scenario != "no-form")
                {
                    var form = PdfAcroForm.GetAcroForm(document, true);
                    if (scenario == "wrong-type")
                    {
                        var signature = new SignatureFormFieldBuilder(document, "requested")
                            .SetWidgetRectangle(new Rectangle(100, 100, 80, 50)).SetPage(page).CreateSignature();
                        form.AddField(signature, page);
                    }
                    else
                    {
                        var rectangle = scenario == "outside-page"
                            ? new Rectangle(600, 100, 80, 50)
                            : new Rectangle(100, 100, 80, 50);
                        var field = new TextFormFieldBuilder(document, scenario == "missing" ? "unrelated" : "requested")
                            .SetWidgetRectangle(rectangle).SetPage(page).CreateText();
                        if (scenario == "populated")
                            field.SetValue("Existing text");
                        if (scenario == "multiple-widgets")
                        {
                            PdfWidgetAnnotation second = new(new Rectangle(100, 200, 80, 50));
                            second.SetPage(page);
                            field.AddKid(second);
                        }

                        form.AddField(field, page);
                    }
                }
            }

            using var pdf = new PdfDocument(new PdfReader(path), new PdfWriter(target));
            Assert.ThrowsExactly<InvalidDataException>(() =>
                DigitalSignatureFieldFinalizer.Apply(pdf, ["requested"], new(), CancellationToken.None));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Apply_PreCancelled_DoesNotModifyDocument()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        document.AddNewPage();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            DigitalSignatureFieldFinalizer.Apply(document, ["requested"], new(), cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsNull(PdfAcroForm.GetAcroForm(document, false));
    }
}
