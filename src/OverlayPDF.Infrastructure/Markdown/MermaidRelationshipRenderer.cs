using System.Text.RegularExpressions;

namespace OverlayPDF.Markdown;

internal static partial class MermaidRelationshipRenderer
{
    private const int MaximumNodes = 18;
    private const int MaximumRelationships = 36;
    private const int MaximumMembers = 24;
    private const int Margin = 20;
    private const int NodeGap = 40;

    private const string Identifier = "[A-Za-z_][A-Za-z0-9_]*";

    [GeneratedRegex(@"^(?:class\s+)?(" + Identifier + @")\s*(\{)?$", RegexOptions.CultureInvariant)]
    private static partial Regex DeclarationRegex();

    [GeneratedRegex("^state\\s+\"([^\"]+)\"\\s+as\\s+(" + Identifier + ")$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StateAliasRegex();

    [GeneratedRegex(@"^(?:" + @"state\s+)(" + Identifier + ")$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StateDeclarationRegex();

    [GeneratedRegex(@"^(" + Identifier + @"|\[\*\])\s*-->\s*(" + Identifier + @"|\[\*\])(?:\s*:\s*(.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex StateTransitionRegex();

    [GeneratedRegex(@"^(" + Identifier + @")\s*:\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex MemberRegex();

    [GeneratedRegex("^(" + Identifier + ")\\s*(?:\"([^\"]+)\"\\s*)?(<\\|--|--\\|>|<\\|\\.\\.|\\.\\.\\|>|\\*--|--\\*|o--|--o|-->|<--|\\.\\.>|<\\.\\.|--|\\.\\.)\\s*(?:\"([^\"]+)\"\\s*)?(" + Identifier + ")(?:\\s*:\\s*(.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex ClassRelationshipRegex();

    [GeneratedRegex(@"^(" + Identifier + @")\s+(\|\||\|o|\}o|\}\|)(--|\.\.)(\|\||o\||o\{|\|\{)\s+(" + Identifier + @")\s*:\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex EntityRelationshipRegex();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_()[\]-]*\s+[A-Za-z_][A-Za-z0-9_]*(?:\s+(?:PK|FK|UK)(?:\s*,\s*(?:PK|FK|UK))*)?(?:\s+""[^""]*"")?$", RegexOptions.CultureInvariant)]
    private static partial Regex AttributeRegex();

    private enum Direction { Down, Up, Right, Left }
    private enum NodeKind { Box, Start, End }

    private sealed class Node(string id, NodeKind kind)
    {
        internal string Id { get; } = id;
        internal NodeKind Kind { get; } = kind;
        internal string Label { get; set; } = id;
        internal bool Declared { get; set; }
        internal List<string> Members { get; } = [];
        internal int Ports { get; set; }
    }

    private sealed record Relationship(Node From, Node To, string[] Label, MermaidArrow FromArrow, MermaidArrow ToArrow,
        bool Dashed, string? FromMultiplicity = null, string? ToMultiplicity = null);

    private sealed class Graph
    {
        internal Dictionary<string, Node> Nodes { get; } = new(StringComparer.Ordinal);
        internal List<Relationship> Edges { get; } = [];
        internal Direction Direction { get; set; }
        internal Node? OpenBlock { get; set; }

        internal Node Ensure(string id, MermaidSourceLine line, NodeKind kind = NodeKind.Box)
        {
            if (Nodes.TryGetValue(id, out var existing))
                return existing;
            if (Nodes.Count >= MaximumNodes)
                throw line.Error("A relationship diagram may contain at most 18 nodes.");
            _ = MermaidSource.Label(id, line);
            Node node = new(id, kind);
            Nodes.Add(id, node);
            return node;
        }

        internal Node Declare(string id, string label, MermaidSourceLine line)
        {
            var node = Ensure(id, line);
            if (node.Declared)
                throw line.Error("A diagram node has already been declared.");
            node.Declared = true;
            node.Label = MermaidSource.Label(label, line);
            return node;
        }

        internal void AddEdge(Relationship edge, MermaidSourceLine line)
        {
            if (Edges.Count >= MaximumRelationships)
                throw line.Error("A relationship diagram may contain at most 36 relationships.");
            edge.From.Ports++;
            edge.To.Ports++;
            Edges.Add(edge);
        }
    }

    internal static string Render(MermaidKind kind, IReadOnlyList<MermaidSourceLine> lines, MermaidDiagramOptions options,
        CancellationToken cancellationToken)
    {
        Graph graph = new();
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = line.Text;
            if (graph.OpenBlock is { } block)
            {
                if (text == "}")
                    graph.OpenBlock = null;
                else
                    AddMember(block, text, kind, line);
                continue;
            }

            if (text.StartsWith("direction ", StringComparison.OrdinalIgnoreCase))
            {
                graph.Direction = text[10..].Trim().ToUpperInvariant() switch
                {
                    "TD" or "TB" => Direction.Down,
                    "BT" => Direction.Up,
                    "LR" => Direction.Right,
                    "RL" => Direction.Left,
                    _ => throw line.Error("Unsupported diagram direction.")
                };
                continue;
            }

            if (kind == MermaidKind.State)
                ParseState(graph, line);
            else
                ParseClassOrEntity(graph, kind, line);
        }

        if (graph.OpenBlock is not null)
            throw new InvalidDataException("A diagram member block is missing its closing brace.");
        if (graph.Nodes.Count == 0)
            throw new InvalidDataException("A relationship diagram requires at least one node.");

        return Draw(graph, kind, options, cancellationToken);
    }

    private static void ParseState(Graph graph, MermaidSourceLine line)
    {
        var text = line.Text;
        var transition = StateTransitionRegex().Match(text);
        if (transition.Success)
        {
            var source = transition.Groups[1].Value;
            var target = transition.Groups[2].Value;
            var from = source == "[*]" ? graph.Ensure("$start", line, NodeKind.Start) : graph.Ensure(source, line);
            var to = target == "[*]" ? graph.Ensure("$end", line, NodeKind.End) : graph.Ensure(target, line);
            graph.AddEdge(new(from, to, EdgeLabel(transition.Groups[3], line), MermaidArrow.None,
                MermaidArrow.FilledTriangle, false), line);
            return;
        }

        var alias = StateAliasRegex().Match(text);
        if (alias.Success)
        {
            graph.Declare(alias.Groups[2].Value, alias.Groups[1].Value, line);
            return;
        }

        var declaration = StateDeclarationRegex().Match(text);
        if (declaration.Success)
        {
            var id = declaration.Groups[1].Value;
            graph.Declare(id, id, line);
            return;
        }

        var description = MemberRegex().Match(text);
        if (description.Success)
        {
            graph.Declare(description.Groups[1].Value, description.Groups[2].Value, line);
            return;
        }

        throw line.Error("Unsupported state diagram statement; nested states and advanced state constructs are not supported.");
    }

    private static void ParseClassOrEntity(Graph graph, MermaidKind kind, MermaidSourceLine line)
    {
        var text = line.Text;
        if (kind == MermaidKind.Class)
        {
            var match = ClassRelationshipRegex().Match(text);
            if (match.Success)
            {
                var operation = match.Groups[3].Value;
                var (fromArrow, toArrow) = ClassArrows(operation);
                graph.AddEdge(new(graph.Ensure(match.Groups[1].Value, line), graph.Ensure(match.Groups[5].Value, line),
                    EdgeLabel(match.Groups[6], line), fromArrow, toArrow, operation.Contains("..", StringComparison.Ordinal),
                    Multiplicity(match.Groups[2], line), Multiplicity(match.Groups[4], line)), line);
                return;
            }

            var member = MemberRegex().Match(text);
            if (member.Success)
            {
                AddMember(graph.Ensure(member.Groups[1].Value, line), member.Groups[2].Value, kind, line);
                return;
            }
        }
        else
        {
            var match = EntityRelationshipRegex().Match(text);
            if (match.Success)
            {
                graph.AddEdge(new(graph.Ensure(match.Groups[1].Value, line), graph.Ensure(match.Groups[5].Value, line),
                    EdgeLabel(match.Groups[6], line), MermaidArrow.None, MermaidArrow.None, match.Groups[3].Value == "..",
                    Cardinality(match.Groups[2].Value), Cardinality(match.Groups[4].Value)), line);
                return;
            }
        }

        // Class declarations require the class keyword. ER declarations use the bare entity identifier.
        if (kind == MermaidKind.Class && !text.StartsWith("class ", StringComparison.Ordinal) ||
            kind == MermaidKind.EntityRelationship && text.StartsWith("class ", StringComparison.Ordinal))
            throw line.Error("Unsupported class or ER diagram statement.");

        var declaration = DeclarationRegex().Match(text);
        if (!declaration.Success)
            throw line.Error("Unsupported class or ER declaration.");

        var id = declaration.Groups[1].Value;
        var node = graph.Declare(id, id, line);
        if (declaration.Groups[2].Success)
            graph.OpenBlock = node;
    }

    private static void AddMember(Node node, string value, MermaidKind kind, MermaidSourceLine line)
    {
        if (node.Members.Count >= MaximumMembers)
            throw line.Error("A class or entity may contain at most 24 members.");
        if (kind == MermaidKind.EntityRelationship ? !AttributeRegex().IsMatch(value) : value.Contains('{') || value.Contains('}'))
            throw line.Error("Unsupported class member or ER attribute syntax.");
        node.Members.Add(MermaidSource.Label(value, line));
    }

    private static string[] EdgeLabel(Group value, MermaidSourceLine line) =>
        value.Success ? MermaidSvg.Wrap(MermaidSource.Label(value.Value, line), 22) : [];

    private static string? Multiplicity(Group value, MermaidSourceLine line)
    {
        if (!value.Success)
            return null;
        var result = MermaidSource.Label(value.Value, line);
        if (result.Length > 12)
            throw line.Error("Relationship multiplicity labels must not exceed 12 characters.");
        return result;
    }

    private static string Cardinality(string value) => value switch
    {
        "||" => "1",
        "|o" or "o|" => "0..1",
        "}|"
            or "|{" => "1..*",
        _ => "0..*"
    };

    private static (MermaidArrow From, MermaidArrow To) ClassArrows(string operation) => operation switch
    {
        "<|--" or "<|.." => (MermaidArrow.HollowTriangle, MermaidArrow.None),
        "--|>" or "..|>" => (MermaidArrow.None, MermaidArrow.HollowTriangle),
        "*--" => (MermaidArrow.FilledDiamond, MermaidArrow.None),
        "--*" => (MermaidArrow.None, MermaidArrow.FilledDiamond),
        "o--" => (MermaidArrow.HollowDiamond, MermaidArrow.None),
        "--o" => (MermaidArrow.None, MermaidArrow.HollowDiamond),
        "<--" or "<.." => (MermaidArrow.Open, MermaidArrow.None),
        "-->" or "..>" => (MermaidArrow.None, MermaidArrow.Open),
        _ => (MermaidArrow.None, MermaidArrow.None)
    };

    private sealed record Box(Node Node, string[] Title, string[] Fields, string[] Methods, double Width, double Height)
    {
        internal double X { get; set; }
        internal double Y { get; set; }
        internal int UsedPorts { get; set; }

        internal MermaidPoint Port(bool horizontal)
        {
            var fraction = (double)++UsedPorts / (Node.Ports + 1);
            if (Node.Kind != NodeKind.Box)
                fraction = 0.5;
            return horizontal ? new(X + Width * fraction, Y + Height) : new(X + Width, Y + Height * fraction);
        }
    }

    private static string Draw(Graph graph, MermaidKind kind, MermaidDiagramOptions options, CancellationToken cancellationToken)
    {
        var horizontal = graph.Direction is Direction.Left or Direction.Right;
        var reverse = graph.Direction is Direction.Left or Direction.Up;
        var font = options.FontSizePixels;
        var lineHeight = font + 5;
        List<Box> measured = [];
        foreach (var node in graph.Nodes.Values.OrderBy(node => node.Kind switch
        {
            NodeKind.Start => 0,
            NodeKind.End => 2,
            _ => 1
        }))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string[] title = node.Kind == NodeKind.Box ? MermaidSvg.Wrap(node.Label, 24) : [];
            string[] fields = [.. node.Members.Where(member => kind != MermaidKind.Class || !member.Contains('('))
                .SelectMany(member => MermaidSvg.Wrap(member, 30))];
            string[] methods = [.. node.Members.Where(member => kind == MermaidKind.Class && member.Contains('('))
                .SelectMany(member => MermaidSvg.Wrap(member, 30))];
            var width = node.Kind == NodeKind.Box
                ? Math.Max(120, MermaidSvg.TextWidth(title.Concat(fields).Concat(methods), font) + 32)
                : 28;
            var height = node.Kind == NodeKind.Box
                ? Math.Max(44, (title.Length + fields.Length + methods.Length) * lineHeight + 20 +
                    (fields.Length > 0 ? 10 : 0) + (methods.Length > 0 ? 10 : 0))
                : 28;
            if (node.Kind == NodeKind.Box)
            {
                if (horizontal)
                    width = Math.Max(width, (node.Ports + 1) * (font + 14));
                else
                    height = Math.Max(height, (node.Ports + 1) * (font + 14));
            }

            measured.Add(new(node, title, fields, methods, width, height));
        }

        if (reverse)
            measured.Reverse();

        var transverse = measured.Max(box => horizontal ? box.Height : box.Width);
        var longitudinal = (double)Margin;
        foreach (var box in measured)
        {
            cancellationToken.ThrowIfCancellationRequested();
            box.X = horizontal ? longitudinal : Margin + transverse - box.Width;
            box.Y = horizontal ? Margin + transverse - box.Height : longitudinal;
            longitudinal += (horizontal ? box.Width : box.Height) + NodeGap;
        }

        Dictionary<string, Box> boxes = measured.ToDictionary(box => box.Node.Id, StringComparer.Ordinal);
        var multiplicityWidth = graph.Edges.Select(edge => Math.Max(edge.FromMultiplicity?.Length ?? 0, edge.ToMultiplicity?.Length ?? 0))
            .DefaultIfEmpty().Max() * font * 0.9;
        var laneStart = Margin + transverse + 36 + multiplicityWidth;
        var lane = laneStart;
        List<(Relationship Edge, double Lane)> routes = [];
        foreach (var edge in graph.Edges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            routes.Add((edge, lane));
            lane += horizontal
                ? Math.Max(28, edge.Label.Length * lineHeight + 18)
                : Math.Max(28, MermaidSvg.TextWidth(edge.Label, font) + 18);
        }

        var labelExtent = graph.Edges.Select(edge => horizontal
            ? MermaidSvg.TextWidth(edge.Label, font) + 8
            : edge.Label.Length * lineHeight + 4).DefaultIfEmpty().Max();
        var along = Math.Max(longitudinal - NodeGap + Margin + (horizontal ? multiplicityWidth : 0), labelExtent + 2 * Margin);
        var across = graph.Edges.Count == 0 ? transverse + Margin * 2 : lane + Margin;
        MermaidSvg svg = new(horizontal ? along : across, horizontal ? across : along, options);
        foreach (var (edge, rail) in routes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var from = boxes[edge.From.Id].Port(horizontal);
            var to = boxes[edge.To.Id].Port(horizontal);
            var first = horizontal ? new MermaidPoint(from.X, rail) : new MermaidPoint(rail, from.Y);
            var last = horizontal ? new MermaidPoint(to.X, rail) : new MermaidPoint(rail, to.Y);
            svg.Polyline([from, first, last, to], edge.Dashed);
            svg.Arrow(from, first, edge.FromArrow);
            svg.Arrow(to, last, edge.ToArrow);
            if (edge.FromMultiplicity is { } source)
                DrawMultiplicity(svg, from, source, horizontal);
            if (edge.ToMultiplicity is { } target)
                DrawMultiplicity(svg, to, target, horizontal);

            if (edge.Label.Length > 0)
            {
                var labelWidth = MermaidSvg.TextWidth(edge.Label, font) + 8;
                var labelHeight = edge.Label.Length * lineHeight + 4;
                var lx = horizontal ? (from.X + to.X - labelWidth) / 2 : rail + 4;
                var ly = horizontal ? rail + 3 : (from.Y + to.Y - labelHeight) / 2;
                lx = horizontal ? Math.Clamp(lx, 2, along - labelWidth - 2) : lx;
                ly = horizontal ? ly : Math.Clamp(ly, 2, along - labelHeight - 2);
                svg.Rect(lx, ly, labelWidth, labelHeight, svg.LabelBackground, "none", 2);
                svg.TextBlock(lx + 4, ly + font + 2, edge.Label);
            }
        }

        foreach (var box in measured)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DrawBox(svg, box, kind);
        }

        return svg.Complete();
    }

    private static void DrawMultiplicity(MermaidSvg svg, MermaidPoint port, string text, bool horizontal)
    {
        if (horizontal)
            svg.Text(port.X + 4, port.Y + svg.Font + 4, text);
        else
            svg.Text(port.X + 4, port.Y - 4, text);
    }

    private static void DrawBox(MermaidSvg svg, Box box, MermaidKind kind)
    {
        if (box.Node.Kind != NodeKind.Box)
        {
            var x = box.X + box.Width / 2;
            var y = box.Y + box.Height / 2;
            svg.Circle(x, y, 14, box.Node.Kind == NodeKind.Start ? svg.Stroke : svg.LabelBackground);
            if (box.Node.Kind == NodeKind.End)
                svg.Circle(x, y, 8, svg.Stroke);
            return;
        }

        svg.Rect(box.X, box.Y, box.Width, box.Height, svg.Fill, svg.Stroke, kind == MermaidKind.State ? 8 : 2);
        var baseline = box.Y + svg.Font + 10;
        svg.TextBlock(box.X + box.Width / 2, baseline, box.Title, "middle", bold: true);
        baseline += box.Title.Length * svg.LineHeight;
        string[][] compartments = [box.Fields, box.Methods];
        foreach (var compartment in compartments)
        {
            if (compartment.Length == 0)
                continue;
            var separator = baseline - svg.Font / 2.0;
            svg.Line(new(box.X, separator), new(box.X + box.Width, separator));
            baseline += 10;
            svg.TextBlock(box.X + 12, baseline, compartment);
            baseline += compartment.Length * svg.LineHeight;
        }
    }
}
