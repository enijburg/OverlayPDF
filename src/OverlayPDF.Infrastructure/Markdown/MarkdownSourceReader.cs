using System.Text;

namespace OverlayPDF.Markdown;

internal static class MarkdownSourceReader
{
    internal const int MaximumSourceBytes = 32 * 1024 * 1024;
    private const int ChunkSize = 64 * 1024;

    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Utf16LittleEndian = new UnicodeEncoding(false, false, true);
    private static readonly Encoding Utf16BigEndian = new UnicodeEncoding(true, false, true);
    private static readonly Encoding Utf32LittleEndian = new UTF32Encoding(false, false, true);
    private static readonly Encoding Utf32BigEndian = new UTF32Encoding(true, false, true);

    internal static string Read(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = stream.Length;
        if (length > MaximumSourceBytes)
            throw new InvalidDataException("Markdown source exceeds the 32 MiB byte limit.");

        var data = new byte[checked((int)length)];
        for (var offset = 0; offset < data.Length; offset += ChunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.ReadExactly(data.AsSpan(offset, Math.Min(ChunkSize, data.Length - offset)));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Markdown source changed while it was being read.");

        var (encoding, skip) = DetectEncoding(data);
        try
        {
            var text = encoding.GetString(data.AsSpan(skip));
            cancellationToken.ThrowIfCancellationRequested();
            return text;
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Markdown source contains invalid encoded text.", ex);
        }
    }

    private static (Encoding Encoding, int Offset) DetectEncoding(ReadOnlySpan<byte> data)
    {
        // Check UTF-32 before UTF-16, since the little-endian BOMs overlap.
        if (data.StartsWith<byte>([0xff, 0xfe, 0x00, 0x00]))
            return (Utf32LittleEndian, 4);
        if (data.StartsWith<byte>([0x00, 0x00, 0xfe, 0xff]))
            return (Utf32BigEndian, 4);
        if (data.StartsWith<byte>([0xef, 0xbb, 0xbf]))
            return (Utf8, 3);
        if (data.StartsWith<byte>([0xff, 0xfe]))
            return (Utf16LittleEndian, 2);
        if (data.StartsWith<byte>([0xfe, 0xff]))
            return (Utf16BigEndian, 2);

        return (Utf8, 0);
    }
}
