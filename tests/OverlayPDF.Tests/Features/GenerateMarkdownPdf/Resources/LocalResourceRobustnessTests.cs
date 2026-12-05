using System.Buffers.Binary;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Resources;

[TestClass]
public sealed class LocalResourceRobustnessTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_MissingResource_RecordsFailureEvenIfConverterSwallowsException(bool stream)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);
            var missing = new Uri(Path.Combine(directory.FullName, "missing.png"));

            var failure = Assert.ThrowsExactly<InvalidDataException>(() =>
            {
                if (stream)
                {
                    using var result = retriever.GetInputStreamByUrl(missing);
                }
                else
                {
                    retriever.GetByteArrayByUrl(missing);
                }
            });
            Assert.IsInstanceOfType<IOException>(failure.InnerException);

            var existing = Path.Combine(directory.FullName, "asset.bin");
            File.WriteAllBytes(existing, [1, 2, 3]);
            Assert.AreSequenceEqual<byte>([1, 2, 3], retriever.GetByteArrayByUrl(new Uri(existing)));

            var recorded = Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
            Assert.AreEqual(failure.Message, recorded.Message);
            Assert.AreSame(failure.InnerException, recorded.InnerException);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_DirectoryResource_IsRejected()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);
            var asset = directory.CreateSubdirectory("assets");

            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(asset.FullName)));
            Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_CumulativeByteLimit_IsEnforcedAcrossRepeatedReads()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var path = Path.Combine(directory.FullName, "asset.bin");
            using (var stream = File.Create(path))
                stream.SetLength(LocalMarkdownResourceRetriever.MaximumResourceBytes);
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);
            var uri = new Uri(path);
            var allowedReads = LocalMarkdownResourceRetriever.MaximumTotalResourceBytes /
                LocalMarkdownResourceRetriever.MaximumResourceBytes;
            for (var i = 0; i < allowedReads; i++)
                Assert.HasCount(LocalMarkdownResourceRetriever.MaximumResourceBytes, retriever.GetByteArrayByUrl(uri));

            retriever.ThrowIfDenied();
            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(uri));
            Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(0, 100)]
    [DataRow(100, 0)]
    [DataRow(8001, 5000)]
    [DataRow(100000, 100000)]
    public void Read_PngInvalidOrExcessiveDimensions_RejectsBeforeDecoding(int width, int height)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var path = Path.Combine(directory.FullName, "image.png");
            File.WriteAllBytes(path, CreatePngHeader(width, height));
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);

            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(path)));
            Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("truncated")]
    [DataRow("length")]
    [DataRow("type")]
    public void Read_PngInvalidHeader_RejectsResource(string defect)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var path = Path.Combine(directory.FullName, "image.png");
            var data = CreatePngHeader(100, 100);
            if (defect == "truncated")
                data = data[..8];
            else if (defect == "length")
                data[11] = 12;
            else
                data[12] = (byte)'X';
            File.WriteAllBytes(path, data);
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);

            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(path)));
            Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_PngHeaderAtPixelLimit_PassesBytesUnchangedToDecoder()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var path = Path.Combine(directory.FullName, "image.png");
            var data = CreatePngHeader(8000, 5000);
            File.WriteAllBytes(path, data);
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);

            // The resource policy checks the header; the actual decoder owns complete PNG validation.
            Assert.AreSequenceEqual(data, retriever.GetByteArrayByUrl(new Uri(path)));
            retriever.ThrowIfDenied();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static byte[] CreatePngHeader(int width, int height)
    {
        var data = new byte[33];
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        signature.CopyTo(data);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8, 4), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12, 4));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20, 4), (uint)height);
        return data;
    }
}
