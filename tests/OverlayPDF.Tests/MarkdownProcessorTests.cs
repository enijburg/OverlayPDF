using Microsoft.VisualStudio.TestTools.UnitTesting;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests;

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

    private static MarkdownProcessor CreateProcessor()
    {
        var timelineRenderer = new TimelineRenderer();
        var signatureBlockRenderer = new SignatureBlockRenderer();
        var flowchartRenderer = new FlowchartRenderer();
        var mermaidRenderer = new MermaidRenderer(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MermaidRenderer>.Instance, flowchartRenderer);
        return new MarkdownProcessor(timelineRenderer, signatureBlockRenderer, mermaidRenderer);
    }
}
