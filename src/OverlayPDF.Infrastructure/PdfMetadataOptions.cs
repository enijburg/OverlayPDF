using System.Xml;

namespace OverlayPDF;

/// <summary>Optional document-level descriptive metadata and XMP configuration.</summary>
public sealed record PdfMetadataOptions
{
    private const int MaximumValueLength = 4096;
    private const int MaximumCustomProperties = 64;
    private static readonly string[] ReservedPropertyNames =
        ["Title", "Author", "Subject", "Keywords", "Creator", "Producer", "CreationDate", "ModDate", "Trapped"];

    /// <summary>Controls how configured descriptive properties affect existing metadata.</summary>
    public PdfMetadataPolicy Policy { get; set; } = PdfMetadataPolicy.Merge;

    /// <summary>Optional document title.</summary>
    public string? Title { get; set; }

    /// <summary>Optional document author; separate multiple authors with semicolons.</summary>
    public string? Author { get; set; }

    /// <summary>Optional document subject or description.</summary>
    public string? Subject { get; set; }

    /// <summary>Optional keywords; separate individual keywords with semicolons.</summary>
    public string? Keywords { get; set; }

    /// <summary>Create an XMP packet when none exists; existing XMP is updated regardless of this setting.</summary>
    public bool WriteXmp { get; set; }

    /// <summary>Optional custom string properties. Existing custom properties are merged, not removed.</summary>
    public Dictionary<string, string> CustomProperties { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal bool HasConfiguredValues =>
        Title is not null || Author is not null || Subject is not null || Keywords is not null || CustomProperties is { Count: > 0 };

    internal bool RequiresApplication => Policy != PdfMetadataPolicy.Preserve &&
        (Policy == PdfMetadataPolicy.Replace || HasConfiguredValues || WriteXmp);

    internal void Validate()
    {
        if (!Enum.IsDefined(Policy))
            throw new InvalidOperationException("Unknown PDF metadata policy.");
        if (CustomProperties is null)
            throw new InvalidOperationException("CustomProperties must be a collection of named values.");

        if (Policy == PdfMetadataPolicy.Preserve && (HasConfiguredValues || WriteXmp))
            throw new InvalidOperationException("The Preserve metadata policy cannot be combined with metadata overrides or XMP creation.");

        ValidateOptionalValue(Title, nameof(Title));
        ValidateOptionalValue(Author, nameof(Author));
        ValidateOptionalValue(Subject, nameof(Subject));
        ValidateOptionalValue(Keywords, nameof(Keywords));

        if (CustomProperties.Count > MaximumCustomProperties)
            throw new InvalidOperationException($"At most {MaximumCustomProperties} custom metadata properties may be configured.");

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in CustomProperties)
        {
            if (name.Length is < 1 or > 64 || !char.IsAsciiLetter(name[0]) ||
                name.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')) ||
                ReservedPropertyNames.Contains(name, StringComparer.OrdinalIgnoreCase) || !names.Add(name))
                throw new InvalidOperationException($"Invalid, reserved or duplicate custom metadata property name '{name}'.");

            ValidateOptionalValue(value, name);
            if (value is null)
                throw new InvalidOperationException($"Custom metadata property '{name}' must have a value.");
        }
    }

    private static void ValidateOptionalValue(string? value, string name)
    {
        if (value is null)
            return;
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaximumValueLength)
            throw new InvalidOperationException($"Metadata property '{name}' must contain between 1 and {MaximumValueLength} characters.");

        try
        {
            _ = XmlConvert.VerifyXmlChars(value);
        }
        catch (XmlException ex)
        {
            throw new InvalidOperationException($"Metadata property '{name}' contains invalid XML characters.", ex);
        }
    }
}
