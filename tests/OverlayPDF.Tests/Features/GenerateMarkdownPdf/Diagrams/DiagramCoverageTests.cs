using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class DiagramCoverageTests
{
    [TestMethod]
    [DataRow("A(Rounded)", "rect", "Rounded")]
    [DataRow("A([Stadium])", "rect", "Stadium")]
    [DataRow("A((Circle))", "circle", "Circle")]
    [DataRow("A[[Subroutine]]", "rect", "Subroutine")]
    [DataRow("A{{Hexagon}}", "polygon", "Hexagon")]
    [DataRow("A>Asymmetric]", "polygon", "Asymmetric")]
    public void RenderFlowchart_SupportedShape_RendersStyledNodeAndLabel(string node, string tag, string label)
    {
        var result = FlowchartRenderer.RenderToSvg($"flowchart LR\n{node}\nstyle A stroke:#123456");
        var svg = XDocument.Parse(result);
        XNamespace ns = "http://www.w3.org/2000/svg";

        var shape = svg.Descendants(ns + tag).Single(element => (string?)element.Attribute("stroke") == "#123456");
        Assert.IsNotNull(shape);
        Assert.Contains(element => element.Value == label, svg.Descendants(ns + "text"));
    }

    [TestMethod]
    [DataRow("RL", "x")]
    [DataRow("BT", "y")]
    public void RenderFlowchart_ReversedDirection_ReversesNodePositions(string direction, string axis)
    {
        var svg = XDocument.Parse(FlowchartRenderer.RenderToSvg($"flowchart {direction}\nA[Start] --> B[End]"));
        XNamespace ns = "http://www.w3.org/2000/svg";
        var start = svg.Descendants(ns + "text").Single(element => element.Value == "Start");
        var end = svg.Descendants(ns + "text").Single(element => element.Value == "End");

        Assert.IsGreaterThan(ReadPosition(end, axis), ReadPosition(start, axis));
    }

    [TestMethod]
    public void RenderMermaid_EmptyDefinition_ReturnsEmpty()
    {
        var renderer = new MermaidRenderer(NullLogger<MermaidRenderer>.Instance);
        Assert.IsEmpty(renderer.RenderToSvg(" \n\t"));
    }

    [TestMethod]
    public void RenderMermaid_Flowchart_RendersSvg()
    {
        var renderer = new MermaidRenderer(NullLogger<MermaidRenderer>.Instance);
        var svg = XDocument.Parse(renderer.RenderToSvg("flowchart LR\nA[Start] --> B[End]"));

        Assert.AreEqual("svg", svg.Root?.Name.LocalName);
        Assert.Contains("Start", svg.ToString());
        Assert.Contains("End", svg.ToString());
    }

    [TestMethod]
    public void RenderMermaid_UnsupportedDiagram_ReturnsEscapedFallback()
    {
        var renderer = new MermaidRenderer(NullLogger<MermaidRenderer>.Instance);
        const string definition = "sequenceDiagram\nA->>B: <unsafe> & text";

        Assert.AreEqual("<pre>sequenceDiagram\nA-&gt;&gt;B: &lt;unsafe&gt; &amp; text</pre>", renderer.RenderToSvg(definition));
    }

    [TestMethod]
    public void ProcessMarkdown_TimelineFence_RendersInlineSvg()
    {
        var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
        var result = processor.ProcessMarkdown("""
            Before

            ```timeline
            title Delivery
            section Planning
                Review :review, 2025-01-01, 2d
            ```

            After
            """);

        Assert.Contains("Before", result);
        Assert.Contains("<svg", result);
        Assert.Contains("Delivery", result);
        Assert.Contains("Review", result);
        Assert.Contains("After", result);
        Assert.DoesNotContain("```timeline", result);
    }

    [TestMethod]
    public void ProcessMarkdown_MermaidFence_RendersInlineSvg()
    {
        var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
        var result = processor.ProcessMarkdown("""
            ```mermaid
            flowchart LR
                A[Start] --> B[Finish]
            ```
            """);

        Assert.Contains("<svg", result);
        Assert.Contains("Start", result);
        Assert.Contains("Finish", result);
        Assert.DoesNotContain("```mermaid", result);
    }

    [TestMethod]
    public void ProcessMarkdown_UnsupportedMermaidFence_UsesEscapedFallback()
    {
        var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
        var result = processor.ProcessMarkdown("```mermaid\nsequenceDiagram\nA->>B: <unsafe>\n```");

        Assert.Contains("<pre>", result);
        Assert.Contains("&lt;unsafe&gt;", result);
        Assert.DoesNotContain("<unsafe>", result);
        Assert.DoesNotContain("```mermaid", result);
    }

    private static double ReadPosition(XElement element, string axis) =>
        double.Parse(element.Attribute(axis)?.Value ?? throw new InvalidDataException($"Missing SVG coordinate '{axis}'."), CultureInfo.InvariantCulture);
}
