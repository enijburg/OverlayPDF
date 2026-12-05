using System.Globalization;
using System.Text.RegularExpressions;

namespace OverlayPDF.Markdown;

internal static partial class MermaidGanttRenderer
{
    private const int MaximumTasks = 40;

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"^([0-9]+)(d|w)$", RegexOptions.CultureInvariant)]
    private static partial Regex DurationRegex();

    private sealed record TaskRow(string[] Label, string? Section, int Start, int End, bool Milestone, bool Done);

    internal static string Render(IReadOnlyList<MermaidSourceLine> lines, MermaidDiagramOptions options, CancellationToken cancellationToken)
    {
        string? title = null;
        string? section = null;
        var dateFormatSeen = false;
        var axisFormat = "yyyy-MM-dd";
        var axisFormatSeen = false;
        Dictionary<string, int> taskEnds = new(StringComparer.Ordinal);
        List<TaskRow> tasks = [];
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = line.Text;
            if (text.StartsWith("title ", StringComparison.OrdinalIgnoreCase))
            {
                if (title is not null)
                    throw line.Error("Specify the Gantt title only once.");
                title = MermaidSource.Label(text[6..], line);
                continue;
            }

            if (text.StartsWith("section ", StringComparison.OrdinalIgnoreCase))
            {
                section = MermaidSource.Label(text[8..], line);
                continue;
            }

            if (text.StartsWith("dateFormat ", StringComparison.OrdinalIgnoreCase))
            {
                if (dateFormatSeen || text[11..].Trim() != "YYYY-MM-DD")
                    throw line.Error("Only one dateFormat YYYY-MM-DD is supported.");
                dateFormatSeen = true;
                continue;
            }

            if (text.StartsWith("axisFormat ", StringComparison.OrdinalIgnoreCase))
            {
                if (axisFormatSeen)
                    throw line.Error("Specify the axis format only once.");
                axisFormat = text[11..].Trim() switch
                {
                    "%Y-%m-%d" => "yyyy-MM-dd",
                    "%b %d" => "MMM dd",
                    "%m/%d" => "MM/dd",
                    _ => throw line.Error("Unsupported Gantt axis format.")
                };
                axisFormatSeen = true;
                continue;
            }

            if (tasks.Count == MaximumTasks)
                throw line.Error("A Gantt diagram may contain at most 40 tasks.");
            var colon = text.IndexOf(':');
            if (colon < 1)
                throw line.Error("A Gantt task requires a label and dates.");

            var label = MermaidSource.Label(text[..colon], line);
            var fields = text[(colon + 1)..].Split(',', StringSplitOptions.TrimEntries);
            var index = 0;
            HashSet<string> states = new(StringComparer.Ordinal);
            while (index < fields.Length && fields[index] is "done" or "active" or "crit" or "milestone")
            {
                if (!states.Add(fields[index]))
                    throw line.Error("A Gantt task status cannot be repeated.");
                index++;
            }

            if (states.Contains("done") && states.Contains("active"))
                throw line.Error("A Gantt task cannot be both done and active.");
            var remaining = fields.Length - index;
            if (remaining is not (2 or 3))
                throw line.Error("A Gantt task requires an optional ID, start and end or duration.");
            string? id = remaining == 3 ? fields[index++] : null;
            if (id is not null && (!IdRegex().IsMatch(id) || taskEnds.ContainsKey(id)))
                throw line.Error("A Gantt task ID must be unique and use ASCII letters, digits or underscores.");

            var start = ReadStart(fields[index], taskEnds, line);
            var end = ReadEnd(fields[index + 1], start, line);
            var milestone = states.Contains("milestone");
            if (end < start || (!milestone && end == start))
                throw line.Error("Task end must follow task start, except for zero-duration milestones.");

            // Mermaid places a milestone at the midpoint of its duration.
            if (milestone)
            {
                start += (end - start) / 2;
                end = start;
            }

            if (id is not null)
                taskEnds.Add(id, end);
            if (states.Count > 0)
                label += " [" + string.Join(", ", states.Order(StringComparer.Ordinal)) + "]";
            tasks.Add(new(MermaidSvg.Wrap(label, 28), section, start, end, milestone, states.Contains("done")));
        }

        if (tasks.Count == 0)
            throw new InvalidDataException("A Gantt diagram requires at least one task.");

        return Draw(title, axisFormat, tasks, options, cancellationToken);
    }

    private static int ReadStart(string value, Dictionary<string, int> taskEnds, MermaidSourceLine line)
    {
        if (value.StartsWith("after ", StringComparison.Ordinal))
        {
            if (taskEnds.TryGetValue(value[6..].Trim(), out var end))
                return end;
            throw line.Error("Gantt dependencies must refer to a previously declared task ID.");
        }

        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date.DayNumber;
        throw line.Error("Gantt start dates must be ISO dates or after a prior task ID.");
    }

    private static int ReadEnd(string value, int start, MermaidSourceLine line)
    {
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date.DayNumber;

        var match = DurationRegex().Match(value);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var duration))
            throw line.Error("Gantt end must be an ISO date or an integer duration in days or weeks.");

        var end = start + (long)duration * (match.Groups[2].Value == "w" ? 7 : 1);
        if (end > DateOnly.MaxValue.DayNumber)
            throw line.Error("Gantt task duration exceeds the supported date range.");
        return (int)end;
    }

    private static string Draw(string? title, string axisFormat, IReadOnlyList<TaskRow> tasks, MermaidDiagramOptions options,
        CancellationToken cancellationToken)
    {
        const int margin = 24;
        const int chartWidth = 580;
        var font = options.FontSizePixels;
        var lineHeight = font + 5;
        var titleLines = title is null ? [] : MermaidSvg.Wrap(title, 60);
        var left = Math.Max(190, tasks.Max(task => Math.Max(MermaidSvg.TextWidth(task.Label, font),
            MermaidSvg.TextWidth(task.Section is null ? [] : MermaidSvg.Wrap(task.Section, 28), font))) + 32);
        var width = left + chartWidth + margin + 44;
        var axisY = margin + titleLines.Length * lineHeight + 24;
        double height = axisY + 40;
        string? previous = null;
        foreach (var task in tasks)
        {
            if (task.Section != previous && task.Section is not null)
                height += MermaidSvg.Wrap(task.Section, 28).Length * lineHeight + 8;
            previous = task.Section;
            height += Math.Max(30, task.Label.Length * lineHeight + 10);
        }

        height += margin;
        MermaidSvg svg = new(width, height, options);
        svg.TextBlock(margin, margin, titleLines, bold: true);
        var start = tasks.Min(task => task.Start);
        var end = tasks.Max(task => task.End);
        var span = Math.Max(1, end - start);
        var intervals = Math.Min(4, span);
        for (var index = 0; index <= intervals; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var day = start + (int)((long)(end - start) * index / intervals);
            if (index > 0 && end == start)
                break;
            var x = left + (day - start) * (double)chartWidth / span;
            svg.Line(new(x, axisY), new(x, height - margin), dashed: true);
            svg.Text(x, axisY - 7, DateOnly.FromDayNumber(day).ToString(axisFormat, CultureInfo.InvariantCulture), "middle");
        }

        double y = axisY + 22;
        previous = null;
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (task.Section != previous && task.Section is not null)
            {
                var sectionLines = MermaidSvg.Wrap(task.Section, 28);
                svg.TextBlock(margin, y + font, sectionLines, bold: true);
                y += sectionLines.Length * lineHeight + 8;
            }
            previous = task.Section;
            var rowHeight = Math.Max(30, task.Label.Length * lineHeight + 10);
            svg.TextBlock(margin, y + font, task.Label);
            var x = left + (task.Start - start) * (double)chartWidth / span;
            var cy = y + rowHeight / 2.0;
            if (task.Milestone)
                svg.Polygon([new(x, cy - 8), new(x + 8, cy), new(x, cy + 8), new(x - 8, cy)], svg.Accent);
            else
            {
                var barWidth = (task.End - task.Start) * (double)chartWidth / span;
                svg.Rect(x, cy - 8, Math.Min(Math.Max(1, barWidth), left + chartWidth - x), 16,
                    task.Done ? svg.Fill : svg.Accent, svg.Stroke, 3);
            }

            y += rowHeight;
        }

        return svg.Complete();
    }
}
