namespace OverlayPDF.Cli;

internal sealed record CliMetadataOverrides
{
    internal PdfMetadataPolicy? Policy { get; set; }
    internal string? Title { get; set; }
    internal string? Author { get; set; }
    internal string? Subject { get; set; }
    internal string? Keywords { get; set; }
    internal bool? WriteXmp { get; set; }
    internal Dictionary<string, string> CustomProperties { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal bool IsSpecified => Policy.HasValue || Title is not null || Author is not null ||
        Subject is not null || Keywords is not null || WriteXmp.HasValue || CustomProperties.Count > 0;

    internal void AddProperty(string assignment)
    {
        var separator = assignment.IndexOf('=');
        if (separator <= 0 || separator == assignment.Length - 1)
            throw new ArgumentException("--property requires NAME=VALUE.");

        if (!CustomProperties.TryAdd(assignment[..separator], assignment[(separator + 1)..]))
            throw new ArgumentException("Specify each custom metadata property only once.");
    }

    internal static PdfMetadataPolicy ParsePolicy(string value) => value.ToLowerInvariant() switch
    {
        "merge" => PdfMetadataPolicy.Merge,
        "preserve" => PdfMetadataPolicy.Preserve,
        "replace" => PdfMetadataPolicy.Replace,
        _ => throw new ArgumentException("--metadata-policy must be merge, preserve or replace.")
    };

    internal PdfMetadataOptions Apply(PdfMetadataOptions configured)
    {
        Dictionary<string, string> properties = new(configured.CustomProperties, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in CustomProperties)
            properties[key] = value;

        return configured with
        {
            Policy = Policy ?? configured.Policy,
            Title = Title ?? configured.Title,
            Author = Author ?? configured.Author,
            Subject = Subject ?? configured.Subject,
            Keywords = Keywords ?? configured.Keywords,
            WriteXmp = WriteXmp ?? configured.WriteXmp,
            CustomProperties = properties
        };
    }
}
