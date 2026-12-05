using System.Text;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Markdown;

[TestClass]
public sealed class MarkdownSourceReaderTests
{
    [TestMethod]
    [DataRow("utf8")]
    [DataRow("utf8-bom")]
    [DataRow("utf16-le")]
    [DataRow("utf16-be")]
    [DataRow("utf32-le")]
    [DataRow("utf32-be")]
    public void Read_UnicodeEncoding_PreservesAllScalars(string encodingName)
    {
        Encoding encoding = encodingName switch
        {
            "utf8-bom" => new UTF8Encoding(true, true),
            "utf16-le" => new UnicodeEncoding(false, true, true),
            "utf16-be" => new UnicodeEncoding(true, true, true),
            "utf32-le" => new UTF32Encoding(false, true, true),
            "utf32-be" => new UTF32Encoding(true, true, true),
            _ => new UTF8Encoding(false, true)
        };
        var directory = Directory.CreateTempSubdirectory("overlaypdf-source-");
        try
        {
            // Exercise the 64 KiB read boundary, including non-BMP characters.
            var source = new string('a', 65_535) + "café € 😀 𝄞";
            var path = Path.Combine(directory.FullName, "source.md");
            byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(source)];
            File.WriteAllBytes(path, bytes);

            Assert.AreEqual(source, MarkdownSourceReader.Read(path, CancellationToken.None));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("C328")]
    [DataRow("EFBBBFC328")]
    [DataRow("FFFE00D8")]
    [DataRow("FEFFD800")]
    [DataRow("FFFE000000001100")]
    [DataRow("0000FEFF00110000")]
    public void Read_InvalidEncodedText_RejectsRatherThanReplacingCharacters(string bytes)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-source-");
        try
        {
            var path = Path.Combine(directory.FullName, "source.md");
            File.WriteAllBytes(path, Convert.FromHexString(bytes));

            var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
                MarkdownSourceReader.Read(path, CancellationToken.None));
            Assert.IsInstanceOfType<DecoderFallbackException>(exception.InnerException);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_SourceOverByteLimit_RejectsBeforeAllocatingSource()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-source-");
        try
        {
            var path = Path.Combine(directory.FullName, "source.md");
            using (var stream = File.Create(path))
                stream.SetLength(MarkdownSourceReader.MaximumSourceBytes + 1L);

            var exception = Assert.ThrowsExactly<InvalidDataException>(() =>
                MarkdownSourceReader.Read(path, CancellationToken.None));
            Assert.Contains("32 MiB", exception.Message);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_PreCancelled_DoesNotOpenMissingSource()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.md");
        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            MarkdownSourceReader.Read(path, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }
}
