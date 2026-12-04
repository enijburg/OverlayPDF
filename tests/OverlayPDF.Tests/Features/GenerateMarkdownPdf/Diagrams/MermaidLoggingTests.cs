using Microsoft.Extensions.Logging;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class MermaidLoggingTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Mermaid_UnsupportedDiagram_ReportsWarningWithoutChangingFallback(bool enabled)
    {
        var logger = new RecordingLogger<MermaidRenderer>(enabled);
        var renderer = new MermaidRenderer(logger);

        Assert.AreEqual("<pre>sequenceDiagram\nA-&gt;&gt;B: &lt;unsafe&gt;</pre>",
            renderer.RenderToSvg("sequenceDiagram\nA->>B: <unsafe>"));

        if (enabled)
        {
            var entry = logger.Entries.Single();
            Assert.AreEqual(LogLevel.Warning, entry.Level);
            Assert.Contains("Unsupported Mermaid diagram type", entry.Message);
        }
        else
        {
            Assert.IsEmpty(logger.Entries);
        }
    }
}
