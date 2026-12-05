using iText.Kernel.Pdf;
using iText.Kernel.XMP;
using OverlayPDF.Utilities;

namespace OverlayPDF.Tests.Shared.Pdf;

[TestClass]
public sealed class PdfMetadataWriterTests
{
    [TestMethod]
    public void Validate_DefaultMetadataIsInactiveAndPreserveDoesNotRequestChanges()
    {
        PdfMetadataOptions options = new();
        options.Validate();
        Assert.IsFalse(options.HasConfiguredValues);
        Assert.IsFalse(options.RequiresApplication);

        var preserve = options with { Policy = PdfMetadataPolicy.Preserve };
        preserve.Validate();
        Assert.IsFalse(preserve.RequiresApplication);
        Assert.IsTrue((options with { Policy = PdfMetadataPolicy.Replace }).RequiresApplication);
        Assert.IsTrue((options with { WriteXmp = true }).RequiresApplication);
    }

    [TestMethod]
    public void Validate_InvalidPoliciesValuesAndCustomNamesAreRejected()
    {
        PdfMetadataOptions[] invalid =
        [
            new() { Policy = (PdfMetadataPolicy)999 },
            new() { Policy = PdfMetadataPolicy.Preserve, Title = "Title" },
            new() { Policy = PdfMetadataPolicy.Preserve, WriteXmp = true },
            new() { Title = " " },
            new() { Author = new string('a', 4097) },
            new() { Subject = "Invalid\u0001" },
            new() { Keywords = "\uD800" },
            new() { CustomProperties = new() { [""] = "Value" } },
            new() { CustomProperties = new() { [new string('A', 65)] = "Value" } },
            new() { CustomProperties = new() { ["1Project"] = "Value" } },
            new() { CustomProperties = new() { ["Project name"] = "Value" } },
            new() { CustomProperties = new() { ["a/b"] = "Value" } },
            new() { CustomProperties = new() { ["pRODUCER"] = "Value" } },
            new() { CustomProperties = new() { ["Title"] = "Value" } },
            new() { CustomProperties = new() { ["Project"] = " " } },
            new() { CustomProperties = new(StringComparer.Ordinal) { ["Project"] = "A", ["project"] = "B" } },
            new()
            {
                CustomProperties = Enumerable.Range(1, 65)
                    .ToDictionary(index => FormattableString.Invariant($"Key{index}"), _ => "Value")
            }
        ];

        foreach (var options in invalid)
            Assert.ThrowsExactly<InvalidOperationException>(options.Validate);

        PdfMetadataOptions valid = new()
        {
            Title = "Rapport \u2014 \u00e9",
            CustomProperties = new() { ["Project-Code_1"] = "A & B <C>" }
        };
        valid.Validate();
        Assert.IsTrue(valid.RequiresApplication);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Apply_NewPdf_WritesInfoAndOptionalXmp(bool writeXmp)
    {
        using MemoryStream stream = new();
        using var writer = new PdfWriter(stream);
        writer.SetCloseStream(false);
        using (var document = new PdfDocument(writer))
        {
            document.AddNewPage();
            PdfMetadataWriter.Apply(document, new()
            {
                Title = "Rapport \u2014 \u00e9",
                Author = "Reviewer",
                Subject = "A & B <C>",
                Keywords = "one; two",
                WriteXmp = writeXmp,
                CustomProperties = new() { ["Project-Code_1"] = "R-42" }
            }, CancellationToken.None);
        }

        stream.Position = 0;
        using var result = new PdfDocument(new PdfReader(stream));
        var info = result.GetDocumentInfo();
        Assert.AreEqual("Rapport \u2014 \u00e9", info.GetTitle());
        Assert.AreEqual("Reviewer", info.GetAuthor());
        Assert.AreEqual("A & B <C>", info.GetSubject());
        Assert.AreEqual("one; two", info.GetKeywords());
        Assert.AreEqual("R-42", info.GetMoreInfo("Project-Code_1"));

        var metadata = result.GetXmpMetadata();
        if (writeXmp)
        {
            Assert.IsNotNull(metadata);
            Assert.AreEqual("Rapport \u2014 \u00e9", metadata.GetLocalizedText(XMPConst.NS_DC, "title", null, XMPConst.X_DEFAULT).GetValue());
            Assert.AreEqual("A & B <C>", metadata.GetLocalizedText(XMPConst.NS_DC, "description", null, XMPConst.X_DEFAULT).GetValue());
            Assert.AreEqual("Reviewer", metadata.GetArrayItem(XMPConst.NS_DC, "creator", 1).GetValue());
            Assert.AreEqual("one; two", metadata.GetPropertyString(XMPConst.NS_PDF, "Keywords"));
            Assert.AreEqual("two", metadata.GetArrayItem(XMPConst.NS_DC, "subject", 2).GetValue());
            Assert.AreEqual("R-42", metadata.GetPropertyString(PdfMetadataWriter.CustomNamespace, "Project-Code_1"));
        }
        else
            Assert.IsNull(metadata);
    }

    [TestMethod]
    public void Apply_Pdf20_UsesXmpWithoutExplicitCreationFlag()
    {
        using MemoryStream stream = new();
        using var writer = new PdfWriter(stream, new WriterProperties().SetPdfVersion(PdfVersion.PDF_2_0));
        writer.SetCloseStream(false);
        using (var document = new PdfDocument(writer))
        {
            document.AddNewPage();
            PdfMetadataWriter.Apply(document, new() { Title = "PDF 2.0 title" }, CancellationToken.None);
        }

        stream.Position = 0;
        using var result = new PdfDocument(new PdfReader(stream));
        var metadata = result.GetXmpMetadata();
        Assert.IsNotNull(metadata);
        Assert.AreEqual("PDF 2.0 title", metadata.GetLocalizedText(XMPConst.NS_DC, "title", null, XMPConst.X_DEFAULT).GetValue());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Apply_ReplaceWithNoValues_ClearsDescriptiveMetadataOnly(bool writeXmp)
    {
        using MemoryStream stream = new();
        using var writer = new PdfWriter(stream);
        writer.SetCloseStream(false);
        using (var document = new PdfDocument(writer))
        {
            document.AddNewPage();
            var info = document.GetDocumentInfo();
            info.SetTitle("Old title").SetAuthor("Old author").SetSubject("Old subject")
                .SetKeywords("old keywords").SetCreator("Original creator");
            info.SetMoreInfo("Project", "Keep this value");
            if (writeXmp)
            {
                var metadata = XMPMetaFactory.Create();
                metadata.SetLocalizedText(XMPConst.NS_DC, "title", XMPConst.X_DEFAULT, XMPConst.X_DEFAULT, "Old title");
                metadata.SetProperty(XMPConst.NS_PDF, "Keywords", "old keywords");
                document.SetXmpMetadata(metadata);
            }

            PdfMetadataWriter.Apply(document, new() { Policy = PdfMetadataPolicy.Replace }, CancellationToken.None);
        }

        stream.Position = 0;
        using var result = new PdfDocument(new PdfReader(stream));
        var finalInfo = result.GetDocumentInfo();
        Assert.IsNull(finalInfo.GetTitle());
        Assert.IsNull(finalInfo.GetAuthor());
        Assert.IsNull(finalInfo.GetSubject());
        Assert.IsNull(finalInfo.GetKeywords());
        Assert.AreEqual("Original creator", finalInfo.GetCreator());
        Assert.AreEqual("Keep this value", finalInfo.GetMoreInfo("Project"));
        var finalMetadata = result.GetXmpMetadata();
        if (writeXmp)
        {
            Assert.IsNotNull(finalMetadata);
            Assert.IsFalse(finalMetadata.DoesPropertyExist(XMPConst.NS_DC, "title"));
            Assert.IsFalse(finalMetadata.DoesPropertyExist(XMPConst.NS_DC, "creator"));
            Assert.IsFalse(finalMetadata.DoesPropertyExist(XMPConst.NS_DC, "description"));
            Assert.IsFalse(finalMetadata.DoesPropertyExist(XMPConst.NS_DC, "subject"));
            Assert.IsFalse(finalMetadata.DoesPropertyExist(XMPConst.NS_PDF, "Keywords"));
        }
        else
            Assert.IsNull(finalMetadata);
    }

    [TestMethod]
    public void Apply_PreCancelled_DoesNotChangeDocumentInfoOrXmp()
    {
        using MemoryStream stream = new();
        using var document = new PdfDocument(new PdfWriter(stream));
        document.AddNewPage();
        document.GetDocumentInfo().SetTitle("Before");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            PdfMetadataWriter.Apply(document, new() { Title = "After", WriteXmp = true }, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.AreEqual("Before", document.GetDocumentInfo().GetTitle());
        Assert.IsNull(document.GetXmpMetadata());
    }
}
