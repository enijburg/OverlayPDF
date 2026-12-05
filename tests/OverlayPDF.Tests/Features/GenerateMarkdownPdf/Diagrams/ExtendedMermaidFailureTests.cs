using Microsoft.Extensions.Logging;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class ExtendedMermaidFailureTests
{
    [TestMethod]
    [DataRow("sequenceDiagram", "requires at least one participant")]
    [DataRow("sequenceDiagram\nparticipant A\nparticipant A", "already been declared")]
    [DataRow("sequenceDiagram\nA->>B: Hello\nparticipant C", "before the first message")]
    [DataRow("sequenceDiagram\nautonumber\nautonumber", "Specify autonumber once")]
    [DataRow("sequenceDiagram\nA->>B: Hello\nautonumber", "Specify autonumber once")]
    [DataRow("sequenceDiagram\nNote left of A,B: Note", "Only an over note")]
    [DataRow("sequenceDiagram\nA->>+B: Activation", "Unsupported sequence statement")]
    [DataRow("sequenceDiagram\nloop retry\nA->>B: Request\nend", "Unsupported sequence statement")]
    [DataRow("stateDiagram-v2\nstate Composite {", "Unsupported state diagram statement")]
    [DataRow("stateDiagram-v2\nstate A\nA: Duplicate", "already been declared")]
    [DataRow("stateDiagram-v2\ndirection XX\nstate A", "Unsupported diagram direction")]
    [DataRow("stateDiagram", "requires at least one node")]
    [DataRow("classDiagram\nclass A {\n+int X", "missing its closing brace")]
    [DataRow("classDiagram\nclass A {\nclass B {\n}\n}", "Unsupported class member")]
    [DataRow("classDiagram\nclass A label", "Unsupported class or ER declaration")]
    [DataRow("classDiagram\nnamespace Group {", "Unsupported class or ER diagram statement")]
    [DataRow("classDiagram\nA \"1234567890123\" --> B", "multiplicity labels")]
    [DataRow("erDiagram\nENTITY {\ninvalid\n}", "Unsupported class member or ER attribute")]
    [DataRow("erDiagram\nclass ENTITY", "Unsupported class or ER diagram statement")]
    [DataRow("erDiagram\nA nonsense B : invalid", "Unsupported class or ER declaration")]
    [DataRow("gantt", "requires at least one task")]
    [DataRow("gantt\ntitle One\ntitle Two", "title only once")]
    [DataRow("gantt\ndateFormat DD/MM/YYYY", "dateFormat YYYY-MM-DD")]
    [DataRow("gantt\ndateFormat YYYY-MM-DD\ndateFormat YYYY-MM-DD", "dateFormat YYYY-MM-DD")]
    [DataRow("gantt\naxisFormat %Q", "Unsupported Gantt axis format")]
    [DataRow("gantt\naxisFormat %m/%d\naxisFormat %m/%d", "axis format only once")]
    [DataRow("gantt\nexcludes weekends", "requires a label and dates")]
    [DataRow("gantt\nTask :done, done, 2025-01-01, 1d", "status cannot be repeated")]
    [DataRow("gantt\nTask :done, active, 2025-01-01, 1d", "cannot be both done and active")]
    [DataRow("gantt\nTask :2025-01-01", "optional ID")]
    [DataRow("gantt\nTask :invalid-id, 2025-01-01, 1d", "task ID must be unique")]
    [DataRow("gantt\nOne :a, 2025-01-01, 1d\nTwo :a, 2025-01-01, 1d", "task ID must be unique")]
    [DataRow("gantt\nTask :after missing, 1d", "previously declared task ID")]
    [DataRow("gantt\nTask :01/01/2025, 1d", "start dates must be ISO dates")]
    [DataRow("gantt\nTask :2025-01-01, 2h", "integer duration in days or weeks")]
    [DataRow("gantt\nTask :2025-01-01, 9999999999999999999d", "integer duration in days or weeks")]
    [DataRow("gantt\nTask :9999-12-31, 2d", "duration exceeds the supported date range")]
    [DataRow("gantt\nTask :2025-01-02, 2025-01-01", "positive duration")]
    [DataRow("gantt\nTask :2025-01-01, 0d", "positive duration")]
    [DataRow("gantt\nTask :milestone, 2025-01-01, 2d", "zero-day duration")]
    [DataRow("sequenceDiagram\nparticipant A as \" \"", "labels must contain")]
    [DataRow("sequenceDiagram\n%%{init: {}}%%\nA->>B: Text", "initialization directives")]
    [DataRow("sequenceDiagram\nA->>B: \u0001", "invalid XML characters")]
    public void Render_MalformedOrUnsupportedStatement_FallsBackEntireDiagramWithDiagnostic(string definition, string reason)
    {
        var logger = new RecordingLogger<MermaidRenderer>(true);
        var renderer = new MermaidRenderer(logger);

        var result = renderer.RenderToSvg(definition);

        Assert.AreEqual($"<pre>{System.Security.SecurityElement.Escape(definition)}</pre>", result);
        var entry = logger.Entries.Single();
        Assert.AreEqual(LogLevel.Warning, entry.Level);
        Assert.Contains(reason, entry.Message);
    }

    [TestMethod]
    [DataRow("characters", "65536 characters")]
    [DataRow("lines", "256 source lines")]
    [DataRow("line-length", "512 characters")]
    [DataRow("label", "between 1 and 160")]
    [DataRow("participants", "12 participants")]
    [DataRow("events", "64 messages")]
    [DataRow("nodes", "18 nodes")]
    [DataRow("relationships", "36 relationships")]
    [DataRow("members", "24 members")]
    [DataRow("tasks", "40 tasks")]
    [DataRow("scale", "minimum six-pixel label size")]
    public void Render_ResourceAndReadabilityLimits_FailClosed(string scenario, string reason)
    {
        var definition = scenario switch
        {
            "characters" => "sequenceDiagram\n%% " + new string('x', 65536),
            "lines" => "sequenceDiagram\n" + string.Join('\n', Enumerable.Repeat("%% comment", 256)),
            "line-length" => "sequenceDiagram\n%% " + new string('x', 513),
            "label" => "sequenceDiagram\nA->>B: " + new string('x', 161),
            "participants" => "sequenceDiagram\n" + string.Join('\n', Enumerable.Range(1, 13).Select(index => FormattableString.Invariant($"participant P{index}"))),
            "events" => "sequenceDiagram\n" + string.Join('\n', Enumerable.Repeat("A->>B: Message", 65)),
            "nodes" => "classDiagram\n" + string.Join('\n', Enumerable.Range(1, 19).Select(index => FormattableString.Invariant($"class N{index}"))),
            "relationships" => "classDiagram\n" + string.Join('\n', Enumerable.Repeat("A --> B", 37)),
            "members" => "classDiagram\nclass A {\n" + string.Join('\n', Enumerable.Repeat("+int member", 25)) + "\n}",
            "tasks" => "gantt\n" + string.Join('\n', Enumerable.Repeat("Task :2025-01-01, 1d", 41)),
            _ => "sequenceDiagram\nA->>B: A long message that requires a wide diagram"
        };
        MermaidDiagramOptions options = scenario == "scale"
            ? new() { MaximumWidthPixels = 100, MaximumHeightPixels = 100 }
            : new();
        var logger = new RecordingLogger<MermaidRenderer>(true);

        var result = new MermaidRenderer(logger).RenderToSvg(definition, options, CancellationToken.None);

        Assert.Contains("<pre>", result);
        Assert.Contains(reason, logger.Entries.Single().Message);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Render_InvalidSyntax_DoesNotIncludeSourceInDiagnostic(bool enabled)
    {
        var logger = new RecordingLogger<MermaidRenderer>(enabled);
        const string definition = "sequenceDiagram\nA->>+B: <private>";
        var result = new MermaidRenderer(logger).RenderToSvg(definition);

        Assert.Contains("&lt;private&gt;", result);
        Assert.DoesNotContain("<private>", result);
        if (enabled)
        {
            var entry = logger.Entries.Single();
            Assert.Contains("Line 2:", entry.Message);
            Assert.DoesNotContain("private", entry.Message);
        }
        else
            Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public void Render_CommentOnlyDefinition_FallsBackAsUnsupported()
    {
        var logger = new RecordingLogger<MermaidRenderer>(true);
        Assert.AreEqual("<pre>%% comment</pre>", new MermaidRenderer(logger).RenderToSvg("%% comment"));
        Assert.Contains("Unsupported Mermaid diagram type", logger.Entries.Single().Message);
    }

    [TestMethod]
    public void Render_PreCancelled_DoesNotFallbackOrLog()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var logger = new RecordingLogger<MermaidRenderer>(true);
        var renderer = new MermaidRenderer(logger);

        var error = Assert.ThrowsExactly<OperationCanceledException>(() =>
            renderer.RenderToSvg("sequenceDiagram\nA->>B: Hello", new(), cancellation.Token));

        Assert.AreEqual(cancellation.Token, error.CancellationToken);
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    [DataRow("pie\n\"Slice\": 1")]
    [DataRow("sequenceDiagram\nA->>+B: Activation")]
    public void Render_CancelDuringWarning_ThrowsInsteadOfReturningFallback(string definition)
    {
        using var cancellation = new CancellationTokenSource();
        var logger = new RecordingLogger<MermaidRenderer>(true, _ => cancellation.Cancel());
        var renderer = new MermaidRenderer(logger);

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            renderer.RenderToSvg(definition, new(), cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.HasCount(1, logger.Entries);
    }

    [TestMethod]
    public void Validate_ExtendedOptions_RejectInvalidDimensionsFontAndColours()
    {
        MermaidDiagramOptions defaults = new();
        defaults.Validate();
        MermaidDiagramOptions[] invalid =
        [
            defaults with { MaximumWidthPixels = 99 },
            defaults with { MaximumWidthPixels = 4001 },
            defaults with { MaximumHeightPixels = 99 },
            defaults with { MaximumHeightPixels = 4001 },
            defaults with { FontSizePixels = 7 },
            defaults with { FontSizePixels = 25 },
            defaults with { NodeFillColor = "red" },
            defaults with { StrokeColor = "#invalid" },
            defaults with { TextColor = "#12" },
            defaults with { AccentColor = "#ggg" },
            defaults with { BackgroundColor = "url(file:///private)" }
        ];
        foreach (var options in invalid)
            Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
        (defaults with { BackgroundColor = "#abc" }).Validate();
    }
}
