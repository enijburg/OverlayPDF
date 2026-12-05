using System.Globalization;
using System.Xml.Linq;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class TimelineRobustnessTests
{
    [TestMethod]
    [DataRow("1000d")]
    [DataRow("3650d")]
    [DataRow("0.5d")]
    [DataRow("6h")]
    public void GenerateTimeline_TaskBarsRemainInsideTimelineViewport(string duration)
    {
        var timeline = $"section Work\nFirst :t1, 2025-01-01, {duration}\nSecond :t2, 2025-01-02, {duration}";
        var xml = XDocument.Parse(TimelineRenderer.GenerateTimelineSvg(timeline));
        XNamespace ns = "http://www.w3.org/2000/svg";
        var bars = xml.Descendants(ns + "rect").ToArray();

        Assert.HasCount(2, bars);
        foreach (var bar in bars)
        {
            var x = double.Parse((string?)bar.Attribute("x") ?? throw new InvalidDataException(), CultureInfo.InvariantCulture);
            var width = double.Parse((string?)bar.Attribute("width") ?? throw new InvalidDataException(), CultureInfo.InvariantCulture);
            Assert.IsGreaterThanOrEqualTo(200.0, x);
            Assert.IsGreaterThan(0.0, width);
            Assert.IsLessThanOrEqualTo(880.001, x + width);
        }
    }

    [TestMethod]
    [DataRow("-5d")]
    [DataRow("0d")]
    [DataRow("0h")]
    [DataRow("5weeks")]
    [DataRow("invalid")]
    [DataRow("NaN")]
    [DataRow("1.2.3d")]
    [DataRow("999999999999999999999999999999999d")]
    public void GenerateTimeline_InvalidDuration_DoesNotRemoveValidTasks(string duration)
    {
        var timeline = $"section Work\nInvalid task :bad, 2025-01-01, {duration}\nValid task :good, 2025-01-02, 2d";

        var svg = TimelineRenderer.GenerateTimelineSvg(timeline);

        Assert.Contains("Valid task", svg);
        Assert.DoesNotContain("Invalid task", svg);
        Assert.Contains("<svg", svg);
    }

    [TestMethod]
    public void GenerateTimeline_UnrepresentableEndDate_SkipsOnlyInvalidTask()
    {
        const string timeline = """
            section Work
            Beyond date range :bad, 9999-12-30, 20d
            Last representable day :good, 9999-12-30, 1d
            """;

        var svg = TimelineRenderer.GenerateTimelineSvg(timeline);

        Assert.Contains("Last representable day", svg);
        Assert.DoesNotContain("Beyond date range", svg);
        Assert.IsNotNull(XDocument.Parse(svg).Root);
    }

    [TestMethod]
    public void GenerateTimeline_AtEndOfDateRange_DoesNotOverflowAxisTicks()
    {
        const string timeline = """
            section Work
            Final hours :good, 9999-12-31, 6h
            """;

        var svg = TimelineRenderer.GenerateTimelineSvg(timeline);

        Assert.Contains("Final hours", svg);
        Assert.IsNotNull(XDocument.Parse(svg).Root);
    }

    [TestMethod]
    public void GenerateTimeline_FractionalRange_DoesNotPlaceTicksOutsideViewport()
    {
        const string timeline = """
            section Work
            First :t1, 2025-01-01, 1d
            Second :t2, 2025-01-02, 1.5d
            """;
        var xml = XDocument.Parse(TimelineRenderer.GenerateTimelineSvg(timeline));
        XNamespace ns = "http://www.w3.org/2000/svg";

        foreach (var line in xml.Descendants(ns + "line"))
        {
            var x = double.Parse((string?)line.Attribute("x1") ?? throw new InvalidDataException(), CultureInfo.InvariantCulture);
            Assert.IsLessThanOrEqualTo(680.001, x);
        }
    }
}
