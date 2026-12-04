namespace OverlayPDF.Domain;

/// <summary>A normalized absolute document location, independent of file existence.</summary>
public sealed record DocumentPath
{
    private DocumentPath(string value) => Value = value;

    /// <summary>The absolute path.</summary>
    public string Value { get; }

    /// <summary>Creates a canonical document location without opening the file.</summary>
    public static DocumentPath Create(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new(Path.GetFullPath(path));
    }
}
