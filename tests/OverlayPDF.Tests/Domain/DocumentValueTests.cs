using OverlayPDF.Domain;

namespace OverlayPDF.Tests.Domain;

[TestClass]
public sealed class DocumentValueTests
{
    [TestMethod]
    [DataRow("document.md", DocumentKind.Markdown)]
    [DataRow("document.MD", DocumentKind.Markdown)]
    [DataRow("document.pdf", DocumentKind.Pdf)]
    [DataRow("document.PDF", DocumentKind.Pdf)]
    public void Input_SupportedExtension_NormalizesAndClassifies(string path, DocumentKind kind)
    {
        var input = DocumentInput.Create(path);
        Assert.AreEqual(Path.GetFullPath(path), input.Path.Value);
        Assert.AreEqual(kind, input.Kind);
        Assert.AreEqual(input, DocumentInput.Create(Path.GetFullPath(path)));
    }

    [TestMethod]
    [DataRow("document")]
    [DataRow("document.txt")]
    public void Input_UnsupportedExtension_IsRejected(string path)
    {
        Assert.ThrowsExactly<ArgumentException>(() => DocumentInput.Create(path));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void DocumentPath_EmptyLocation_IsRejected(string path)
    {
        Assert.ThrowsExactly<ArgumentException>(() => DocumentPath.Create(path));
    }

    [TestMethod]
    public void Output_PdfExtension_NormalizesPath()
    {
        var path = Path.Combine("documents", "..", "output.PDF");
        Assert.AreEqual(Path.GetFullPath(path), PdfOutput.Create(path).Path.Value);
    }

    [TestMethod]
    public void Output_OverwritePolicy_IsPartOfDestinationValue()
    {
        var defaultOutput = PdfOutput.Create("output.pdf");
        var protectedOutput = PdfOutput.Create("output.pdf", overwriteExisting: false);

        Assert.IsTrue(defaultOutput.OverwriteExisting);
        Assert.IsFalse(protectedOutput.OverwriteExisting);
        Assert.AreEqual(defaultOutput.Path, protectedOutput.Path);
        Assert.AreNotEqual(defaultOutput, protectedOutput);
    }

    [TestMethod]
    public void Output_NonPdfExtension_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PdfOutput.Create("output.md"));
    }

    [TestMethod]
    public void Stationery_CompletePair_RetainsBothLocations()
    {
        var first = DocumentPath.Create("first.pdf");
        var continuation = DocumentPath.Create("continuation.pdf");

        var pair = new StationeryTemplates(first, continuation);

        Assert.AreEqual(first, pair.First);
        Assert.AreEqual(continuation, pair.Continuation);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow(".")]
    [DataRow("..")]
    [DataRow("subdir/name")]
    [DataRow("subdir\\name")]
    [DataRow("drive:name")]
    [DataRow("name\0")]
    public void TemplateName_UnsafeName_IsRejected(string name)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => TemplateName.Create(name));
    }

    [TestMethod]
    public void TemplateName_ValidName_RetainsValue()
    {
        Assert.AreEqual("Corporate_2026", TemplateName.Create("Corporate_2026").Value);
    }
}
