using System.Xml;

namespace OverlayPDF.Markdown;

internal enum MermaidKind
{
    Unsupported,
    Sequence,
    State,
    Class,
    EntityRelationship,
    Gantt
}

internal readonly record struct MermaidSourceLine(int Number, string Text)
{
    internal InvalidDataException Error(string reason) => new($"Line {Number}: {reason}");
}

/// <summary>Bounded, line-oriented input shared by the extended renderers.</summary>
internal static class MermaidSource
{
    private const int MaximumCharacters = 65536;
    private const int MaximumLines = 256;
    private const int MaximumLineLength = 512;

    internal static MermaidKind Detect(string definition, CancellationToken cancellationToken)
    {
        using StringReader reader = new(definition);
        while (reader.ReadLine() is { } raw)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = raw.Trim();
            if (line.Length == 0 || IsComment(line))
                continue;

            return line.ToUpperInvariant() switch
            {
                "SEQUENCEDIAGRAM" => MermaidKind.Sequence,
                "STATEDIAGRAM" or "STATEDIAGRAM-V2" => MermaidKind.State,
                "CLASSDIAGRAM" => MermaidKind.Class,
                "ERDIAGRAM" => MermaidKind.EntityRelationship,
                "GANTT" => MermaidKind.Gantt,
                _ => MermaidKind.Unsupported
            };
        }

        return MermaidKind.Unsupported;
    }

    internal static IReadOnlyList<MermaidSourceLine> Read(string definition, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (definition.Length > MaximumCharacters)
            throw new InvalidDataException("Extended Mermaid diagrams are limited to 65536 characters.");

        try
        {
            _ = XmlConvert.VerifyXmlChars(definition);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Mermaid source contains invalid XML characters.", ex);
        }

        List<MermaidSourceLine> lines = [];
        using StringReader reader = new(definition);
        var number = 0;
        var headerSeen = false;
        while (reader.ReadLine() is { } raw)
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            if (number > MaximumLines)
                throw new InvalidDataException("Extended Mermaid diagrams are limited to 256 source lines.");
            if (raw.Length > MaximumLineLength)
                throw new MermaidSourceLine(number, string.Empty).Error("A source line exceeds 512 characters.");

            var line = raw.Trim();
            if (line.Length == 0 || IsComment(line))
                continue;
            if (line.StartsWith("%%{", StringComparison.Ordinal))
                throw new MermaidSourceLine(number, line).Error("Mermaid initialization directives are not supported.");

            if (headerSeen)
                lines.Add(new(number, line));
            headerSeen = true;
        }

        return lines;
    }

    internal static string Label(string value, MermaidSourceLine line)
    {
        var label = value.Trim();
        if (label.Length >= 2 && label[0] == '"' && label[^1] == '"')
            label = label[1..^1].Trim();
        if (label.Length is < 1 or > 160)
            throw line.Error("Diagram labels must contain between 1 and 160 characters.");
        return label;
    }

    private static bool IsComment(string line) => line.StartsWith("%%", StringComparison.Ordinal) &&
        !line.StartsWith("%%{", StringComparison.Ordinal);
}
