using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Signatures;

[TestClass]
public sealed class DigitalSignatureDirectiveTests
{
    private const string Table = """
        ## Approval

        | Field | Reviewer |
        | --- | --- |
        | Name | ... |
        | **Signature** | ... |
        | Digital Signature | |
        | Signature date | ... |
        | Signature | Already provided |
        """;

    [TestMethod]
    public void Validate_RejectsInvalidSignatureAppearance()
    {
        DigitalSignatureOptions defaults = new();
        DigitalSignatureOptions[] invalid =
        [
            defaults with { WidthPercent = 0 },
            defaults with { WidthPercent = 101 },
            defaults with { WidthPercent = float.NaN },
            defaults with { HeightPoints = 0 },
            defaults with { HeightPoints = float.PositiveInfinity },
            defaults with { BorderWidthPoints = -1 },
            defaults with { BorderWidthPoints = 38 },
            defaults with { BorderColor = "red" },
            defaults with { BackgroundColor = "#zzzzzz" }
        ];

        defaults.Validate();
        foreach (var options in invalid)
            Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
        (defaults with { BorderWidthPoints = 0, BackgroundColor = "#abc" }).Validate();
    }

    [TestMethod]
    [DataRow("signatures", false)]
    [DataRow("digital-signatures", true)]
    [DataRow("DIGITAL-SIGNATURES", true)]
    public void Preprocess_RecordsOnlyExplicitNativeFields(string language, bool native)
    {
        var result = CreateProcessor().Preprocess($"```{language}\n{Table}\n```",
            new() { WidthPercent = 80, HeightPoints = 48 }, CancellationToken.None);

        Assert.IsTrue(result.HasSignatureBlocks);
        if (native)
        {
            Assert.AreSequenceEqual<string>(["Approval_Reviewer_Signature", "Approval_Reviewer_DigitalSignature"],
                result.DigitalSignatureFieldNames.ToArray());
            Assert.Contains("width: 80%; height: 48pt", result.Text);
        }
        else
        {
            Assert.IsEmpty(result.DigitalSignatureFieldNames);
            Assert.Contains("width: 98%; height: 100px", result.Text);
            Assert.DoesNotContain("height: 48pt", result.Text);
        }

        Assert.Contains("name=\"Approval_Reviewer_Name\"", result.Text);
        Assert.Contains("name=\"Approval_Reviewer_Signaturedate\"", result.Text);
        Assert.Contains("Already provided", result.Text);
    }

    [TestMethod]
    public void Preprocess_MixedBlocksAndRepeatedNames_UsesOneNameRegistry()
    {
        const string signature = """
            ## Approval

            | Field | Reviewer |
            | --- | --- |
            | Signature | ... |
            """;
        var markdown = $"```signatures\n{signature}\n```\n\n```digital-signatures\n{signature}\n```\n\n~~~digital-signatures\n{signature}\n~~~";
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);

        Assert.AreSequenceEqual<string>(["Approval_Reviewer_Signature_2", "Approval_Reviewer_Signature_3"],
            result.DigitalSignatureFieldNames.ToArray());
        Assert.Contains("name=\"Approval_Reviewer_Signature\"", result.Text);
        Assert.Contains("name=\"Approval_Reviewer_Signature_2\"", result.Text);
        Assert.Contains("name=\"Approval_Reviewer_Signature_3\"", result.Text);
    }

    [TestMethod]
    public void Preprocess_NativeNamesNormalizeDotsAndResolveCollisions()
    {
        const string markdown = """
            ```digital-signatures
            ## Approval.1

            | Field | Dr. Reviewer | Dr_Reviewer |
            | --- | --- | --- |
            | Signature | ... | ... |
            ```
            """;
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);
        Assert.AreSequenceEqual<string>(["Approval_1_Dr_Reviewer_Signature", "Approval_1_Dr_Reviewer_Signature_2"],
            result.DigitalSignatureFieldNames.ToArray());
    }

    [TestMethod]
    [DataRow("```digital-signatures\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |")]
    [DataRow("```digital-signatures example\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |\n```")]
    [DataRow("> ```digital-signatures\n> | Field | Reviewer |\n> | --- | --- |\n> | Signature | ... |\n> ```")]
    [DataRow("````markdown\n```digital-signatures\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |\n```\n````")]
    [DataRow("<pre>\n```digital-signatures\n```\n</pre>")]
    public void Preprocess_LiteralFences_DoNotCreateNativeFieldManifest(string markdown)
    {
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);

        Assert.IsFalse(result.HasSignatureBlocks);
        Assert.IsEmpty(result.DigitalSignatureFieldNames);
        Assert.AreEqual(markdown.Replace("\n", Environment.NewLine), result.Text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("## Missing table")]
    [DataRow("Not a header\nNot a separator")]
    [DataRow("| Field |\n| --- |\n| Signature |")]
    [DataRow("| Field | Reviewer | Director |\n| --- | --- | --- |\n| Signature | ... |")]
    public void Preprocess_MalformedDigitalTable_FailsClosed(string table)
    {
        var processor = CreateProcessor();
        Assert.ThrowsExactly<InvalidDataException>(() =>
            processor.Preprocess($"```digital-signatures\n{table}\n```", CancellationToken.None));
    }

    [TestMethod]
    public void Preprocess_PreCancelled_DoesNotProcessDigitalFields()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var processor = CreateProcessor();

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            processor.Preprocess($"```digital-signatures\n{Table}\n```", new(), cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    private static MarkdownProcessor CreateProcessor() => new(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
}
