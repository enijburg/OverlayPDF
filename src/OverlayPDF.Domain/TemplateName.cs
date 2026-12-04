namespace OverlayPDF.Domain;

/// <summary>A configuration name safe for use as a document filename suffix.</summary>
public sealed record TemplateName
{
    private TemplateName(string value) => Value = value;

    /// <summary>The configured name.</summary>
    public string Value { get; }

    /// <summary>Creates a template name that cannot be interpreted as a filesystem path.</summary>
    public static TemplateName Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            value.Contains('/') || value.Contains('\\') || value.Contains(':') || value is "." or "..")
            throw new InvalidOperationException("Template names must be safe file-name components.");

        return new(value);
    }
}
