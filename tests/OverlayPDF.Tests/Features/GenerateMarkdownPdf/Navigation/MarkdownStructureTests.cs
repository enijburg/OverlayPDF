using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Syntax;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Navigation;

[TestClass]
public sealed class MarkdownStructureTests
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UseAdvancedExtensions()
        .Build();

    [TestMethod]
    public void Validate_RejectsInvalidStructureOptions()
    {
        MarkdownStructureOptions defaults = new();
        MarkdownStructureOptions[] invalid =
        [
            defaults with { TocMinimumHeadingLevel = 0 },
            defaults with { TocMinimumHeadingLevel = 7 },
            defaults with { TocMaximumHeadingLevel = 0 },
            defaults with { TocMaximumHeadingLevel = 7 },
            defaults with { TocMinimumHeadingLevel = 4, TocMaximumHeadingLevel = 3 },
            defaults with { TocPlacement = (TableOfContentsPlacement)999 },
            defaults with { TocTitle = " " }
        ];

        defaults.Validate();
        foreach (var options in invalid)
            Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    public void Apply_Disabled_PreservesExistingHtmlAndLiteralDirective()
    {
        const string markdown = "# Cover\n\n```toc\n```\n\n[reference](xref:cover)";
        var document = Parse(markdown);
        var original = document.ToHtml(Pipeline);

        Assert.IsNull(Apply(document, new()));
        Assert.AreEqual(original, document.ToHtml(Pipeline));
    }

    [TestMethod]
    [DataRow(TableOfContentsPlacement.Beginning)]
    [DataRow(TableOfContentsPlacement.AfterFirstHeading)]
    [DataRow(TableOfContentsPlacement.Placeholder)]
    public void Apply_InsertsTocAtSelectedLocationAndFiltersHeadingLevels(TableOfContentsPlacement placement)
    {
        var marker = placement == TableOfContentsPlacement.Placeholder ? "\n\n```toc\n```" : string.Empty;
        var document = Parse("# Cover\n\nCover text." + marker + "\n\n## Chapter\n\n### Detail\n\n#### Excluded");
        var toc = Apply(document, new()
        {
            GenerateTableOfContents = true,
            TocMinimumHeadingLevel = 2,
            TocMaximumHeadingLevel = 3,
            TocPlacement = placement,
            TocTitle = "A & B <Contents>"
        });

        Assert.IsNotNull(toc);
        var html = document.ToHtml(Pipeline);
        var tocHtml = toc.Block.Lines.ToString();
        Assert.Contains("A &amp; B &lt;Contents&gt;", tocHtml);
        Assert.Contains("href=\"#chapter\">Chapter</a>", tocHtml);
        Assert.Contains("href=\"#detail\">Detail</a>", tocHtml);
        Assert.Contains("margin-left:12pt", tocHtml);
        Assert.DoesNotContain("href=\"#cover\"", tocHtml);
        Assert.DoesNotContain("href=\"#excluded\"", tocHtml);
        Assert.DoesNotContain("language-toc", html);
        Assert.HasCount(4, PdfGenerator.ExtractHeadings(document, CancellationToken.None));

        var tocIndex = html.IndexOf("class=\"overlaypdf-toc\"", StringComparison.Ordinal);
        var headingIndex = html.IndexOf("id=\"cover\"", StringComparison.Ordinal);
        var coverTextIndex = html.IndexOf("Cover text.", StringComparison.Ordinal);
        var chapterIndex = html.IndexOf("id=\"chapter\"", StringComparison.Ordinal);
        Assert.IsLessThan(chapterIndex, tocIndex);
        if (placement == TableOfContentsPlacement.Beginning)
            Assert.IsLessThan(headingIndex, tocIndex);
        else if (placement == TableOfContentsPlacement.AfterFirstHeading)
        {
            Assert.IsGreaterThan(headingIndex, tocIndex);
            Assert.IsLessThan(coverTextIndex, tocIndex);
        }
        else
            Assert.IsGreaterThan(coverTextIndex, tocIndex);
    }

    [TestMethod]
    [DataRow(TableOfContentsPlacement.Beginning)]
    [DataRow(TableOfContentsPlacement.AfterFirstHeading)]
    [DataRow(TableOfContentsPlacement.Placeholder)]
    public void Apply_NoEligibleHeadings_OmitsToc(TableOfContentsPlacement placement)
    {
        var markdown = placement == TableOfContentsPlacement.Placeholder
            ? "Body text.\n\n```toc\n```"
            : "Body text.";
        var document = Parse(markdown);
        Assert.IsNull(Apply(document, new() { GenerateTableOfContents = true, TocPlacement = placement }));
        var html = document.ToHtml(Pipeline);
        Assert.DoesNotContain("overlaypdf-toc", html);
        Assert.DoesNotContain("language-toc", html);
        Assert.Contains("Body text.", html);
    }

    [TestMethod]
    [DataRow("# Cover")]
    [DataRow("# Cover\n\n```toc\n```\n\n```toc\n```")]
    [DataRow("# Cover\n\n```toc\nNot empty\n```")]
    [DataRow("# Cover\n\n```toc arguments\n```")]
    [DataRow("# Cover\n\n```toc")]
    [DataRow("# Cover\n\n> ```toc\n> ```")]
    public void Apply_PlaceholderRequiresExactlyOneCompleteEmptyTopLevelFence(string markdown)
    {
        var document = Parse(markdown);
        Assert.ThrowsExactly<InvalidDataException>(() => Apply(document, new()
        {
            GenerateTableOfContents = true,
            TocPlacement = TableOfContentsPlacement.Placeholder
        }));
    }

    [TestMethod]
    public void Apply_ResolvesCrossReferencesToNumberedTitlesWithoutChangingIdsOrLiteralCode()
    {
        const string markdown = """
            # Cover

            See [reference](xref:chapter) and [manual](#chapter).
            Also `[reference](xref:missing)`.

            <div>
            [literal](xref:missing)
            </div>

            ## Chapter

            ## Chapter

            See [second](xref:chapter-1).

            ```markdown
            [literal](xref:missing)
            ```
            """;
        var document = Parse(markdown);
        PdfGenerator.ApplyLayoutToMarkdown(document, new() { NumberHeadings = true }, CancellationToken.None);

        Assert.IsNull(Apply(document, new() { EnableCrossReferences = true }));
        var html = document.ToHtml(Pipeline);
        Assert.Contains("id=\"chapter\">1.1 Chapter", html);
        Assert.Contains("id=\"chapter-1\">1.2 Chapter", html);
        Assert.Contains("href=\"#chapter\">1.1 Chapter</a>", html);
        Assert.Contains("href=\"#chapter-1\">1.2 Chapter</a>", html);
        Assert.Contains("href=\"#chapter\">manual</a>", html);
        Assert.Contains("[reference](xref:missing)", html);
        Assert.Contains("[literal](xref:missing)", html);
        Assert.DoesNotContain("overlaypdf-toc", html);
    }

    [TestMethod]
    [DataRow("# Cover\n\n[reference](xref:missing)")]
    [DataRow("# Cover\n\n[reference](xref:)")]
    [DataRow("# Cover\n\n## [reference](xref:cover)")]
    public void Apply_InvalidCrossReference_Fails(string markdown)
    {
        var document = Parse(markdown);
        Assert.ThrowsExactly<InvalidDataException>(() => Apply(document, new() { EnableCrossReferences = true }));
    }

    [TestMethod]
    public void Apply_DuplicateHeadingIds_FailsInsteadOfChoosingAnAmbiguousTarget()
    {
        var document = Parse("# First\n\n# Second");
        Assert.ThrowsExactly<InvalidDataException>(() =>
            MarkdownDocumentStructure.Apply(document, [(1, "First", "same"), (1, "Second", "same")],
                new() { GenerateTableOfContents = true }, CancellationToken.None));
    }

    [TestMethod]
    public void Apply_PreCancelled_DoesNotMutateDocument()
    {
        var document = Parse("# Cover");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var before = document.ToHtml(Pipeline);

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            MarkdownDocumentStructure.Apply(document, PdfGenerator.ExtractHeadings(document, CancellationToken.None),
                new() { GenerateTableOfContents = true }, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.AreEqual(before, document.ToHtml(Pipeline));
    }

    [TestMethod]
    public void Update_EscapesMarkupAndReplacesOnlyPageNumbers()
    {
        MarkdownTableOfContents toc = new([(2, "A < B & C", "a\"b"), (3, "Second", "second")],
            new() { TocPageNumbers = true, TocPageBreakAfter = true, TocMinimumHeadingLevel = 2 });

        toc.Update(null, CancellationToken.None);
        Assert.Contains(">8888888888</td>", toc.Block.Lines.ToString());
        toc.Update([12, 123], CancellationToken.None);
        var html = toc.Block.Lines.ToString();
        Assert.Contains("href=\"#a&quot;b\">A &lt; B &amp; C</a>", html);
        Assert.Contains(">12</td>", html);
        Assert.Contains(">123</td>", html);
        Assert.Contains("page-break-after: always;", html);
        Assert.DoesNotContain("8888888888", html);
    }

    [TestMethod]
    public void StabilizePageNumbers_Reflow_UsesFinalPageMapping()
    {
        Queue<long[]> mappings = new([[1, 2], [1, 3], [1, 3]]);
        List<long[]> rendered = [];

        MarkdownTableOfContents.StabilizePageNumbers(mappings.Dequeue, rendered.Add, CancellationToken.None);

        Assert.HasCount(2, rendered);
        Assert.AreSequenceEqual<long>([1, 2], rendered[0]);
        Assert.AreSequenceEqual<long>([1, 3], rendered[1]);
        Assert.IsEmpty(mappings);
    }

    [TestMethod]
    public void StabilizePageNumbers_NonConvergingPagination_FailsAtBound()
    {
        var reads = 0;
        var renders = 0;
        Assert.ThrowsExactly<InvalidDataException>(() =>
            MarkdownTableOfContents.StabilizePageNumbers(() => [++reads], _ => renders++, CancellationToken.None));
        Assert.AreEqual(4, reads);
        Assert.AreEqual(3, renders);
    }

    [TestMethod]
    public void StabilizePageNumbers_CancellationAfterRender_DoesNotReadOrRenderAgain()
    {
        using var cancellation = new CancellationTokenSource();
        var reads = 0;
        var renders = 0;
        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            MarkdownTableOfContents.StabilizePageNumbers(() => [++reads], _ =>
            {
                renders++;
                cancellation.Cancel();
            }, cancellation.Token));
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.AreEqual(1, reads);
        Assert.AreEqual(1, renders);
    }

    private static MarkdownDocument Parse(string source) => Markdig.Markdown.Parse(source, Pipeline);

    private static MarkdownTableOfContents? Apply(MarkdownDocument document, MarkdownStructureOptions options) =>
        MarkdownDocumentStructure.Apply(document, PdfGenerator.ExtractHeadings(document, CancellationToken.None),
            options, CancellationToken.None);
}
