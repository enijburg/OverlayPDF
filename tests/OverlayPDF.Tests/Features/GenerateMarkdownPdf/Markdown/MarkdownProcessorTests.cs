using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Markdown;

/// <summary>
/// Tests for <see cref="MarkdownProcessor"/>.
/// </summary>
[TestClass]
public sealed class MarkdownProcessorTests
{
    [TestMethod]
    public void ProcessMarkdown_EmptyInput_ReturnsEmpty()
    {
        Assert.IsEmpty(CreateProcessor().ProcessMarkdown(string.Empty));
    }

    [TestMethod]
    public void ProcessMarkdown_OrdinaryText_PreservesText()
    {
        Assert.AreEqual("Ordinary text", CreateProcessor().ProcessMarkdown("Ordinary text"));
    }

    [TestMethod]
    public void ProcessMarkdown_ExplicitPageBreak_ProducesPageBreakMarkup()
    {
        var result = CreateProcessor().ProcessMarkdown("Before\n----\nAfter");
        Assert.Contains("page-break-after: always;", result);
    }

    [TestMethod]
    [DataRow("A → B, €50, 😀, 𝄞")]
    [DataRow("`x ≤ y 😀` and [link](https://example.com/é?q=€)")]
    public void ProcessMarkdown_Unicode_PreservesSourceText(string markdown)
    {
        Assert.AreEqual(markdown, CreateProcessor().ProcessMarkdown(markdown));
    }

    private static MarkdownProcessor CreateProcessor()
    {
        var mermaidRenderer = new MermaidRenderer(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MermaidRenderer>.Instance);
        return new MarkdownProcessor(mermaidRenderer);
    }
}
