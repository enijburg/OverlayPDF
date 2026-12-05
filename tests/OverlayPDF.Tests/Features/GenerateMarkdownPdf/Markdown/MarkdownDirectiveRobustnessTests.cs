using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Markdown;

[TestClass]
public sealed class MarkdownDirectiveRobustnessTests
{
    [TestMethod]
    [DataRow("```text\n[Date]\n----\n```")]
    [DataRow("````markdown\n```mermaid\nflowchart TD\nA-->B\n```\n----\n````")]
    [DataRow("~~~text\n[Date]\n----\n~~~")]
    [DataRow("    [Date]\n    ----")]
    [DataRow("```mermaid\nflowchart TD\nA-->B\n----")]
    [DataRow("```mermaid\nflowchart TD\nA-->B\n----\n")]
    [DataRow("```text\n[Date]")]
    [DataRow("~~~signatures\n| Field | Manager |\n| --- | --- |\n| Name | [Date] |\n----")]
    [DataRow("```text [Date]")]
    [DataRow("> ```text\n> [Date]\n> ----")]
    [DataRow("```timeline example\nsection Work\nTask :t1, 2025-01-01, 1d\n```")]
    [DataRow("> ```mermaid\n> flowchart TD\n> A-->B\n> ```")]
    [DataRow("<pre>\n[Date]\n----\n</pre>")]
    public void ProcessMarkdown_LiteralBlocks_DoNotExecuteDirectives(string markdown)
    {
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);

        Assert.AreEqual(markdown.Replace("\n", Environment.NewLine), result.Text);
        Assert.IsFalse(result.HasSignatureBlocks);
    }

    [TestMethod]
    public void ProcessMarkdown_UnclosedNestedFence_DoesNotProtectFollowingTopLevelContent()
    {
        const string literal = "> ```text\n> [Date]\n> ----";
        var markdown = literal + "\n\nOutside [Date]\n\n----\n\nAfter";
        var result = CreateProcessor().ProcessMarkdown(markdown);

        Assert.Contains(literal.Replace("\n", Environment.NewLine), result);
        Assert.Contains("Outside " + DateTime.Now.ToString("d"), result);
        Assert.Contains("<div style=\"page-break-after: always;\"></div>", result);
        Assert.Contains("After", result);
    }

    [TestMethod]
    public void ProcessMarkdown_InlineCodeAndLiteralFence_PreserveTextWhileProseIsProcessed()
    {
        const string markdown = "Date: [Date]\n\n`[Date]`\n\n```text\n----\n[Date]\n```\n\n----\n\nAfter";
        var result = CreateProcessor().ProcessMarkdown(markdown);

        Assert.Contains("Date: " + DateTime.Now.ToString("d"), result);
        Assert.Contains("`[Date]`", result);
        Assert.Contains("```text\n----\n[Date]\n```".Replace("\n", Environment.NewLine), result);
        Assert.Contains("<div style=\"page-break-after: always;\"></div>", result);
        Assert.DoesNotContain("\r\r\n", result);
    }

    [TestMethod]
    [DataRow("```", "signatures")]
    [DataRow("````", "signatures")]
    [DataRow("~~~~", "SIGNATURES")]
    [DataRow("```", " signatures")]
    public void Preprocess_ClosedSignatureFence_EnablesForms(string fence, string language)
    {
        var markdown = $"{fence}{language}\n## Approval\n\n| Field | Manager |\n| --- | --- |\n| Name | ... |\n{fence}";
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);

        Assert.IsTrue(result.HasSignatureBlocks);
        Assert.Contains("name=\"Approval_Manager_Name\"", result.Text);
        Assert.DoesNotContain(fence, result.Text);
        Assert.DoesNotContain("\r\r\n", result.Text);
    }

    [TestMethod]
    public void Preprocess_CodeExampleContainingSignatureFence_DoesNotEnableForms()
    {
        const string markdown = "````markdown\n```signatures\n| Field | Manager |\n| --- | --- |\n| Name | ... |\n```\n````";
        var result = CreateProcessor().Preprocess(markdown, CancellationToken.None);

        Assert.IsFalse(result.HasSignatureBlocks);
        Assert.AreEqual(markdown.Replace("\n", Environment.NewLine), result.Text);
    }

    [TestMethod]
    public void ProcessMarkdown_MixedLineEndings_ProducesPlatformNewlines()
    {
        const string markdown = "Before\r\nSecond\rThird\nFourth";
        Assert.AreEqual(string.Join(Environment.NewLine, "Before", "Second", "Third", "Fourth"),
            CreateProcessor().ProcessMarkdown(markdown));
    }

    private static MarkdownProcessor CreateProcessor() => new(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
}
