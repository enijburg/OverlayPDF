using iText.StyledXmlParser.Resolver.Resource;

namespace OverlayPDF.Markdown;

// pdfHTML 6.3.0 still exposes the old interface. Limit the compatibility exception to this declaration.
#pragma warning disable CS0618
internal sealed class LocalMarkdownResourceRetriever(string baseDirectory, CancellationToken cancellationToken = default) : IResourceRetriever
#pragma warning restore CS0618
{
    internal const int MaximumResourceBytes = 16 * 1024 * 1024;
    private const int MaximumTotalResourceBytes = 64 * 1024 * 1024;
    private readonly string _root = Path.GetFullPath(baseDirectory);
    private long _totalBytes;
    private string? _denial;

    public Stream GetInputStreamByUrl(Uri url) => new MemoryStream(GetByteArrayByUrl(url), writable: false);

    public byte[] GetByteArrayByUrl(Uri url)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!url.IsAbsoluteUri || !url.IsFile || url.IsUnc || !string.IsNullOrEmpty(url.Host))
            throw Denied("Only local file resources are permitted.");

        var path = Path.GetFullPath(url.LocalPath);
        var relative = Path.GetRelativePath(_root, path);
        if (relative is "." or ".." || Path.IsPathRooted(relative) ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal) ||
            relative.Contains(':'))
            throw Denied("Resources must remain within the Markdown document directory.");

        // Do not follow symbolic links or Windows reparse points within the permitted root.
        var current = _root;
        RejectLink(current);
        foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            current = Path.Combine(current, segment);
            RejectLink(current);
        }

        if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
            throw Denied("A resource must be a regular file.");

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = stream.Length;
        if (length > MaximumResourceBytes || _totalBytes + length > MaximumTotalResourceBytes)
            throw Denied("Markdown resource byte limit exceeded.");

        var data = new byte[checked((int)length)];
        const int chunkSize = 64 * 1024;
        for (var offset = 0; offset < data.Length; offset += chunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.ReadExactly(data.AsSpan(offset, Math.Min(chunkSize, data.Length - offset)));
        }

        cancellationToken.ThrowIfCancellationRequested();
        _totalBytes += length;
        return data;
    }

    internal void ThrowIfDenied()
    {
        // pdfHTML can catch resource exceptions and continue. Fail the complete operation rather than
        // publishing a silently incomplete PDF after a resource-policy violation.
        cancellationToken.ThrowIfCancellationRequested();
        if (_denial is not null)
            throw new InvalidDataException(_denial);
    }

    private void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw Denied("Symbolic links and reparse points are not permitted for Markdown resources.");
    }

    private InvalidDataException Denied(string message)
    {
        _denial ??= message;
        return new InvalidDataException(message);
    }
}
