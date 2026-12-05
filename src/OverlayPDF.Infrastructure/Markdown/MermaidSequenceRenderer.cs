using System.Globalization;
using System.Text.RegularExpressions;

namespace OverlayPDF.Markdown;

internal static partial class MermaidSequenceRenderer
{
    private const int MaximumParticipants = 12;
    private const int MaximumEvents = 64;
    private const int Margin = 20;

    [GeneratedRegex(@"^(participant|actor)\s+([A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+(.+))?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ParticipantRegex();

    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_]*)\s*(-->>|->>|-->|->)\s*([A-Za-z_][A-Za-z0-9_]*)\s*:\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex MessageRegex();

    [GeneratedRegex(@"^note\s+(left of|right of|over)\s+([A-Za-z_][A-Za-z0-9_]*)(?:\s*,\s*([A-Za-z_][A-Za-z0-9_]*))?\s*:\s*(.+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NoteRegex();

    private sealed record Participant(string Id, string[] Label, bool Actor);
    private enum EventKind { Message, LeftNote, RightNote, OverNote }
    private sealed record SequenceEvent(string From, string To, string[] Label, EventKind Kind, bool Dashed = false, bool Arrow = false);

    internal static string Render(IReadOnlyList<MermaidSourceLine> lines, MermaidDiagramOptions options, CancellationToken cancellationToken)
    {
        Dictionary<string, Participant> participants = new(StringComparer.Ordinal);
        List<SequenceEvent> events = [];
        var autonumber = false;
        var messageNumber = 0;
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = line.Text;
            var declaration = ParticipantRegex().Match(text);
            if (declaration.Success)
            {
                if (events.Count > 0)
                    throw line.Error("Declare participants before the first message or note.");
                var id = declaration.Groups[2].Value;
                var label = declaration.Groups[3].Success ? MermaidSource.Label(declaration.Groups[3].Value, line) : MermaidSource.Label(id, line);
                Add(new(id, MermaidSvg.Wrap(label, 22), declaration.Groups[1].Value.Equals("actor", StringComparison.OrdinalIgnoreCase)), line);
                continue;
            }

            if (text.Equals("autonumber", StringComparison.OrdinalIgnoreCase))
            {
                if (autonumber || events.Count > 0)
                    throw line.Error("Specify autonumber once before messages and notes.");
                autonumber = true;
                continue;
            }

            if (events.Count == MaximumEvents)
                throw line.Error("A sequence diagram may contain at most 64 messages and notes.");

            var message = MessageRegex().Match(text);
            if (message.Success)
            {
                var from = message.Groups[1].Value;
                var operation = message.Groups[2].Value;
                var to = message.Groups[3].Value;
                Ensure(from, line);
                Ensure(to, line);
                var label = MermaidSource.Label(message.Groups[4].Value, line);
                if (autonumber)
                    label = (++messageNumber).ToString(CultureInfo.InvariantCulture) + ". " + label;
                events.Add(new(from, to, MermaidSvg.Wrap(label), EventKind.Message,
                    operation.StartsWith("--", StringComparison.Ordinal), operation.EndsWith(">>", StringComparison.Ordinal)));
                continue;
            }

            var note = NoteRegex().Match(text);
            if (!note.Success)
                throw line.Error("Unsupported sequence statement.");

            var kind = note.Groups[1].Value.ToLowerInvariant() switch
            {
                "left of" => EventKind.LeftNote,
                "right of" => EventKind.RightNote,
                _ => EventKind.OverNote
            };
            var first = note.Groups[2].Value;
            var second = note.Groups[3].Success ? note.Groups[3].Value : first;
            if (kind != EventKind.OverNote && note.Groups[3].Success)
                throw line.Error("Only an over note can name two participants.");
            Ensure(first, line);
            Ensure(second, line);
            events.Add(new(first, second, MermaidSvg.Wrap(MermaidSource.Label(note.Groups[4].Value, line)), kind));
        }

        if (participants.Count == 0)
            throw new InvalidDataException("A sequence diagram requires at least one participant.");

        return Draw(participants.Values, events, options, cancellationToken);

        void Add(Participant participant, MermaidSourceLine line)
        {
            if (participants.Count >= MaximumParticipants)
                throw line.Error("A sequence diagram may contain at most 12 participants.");
            if (!participants.TryAdd(participant.Id, participant))
                throw line.Error("A participant has already been declared.");
        }

        void Ensure(string id, MermaidSourceLine line)
        {
            if (!participants.ContainsKey(id))
                Add(new(id, MermaidSvg.Wrap(MermaidSource.Label(id, line), 22), false), line);
        }
    }

    private static string Draw(IEnumerable<Participant> participants, IReadOnlyList<SequenceEvent> events,
        MermaidDiagramOptions options, CancellationToken cancellationToken)
    {
        Participant[] ordered = [.. participants];
        var font = options.FontSizePixels;
        var lineHeight = font + 5;
        var participantWidth = Math.Max(90, ordered.Max(participant => MermaidSvg.TextWidth(participant.Label, font)) + 24);
        var eventWidth = events.Select(item => MermaidSvg.TextWidth(item.Label, font)).DefaultIfEmpty().Max();
        var columnWidth = Math.Max(participantWidth + 40, eventWidth + 48);
        var headerHeight = 58 + ordered.Max(participant => participant.Label.Length) * lineHeight;
        var height = Margin * 2 + headerHeight + events.Sum(item => EventHeight(item, lineHeight)) + 24;
        var width = Margin * 2 + (ordered.Length + 1) * columnWidth;
        MermaidSvg svg = new(width, height, options);
        Dictionary<string, double> centers = new(StringComparer.Ordinal);

        for (var index = 0; index < ordered.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var participant = ordered[index];
            var x = Margin + (index + 1) * columnWidth;
            centers.Add(participant.Id, x);
            var baseline = Margin + headerHeight - 10 - (participant.Label.Length - 1) * lineHeight;
            if (participant.Actor)
            {
                svg.Circle(x, Margin + 10, 7, svg.Fill);
                svg.Line(new(x, Margin + 17), new(x, Margin + 35));
                svg.Line(new(x - 12, Margin + 24), new(x + 12, Margin + 24));
                svg.Polyline([new(x - 11, Margin + 47), new(x, Margin + 35), new(x + 11, Margin + 47)]);
            }
            else
                svg.Rect(x - participantWidth / 2, Margin + 4, participantWidth, headerHeight - 4, svg.Fill, svg.Stroke, 4);

            svg.TextBlock(x, baseline, participant.Label, "middle", bold: true);
            svg.Line(new(x, Margin + headerHeight), new(x, height - Margin), dashed: true);
        }

        double y = Margin + headerHeight + 10;
        foreach (var item in events)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var from = centers[item.From];
            var to = centers[item.To];
            var rowHeight = EventHeight(item, lineHeight);
            if (item.Kind == EventKind.Message)
            {
                var messageY = y + item.Label.Length * lineHeight + 8;
                if (from == to)
                {
                    var right = from + columnWidth / 2;
                    var bottom = messageY + 22;
                    svg.TextBlock(from + columnWidth / 2, y + font, item.Label, "middle");
                    svg.Polyline([new(from, messageY), new(right, messageY), new(right, bottom), new(from, bottom)], item.Dashed);
                    if (item.Arrow)
                        svg.Arrow(new(from, bottom), new(right, bottom), MermaidArrow.FilledTriangle);
                }
                else
                {
                    svg.TextBlock((from + to) / 2, y + font, item.Label, "middle");
                    svg.Line(new(from, messageY), new(to, messageY), item.Dashed);
                    if (item.Arrow)
                        svg.Arrow(new(to, messageY), new(from, messageY), MermaidArrow.FilledTriangle);
                }
            }
            else
            {
                var noteWidth = Math.Max(MermaidSvg.TextWidth(item.Label, font) + 24,
                    item.Kind == EventKind.OverNote ? Math.Abs(from - to) + 40 : 80);
                var left = item.Kind switch
                {
                    EventKind.LeftNote => from - noteWidth - 10,
                    EventKind.RightNote => from + 10,
                    _ => (from + to - noteWidth) / 2
                };
                svg.Rect(left, y + 3, noteWidth, item.Label.Length * lineHeight + 14, svg.Fill, svg.Stroke, 2);
                svg.TextBlock(left + noteWidth / 2, y + font + 9, item.Label, "middle");
            }

            y += rowHeight;
        }

        return svg.Complete();
    }

    private static int EventHeight(SequenceEvent item, int lineHeight) =>
        item.Label.Length * lineHeight + (item.Kind == EventKind.Message && item.From == item.To ? 48 : 30);
}
