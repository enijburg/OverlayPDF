using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Navigation;
using OverlayPDF.Composition;

namespace OverlayPDF.Tests.Features.ComposeDocuments;

[TestClass]
public sealed class CompositionTableOfContentsTests
{
    [TestMethod]
    public void CollectEntries_UsesSourceOutlineDepthAndSkipsExternalTargets()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        var first = PdfExplicitDestination.CreateFit(document.AddNewPage());
        var second = PdfExplicitDestination.CreateFit(document.AddNewPage());
        CompositionOutline detail = new("A & B <detail>", 2, second, null, []);
        CompositionOutline section = new("Section", 1, first, null, [detail]);
        CompositionOutline external = new("External", null, null, "https://example.com/", []);
        CompositionOutline part = new("Part", 1, first, null, [section, external]);
        MarkdownStructureOptions structure = new()
        {
            TocMinimumHeadingLevel = 2,
            TocMaximumHeadingLevel = 2,
            TocTitle = "Contents & sections",
            TocPageNumbers = true
        };

        var entries = CompositionTableOfContents.CollectEntries([part], structure, CancellationToken.None);
        Assert.HasCount(2, entries);
        Assert.AreEqual("Part", entries[0].Title);
        Assert.AreEqual(detail.Title, entries[1].Title);
        var html = CompositionTableOfContents.BuildHtml(entries, structure, 10, 2, CancellationToken.None);
        Assert.Contains("Contents &amp; sections", html);
        Assert.Contains("A &amp; B &lt;detail&gt;", html);
        Assert.Contains(">12</td>", html);
        Assert.Contains(">13</td>", html);
        Assert.DoesNotContain("External", html);
        Assert.DoesNotContain(">Section</a>", html);

        var withoutNumbers = CompositionTableOfContents.BuildHtml(entries, structure with { TocPageNumbers = false },
            10, 2, CancellationToken.None);
        Assert.DoesNotContain(">12</td>", withoutNumbers);
    }

    [TestMethod]
    public void Stabilize_Reflow_UsesFinalPageCount()
    {
        Queue<int> counts = new([2, 2]);
        List<int> requested = [];

        var actual = CompositionTableOfContents.Stabilize(1, expected =>
        {
            requested.Add(expected);
            return counts.Dequeue();
        }, CancellationToken.None);

        Assert.AreEqual(2, actual);
        Assert.AreSequenceEqual<int>([1, 2], [.. requested]);
    }

    [TestMethod]
    public void Stabilize_UnstablePageCounts_FailsAfterThreePasses()
    {
        var calls = 0;
        Assert.ThrowsExactly<InvalidDataException>(() =>
            CompositionTableOfContents.Stabilize(1, expected =>
            {
                calls++;
                return expected + 1;
            }, CancellationToken.None));
        Assert.AreEqual(3, calls);
    }

    [TestMethod]
    public void Stabilize_CancelAfterRender_StopsWithoutAnotherPass()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            CompositionTableOfContents.Stabilize(1, expected =>
            {
                calls++;
                cancellation.Cancel();
                return expected + 1;
            }, cancellation.Token));
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("unexpected")]
    public void ReplaceMarkerLinks_MissingOrUnexpectedMarkers_FailClosed(string scenario)
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        var toc = document.AddNewPage();
        var destination = PdfExplicitDestination.CreateFit(document.AddNewPage());
        if (scenario == "unexpected")
            toc.AddAnnotation(new PdfLinkAnnotation(new Rectangle(100, 100, 80, 20))
                .SetAction(PdfAction.CreateURI("https://example.com/")));

        Assert.ThrowsExactly<InvalidDataException>(() =>
            CompositionTableOfContents.ReplaceMarkerLinks(document, 1, [new("Part", 0, 1, destination)], CancellationToken.None));
    }
}
