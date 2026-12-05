using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class ExtendedMermaidRendererTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    [TestMethod]
    public void Render_SequenceWithActorsMessagesAndNotes_PreservesLabelsAndOrder()
    {
        const string definition = """
            %% Explanation
            sequenceDiagram
            actor U as "User & reviewer"
            participant S as Service
            autonumber
            U->>S: Request
            S-->>U: Response
            Note left of U: Private note
            Note right of S: Service note
            Note over U,S: Shared note
            S->>S: Self message
            U->S: Solid line
            S-->U: Dotted line
            """;

        var xml = Parse(definition);
        var labels = Labels(xml);
        Assert.Contains("User & reviewer", labels);
        Assert.Contains("Service", labels);
        Assert.Contains("1. Request", labels);
        Assert.Contains("2. Response", labels);
        Assert.Contains("3. Self message", labels);
        Assert.Contains("4. Solid line", labels);
        Assert.Contains("5. Dotted line", labels);
        Assert.Contains("Private note", labels);
        Assert.Contains("Service note", labels);
        Assert.Contains("Shared note", labels);
        Assert.HasCount(3, xml.Descendants(Svg + "polygon").ToArray());
        Assert.HasCount(1, xml.Descendants(Svg + "circle").ToArray());
        Assert.Contains(element => element.Attribute("stroke-dasharray") is not null, xml.Descendants(Svg + "polyline"));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_SequenceWithImplicitCaseDistinctParticipants_UsesIndependentLifelines()
    {
        var xml = Parse("sequenceDiagram\nA->>a: Hello <world> & everyone\nNote over a: Recorded");
        var labels = Labels(xml);

        Assert.Contains("A", labels);
        Assert.Contains("a", labels);
        Assert.Contains("Hello <world> & everyone", labels);
        Assert.Contains("Recorded", labels);
        Assert.HasCount(3, xml.Descendants(Svg + "rect").ToArray());
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_SequenceWithParticipantOnly_RendersHeader()
    {
        var xml = Parse("sequenceDiagram\nparticipant One");
        Assert.Contains("One", Labels(xml));
        AssertGeometry(xml);
    }

    [TestMethod]
    [DataRow("stateDiagram", "TB")]
    [DataRow("stateDiagram-v2", "TD")]
    [DataRow("stateDiagram-v2", "BT")]
    [DataRow("stateDiagram-v2", "LR")]
    [DataRow("stateDiagram-v2", "RL")]
    public void Render_StateDirections_StartAndEndAreDistinctAndTransitionsAreLabelled(string kind, string direction)
    {
        var xml = Parse($"{kind}\ndirection {direction}\nstate \"Ready & waiting\" as Ready\nWorking: Processing\n[*] --> Ready\nReady --> Working: begin\nWorking --> Working: retry\nWorking --> [*]: complete");
        var labels = Labels(xml);
        Assert.Contains("Ready & waiting", labels);
        Assert.Contains("Processing", labels);
        Assert.Contains("begin", labels);
        Assert.Contains("retry", labels);
        Assert.Contains("complete", labels);
        Assert.HasCount(3, xml.Descendants(Svg + "circle").ToArray());
        Assert.HasCount(4, xml.Descendants(Svg + "polygon").ToArray());

        var circles = xml.Descendants(Svg + "circle").ToArray();
        var axis = direction is "LR" or "RL" ? "cx" : "cy";
        var first = Number(circles.Single(circle => Number(circle, "r") == 14 && (string?)circle.Attribute("fill") == "#425466"), axis);
        var final = Number(circles.Single(circle => Number(circle, "r") == 8), axis);
        if (direction is "BT" or "RL")
            Assert.IsGreaterThan(final, first);
        else
            Assert.IsLessThan(final, first);

        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_StateStandaloneDeclaration_RendersStateWithoutTransitions()
    {
        var xml = Parse("stateDiagram-v2\nstate Ready");
        Assert.Contains("Ready", Labels(xml));
        Assert.IsEmpty(xml.Descendants(Svg + "polygon"));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_ClassMembersMethodsAndMultiplicities_UsesCompartmentsAndRelationshipMarkers()
    {
        const string definition = """
            classDiagram
            class Customer {
                +string Name
                +placeOrder()
            }
            class Order
            Order : +int Id
            Order : +submit()
            Customer "1" --> "*" Order : places
            Order *-- Item : contains
            """;

        var xml = Parse(definition);
        var labels = Labels(xml);
        string[] expected = ["Customer", "Order", "Item", "+string Name", "+placeOrder()", "+int Id", "+submit()", "1", "*", "places", "contains"];
        foreach (var label in expected)
            Assert.Contains(label, labels);

        Assert.HasCount(1, xml.Descendants(Svg + "polygon").ToArray());
        Assert.IsGreaterThanOrEqualTo(6, xml.Descendants(Svg + "polyline").Count());
        AssertGeometry(xml);
    }

    [TestMethod]
    [DataRow("<|--", true, false)]
    [DataRow("--|>", true, false)]
    [DataRow("<|..", true, true)]
    [DataRow("..|>", true, true)]
    [DataRow("*--", true, false)]
    [DataRow("--*", true, false)]
    [DataRow("o--", true, false)]
    [DataRow("--o", true, false)]
    [DataRow("-->", false, false)]
    [DataRow("<--", false, false)]
    [DataRow("..>", false, true)]
    [DataRow("<..", false, true)]
    [DataRow("--", false, false)]
    [DataRow("..", false, true)]
    public void Render_ClassRelationship_UsesExpectedMarkerAndLineStyle(string operation, bool polygon, bool dashed)
    {
        var xml = Parse($"classDiagram\ndirection LR\nA {operation} B");
        Assert.AreEqual(polygon ? 1 : 0, xml.Descendants(Svg + "polygon").Count());
        Assert.AreEqual(dashed ? 1 : 0, xml.Descendants(Svg + "polyline").Count(element => element.Attribute("stroke-dasharray") is not null));
        Assert.Contains("A", Labels(xml));
        Assert.Contains("B", Labels(xml));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_EntityAttributesAndRelationships_PreservesKeysAndCardinalities()
    {
        const string definition = """
            erDiagram
            CUSTOMER {
                int id PK
                string name "Full name"
            }
            ORDER {
                int id PK
                int customerId FK, UK
            }
            CUSTOMER ||--o{ ORDER : places
            """;

        var xml = Parse(definition);
        var labels = Labels(xml);
        Assert.Contains("CUSTOMER", labels);
        Assert.Contains("ORDER", labels);
        Assert.Contains("int id PK", labels);
        Assert.Contains("string name \"Full name\"", labels);
        Assert.Contains("int customerId FK, UK", labels);
        Assert.Contains("1", labels);
        Assert.Contains("0..*", labels);
        Assert.Contains("places", labels);
        AssertGeometry(xml);
    }

    [TestMethod]
    [DataRow("||--||", "1", "1", false)]
    [DataRow("|o..o|", "0..1", "0..1", true)]
    [DataRow("}o--|{", "0..*", "1..*", false)]
    [DataRow("}|..o{", "1..*", "0..*", true)]
    public void Render_EntityRelationship_RepresentsEveryCardinality(string operation, string first, string second, bool dashed)
    {
        var xml = Parse($"erDiagram\ndirection LR\nA {operation} B : \"related to\"");
        var labels = Labels(xml);
        Assert.Contains(first, labels);
        Assert.Contains(second, labels);
        Assert.Contains("related to", labels);
        Assert.AreEqual(dashed ? 1 : 0, xml.Descendants(Svg + "polyline").Count(element => element.Attribute("stroke-dasharray") is not null));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_EntityWithNoRelationships_RendersDeclaredNode()
    {
        var xml = Parse("erDiagram\nCUSTOMER");
        Assert.Contains("CUSTOMER", Labels(xml));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_Gantt_WithDependenciesAndMilestone_UsesActualDatePositions()
    {
        const string definition = """
            gantt
            title Delivery
            dateFormat YYYY-MM-DD
            axisFormat %Y-%m-%d
            section Planning
            Plan :done, plan, 2025-01-01, 2d
            section Execution
            Build :active, build, after plan, 1w
            Release :crit, milestone, release, after build, 0d
            """;

        var xml = Parse(definition);
        var labels = Labels(xml);
        Assert.Contains("Delivery", labels);
        Assert.Contains("Planning", labels);
        Assert.Contains("Execution", labels);
        Assert.Contains("Plan [done]", labels);
        Assert.Contains("Build [active]", labels);
        Assert.Contains("Release [crit, milestone]", labels);
        Assert.Contains("2025-01-01", labels);
        Assert.Contains("2025-01-10", labels);
        var bars = xml.Descendants(Svg + "rect").ToArray();
        Assert.HasCount(2, bars);
        Assert.AreEqual(Number(bars[0], "x") + Number(bars[0], "width"), Number(bars[1], "x"), 0.02);
        Assert.AreEqual(3.5, Number(bars[1], "width") / Number(bars[0], "width"), 0.01);
        var milestone = xml.Descendants(Svg + "polygon").Single();
        var points = ReadPoints(milestone);
        Assert.AreEqual(Number(bars[1], "x") + Number(bars[1], "width"), points[0].X, 0.02);
        AssertGeometry(xml);
    }

    [TestMethod]
    [DataRow("%b %d", "Jan 01", "Jan 03")]
    [DataRow("%m/%d", "01/01", "01/03")]
    public void Render_Gantt_ExplicitEndDateAndAxisFormatting(string axis, string first, string last)
    {
        var xml = Parse($"gantt\naxisFormat {axis}\nTask :2025-01-01, 2025-01-03");
        Assert.Contains(first, Labels(xml));
        Assert.Contains(last, Labels(xml));
        Assert.HasCount(1, xml.Descendants(Svg + "rect").ToArray());
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_Gantt_ZeroDurationAtMaximumDate_DoesNotOverflow()
    {
        var xml = Parse("gantt\nFinal :milestone, 9999-12-31, 0d");
        Assert.Contains("9999-12-31", Labels(xml));
        Assert.HasCount(1, xml.Descendants(Svg + "polygon").ToArray());
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_Options_ApplyPaletteAndBoundSvgDimensionsWithoutChangingFlowchart()
    {
        MermaidDiagramOptions options = new()
        {
            MaximumWidthPixels = 200,
            MaximumHeightPixels = 180,
            FontSizePixels = 16,
            NodeFillColor = "#abcdef",
            StrokeColor = "#123456",
            TextColor = "#654321",
            AccentColor = "#abcdef",
            BackgroundColor = "#ffffff"
        };
        var xml = Parse("stateDiagram-v2\n[*] --> Ready\nReady --> [*]", options);
        var root = xml.Root ?? throw new InvalidDataException("Missing SVG root.");
        Assert.IsLessThanOrEqualTo(200.0, Number(root, "width"));
        Assert.IsLessThanOrEqualTo(180.0, Number(root, "height"));
        Assert.Contains(element => (string?)element.Attribute("fill") == "#abcdef", xml.Descendants(Svg + "rect"));
        Assert.Contains(element => (string?)element.Attribute("stroke") == "#123456", xml.Descendants(Svg + "circle"));
        Assert.Contains(element => (string?)element.Attribute("fill") == "#654321", xml.Descendants(Svg + "text"));
        Assert.AreEqual("#ffffff", (string?)xml.Descendants(Svg + "rect").First().Attribute("fill"));

        const string flowchart = "flowchart LR\nA --> B";
        Assert.AreEqual(FlowchartRenderer.RenderToSvg(flowchart), CreateRenderer().RenderToSvg(flowchart, options, CancellationToken.None));
        AssertGeometry(xml);
    }

    [TestMethod]
    public void Render_LongLabelsAreWrappedWithoutSplittingSurrogatePairs()
    {
        var text = new string('A', 31) + "\U0001F600" + " tail";
        var wrapped = MermaidSvg.Wrap(text);
        Assert.HasCount(2, wrapped);
        Assert.AreEqual(text, string.Concat(wrapped));
        Assert.HasCount(2, MermaidSvg.Wrap("words " + new string('B', 29)));
        Assert.IsEmpty(MermaidSvg.Wrap(string.Empty));
    }

    private static MermaidRenderer CreateRenderer() => new(NullLogger<MermaidRenderer>.Instance);

    private static XDocument Parse(string definition, MermaidDiagramOptions? options = null) =>
        XDocument.Parse(CreateRenderer().RenderToSvg(definition, options ?? new(), CancellationToken.None));

    private static string[] Labels(XDocument xml) => [.. xml.Descendants(Svg + "text").Select(element => element.Value)];

    private static double Number(XElement element, string attribute) =>
        double.Parse(element.Attribute(attribute)?.Value ?? throw new InvalidDataException("Missing SVG coordinate."), CultureInfo.InvariantCulture);

    private static MermaidPoint[] ReadPoints(XElement element) =>
        [.. (element.Attribute("points")?.Value ?? throw new InvalidDataException("Missing SVG points."))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value =>
            {
                var parts = value.Split(',');
                return new MermaidPoint(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
            })];

    private static void AssertGeometry(XDocument xml)
    {
        var root = xml.Root ?? throw new InvalidDataException("Missing SVG root.");
        var view = (root.Attribute("viewBox")?.Value ?? throw new InvalidDataException("Missing viewBox."))
            .Split(' ').Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        var width = view[2];
        var height = view[3];
        Assert.IsGreaterThan(0.0, Number(root, "width"));
        Assert.IsGreaterThan(0.0, Number(root, "height"));
        foreach (var rect in xml.Descendants(Svg + "rect"))
        {
            Within(Number(rect, "x"), width);
            Within(Number(rect, "y"), height);
            Within(Number(rect, "x") + Number(rect, "width"), width);
            Within(Number(rect, "y") + Number(rect, "height"), height);
        }
        foreach (var circle in xml.Descendants(Svg + "circle"))
        {
            Within(Number(circle, "cx") - Number(circle, "r"), width);
            Within(Number(circle, "cy") - Number(circle, "r"), height);
            Within(Number(circle, "cx") + Number(circle, "r"), width);
            Within(Number(circle, "cy") + Number(circle, "r"), height);
        }
        foreach (var path in xml.Descendants().Where(element => element.Name == Svg + "polyline" || element.Name == Svg + "polygon"))
        {
            foreach (var point in ReadPoints(path))
            {
                Within(point.X, width);
                Within(point.Y, height);
            }
        }
        foreach (var text in xml.Descendants(Svg + "text"))
        {
            Within(Number(text, "x"), width);
            Within(Number(text, "y"), height);
        }

        static void Within(double coordinate, double limit)
        {
            Assert.IsTrue(double.IsFinite(coordinate));
            Assert.IsGreaterThanOrEqualTo(-0.02, coordinate);
            Assert.IsLessThanOrEqualTo(limit + 0.02, coordinate);
        }
    }
}
