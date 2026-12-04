using System.Buffers.Binary;
using iText.StyledXmlParser.Resolver.Resource;

namespace OverlayPDF.Markdown;

// pdfHTML 6.3.0 still exposes the old interface. Limit the compatibility exception to this declaration.
#pragma warning disable CS0618
internal sealed class LocalMarkdownResourceRetriever(string baseDirectory, CancellationToken cancellationToken = default) : IResourceRetriever
#pragma warning restore CS0618
{
    internal const int MaximumResourceBytes = 16 * 1024 * 1024;
    internal const int MaximumTotalResourceBytes = 64 * 1024 * 1024;
    internal const ulong MaximumPngPixels = 40_000_000;
    private static ReadOnlySpan<byte> PngSignature => [137, 80, 78, 71, 13, 10, 26, 10];
    private readonly string _root = Path.GetFullPath(baseDirectory);
    private long _totalBytes;
    private InvalidDataException? _denial;

    public Stream GetInputStreamByUrl(Uri url) => new MemoryStream(GetByteArrayByUrl(url), writable: false);

    public byte[] GetByteArrayByUrl(Uri url)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return ReadLocalResource(url);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw Denied("Unable to read local Markdown resource.", ex);
        }
    }

    private byte[] ReadLocalResource(Uri url)
    {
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
        if (stream.ReadByte() != -1)
            throw Denied("Markdown resource changed while it was being read.");

        ValidatePngDimensions(data);
        _totalBytes += length;
        return data;
    }

    internal void ThrowIfDenied()
    {
        // pdfHTML can catch resource exceptions and continue. Fail the complete operation rather than
        // publishing a silently incomplete PDF after a resource-policy violation.
        cancellationToken.ThrowIfCancellationRequested();
        if (_denial is not null)
            throw new InvalidDataException(_denial.Message, _denial.InnerException);
    }

    private void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw Denied("Symbolic links and reparse points are not permitted for Markdown resources.");
    }

    private void ValidatePngDimensions(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith(PngSignature))
            return;

        // A small compressed PNG can declare an enormous decoded pixel buffer.
        // Validate its mandatory IHDR before giving the bytes to the image decoder.
        if (data.Length < 33 || BinaryPrimitives.ReadUInt32BigEndian(data[8..12]) != 13 ||
            !data[12..16].SequenceEqual("IHDR"u8))
            throw Denied("Invalid PNG image header.");

        var width = BinaryPrimitives.ReadUInt32BigEndian(data[16..20]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[20..24]);
        if (width == 0 || height == 0 || (ulong)width * height > MaximumPngPixels)
            throw Denied("PNG image dimensions exceed the supported pixel limit or are invalid.");
    }

    private InvalidDataException Denied(string message, Exception? innerException = null)
    {
        InvalidDataException exception = new(message, innerException);
        _denial ??= exception;
        return exception;
    }
}
