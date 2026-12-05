using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Navigation;
using OverlayPDF.Composition;

namespace OverlayPDF.Tests.Features.ComposeDocuments;

[TestClass]
public sealed class CompositionNavigationTests
{
    [TestMethod]
    public void NormalizeLocalLinks_ResolvesNamedAndDirectDestinationsAndPreservesUri()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        var first = document.AddNewPage();
        var second = document.AddNewPage();
        var fit = PdfExplicitDestination.CreateFit(second).GetPdfObject();
        document.AddNamedDestination("shared", fit);
        PdfLinkAnnotation named = new(new Rectangle(100, 100, 100, 20));
        named.SetDestination(new PdfName("shared"));
        first.AddAnnotation(named);
        PdfLinkAnnotation external = new(new Rectangle(100, 150, 100, 20));
        external.SetAction(PdfAction.CreateURI("https://example.com/"));
        first.AddAnnotation(external);

        CompositionNavigation.NormalizeLocalLinks(document, CancellationToken.None);

        Assert.AreEqual(2, CompositionNavigation.Resolve(document, named.GetPdfObject().Get(PdfName.Dest)).Page);
        Assert.AreEqual("https://example.com/", external.GetAction().GetAsString(PdfName.URI).ToUnicodeString());
    }

    [TestMethod]
    [DataRow("missing-name")]
    [DataRow("missing-string")]
    [DataRow("invalid-dictionary")]
    [DataRow("empty-array")]
    [DataRow("invalid-page")]
    public void Resolve_InvalidDestination_Fails(string scenario)
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        document.AddNewPage();
        PdfObject destination = scenario switch
        {
            "missing-name" => new PdfName("absent"),
            "missing-string" => new PdfString("absent"),
            "invalid-dictionary" => new PdfDictionary(),
            "empty-array" => new PdfArray(),
            _ => new PdfArray((IList<PdfObject>)[new PdfNumber(99), PdfName.Fit])
        };

        Assert.ThrowsExactly<InvalidDataException>(() => CompositionNavigation.Resolve(document, destination));
    }

    [TestMethod]
    public void ResolveAndRemap_LegacyPageIndexAndViewParameters_ArePreserved()
    {
        using MemoryStream sourceStream = new();
        using var source = new PdfDocument(new PdfWriter(sourceStream));
        source.AddNewPage();
        source.AddNewPage();
        PdfArray array = new((IList<PdfObject>)[new PdfNumber(1), PdfName.XYZ, new PdfNumber(120), new PdfNumber(500), PdfNull.PDF_NULL]);
        PdfDictionary dictionary = new();
        dictionary.Put(PdfName.D, array);
        using MemoryStream targetStream = new();
        using var target = new PdfDocument(new PdfWriter(targetStream));
        var page = target.AddNewPage();

        var resolved = CompositionNavigation.Resolve(source, dictionary);
        var remapped = CompositionNavigation.Remap(resolved.Array, page);

        Assert.AreEqual(2, resolved.Page);
        Assert.AreEqual(1, CompositionNavigation.Resolve(target, remapped).Page);
        Assert.AreEqual(PdfName.XYZ, remapped.GetAsName(1));
        Assert.AreEqual(120, remapped.GetAsNumber(2).IntValue());
        Assert.AreEqual(500, remapped.GetAsNumber(3).IntValue());
        Assert.IsInstanceOfType<PdfNull>(remapped.Get(4));

        array.Set(2, new PdfDictionary());
        Assert.ThrowsExactly<InvalidDataException>(() => CompositionNavigation.Remap(array, page));
    }

    [TestMethod]
    public void VerifyCopiedLinks_MissingLocalLink_Fails()
    {
        using MemoryStream sourceStream = new();
        using var source = new PdfDocument(new PdfWriter(sourceStream));
        var page = source.AddNewPage();
        var next = source.AddNewPage();
        page.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 100, 80, 20))
            .SetDestination(PdfExplicitDestination.CreateFit(next)));
        using MemoryStream targetStream = new();
        using var target = new PdfDocument(new PdfWriter(targetStream));
        target.AddNewPage();
        target.AddNewPage();

        Assert.ThrowsExactly<InvalidDataException>(() =>
            CompositionNavigation.VerifyCopiedLinks(source, target, 0, CancellationToken.None));
    }

    [TestMethod]
    public void NormalizeLocalLinks_RejectsChainedActions()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        var page = document.AddNewPage();
        var action = PdfAction.CreateURI("https://example.com/");
        action.GetPdfObject().Put(PdfName.Next, PdfAction.CreateGoTo(PdfExplicitDestination.CreateFit(page)).GetPdfObject());
        page.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 100, 80, 20)).SetAction(action));

        Assert.ThrowsExactly<InvalidDataException>(() =>
            CompositionNavigation.NormalizeLocalLinks(document, CancellationToken.None));
    }
}
