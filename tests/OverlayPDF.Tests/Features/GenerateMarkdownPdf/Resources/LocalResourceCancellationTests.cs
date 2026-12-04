using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Resources;

[TestClass]
public sealed class LocalResourceCancellationTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_PreCancelled_DoesNotEvaluateResourcePolicyOrOpenFile(bool stream)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var retriever = new LocalMarkdownResourceRetriever(Path.GetTempPath(), cancellation.Token);
        var uri = new Uri("https://example.invalid/resource");

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            if (stream)
            {
                using var result = retriever.GetInputStreamByUrl(uri);
            }
            else
            {
                retriever.GetByteArrayByUrl(uri);
            }
        });

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    [TestMethod]
    public void Read_MultipleChunks_PreservesExactResourceBytes()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cancel-");
        try
        {
            var path = Path.Combine(directory.FullName, "asset.bin");
            var bytes = new byte[128 * 1024 + 3];
            new Random(42).NextBytes(bytes);
            File.WriteAllBytes(path, bytes);
            using var cancellation = new CancellationTokenSource();
            var retriever = new LocalMarkdownResourceRetriever(directory.FullName, cancellation.Token);

            Assert.AreSequenceEqual(bytes, retriever.GetByteArrayByUrl(new Uri(path)));

            // pdfHTML may swallow callback errors. The final policy check must still observe cancellation.
            cancellation.Cancel();
            var exception = Assert.ThrowsExactly<OperationCanceledException>(retriever.ThrowIfDenied);
            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
