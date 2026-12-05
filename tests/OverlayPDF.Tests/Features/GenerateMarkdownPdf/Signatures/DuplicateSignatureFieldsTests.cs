using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Signatures;

[TestClass]
public sealed class DuplicateSignatureFieldsTests
{
    [TestMethod]
    public void GeneratePdf_RepeatedNamesAcrossBlocks_AreIndependentlyFillable()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-signatures-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var filled = Path.Combine(directory.FullName, "filled.pdf");
            const string block = """
                ```signatures
                ## Approval

                | Field | Manager |
                | --- | --- |
                | Name | ... |
                | Name | ... |
                ```
                """;
            File.WriteAllText(source, $"{block}\n\n----\n\n{block}");
            var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
            var generator = new PdfGenerator(Options.Create(PdfTestFixtures.CreateOptions()), processor,
                NullLogger<PdfGenerator>.Instance);
            generator.GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using (var document = new PdfDocument(new PdfReader(output), new PdfWriter(filled)))
            {
                var form = PdfAcroForm.GetAcroForm(document, false);
                Assert.IsNotNull(form);
                var fields = form.GetAllFormFields();
                Assert.HasCount(4, fields);
                fields["Approval_Manager_Name"].SetValue("First");
                fields["Approval_Manager_Name_2"].SetValue("Second");
                fields["Approval_Manager_Name_3"].SetValue("Third");
                fields["Approval_Manager_Name_4"].SetValue("Fourth");
            }

            using var result = new PdfDocument(new PdfReader(filled));
            var resultForm = PdfAcroForm.GetAcroForm(result, false);
            Assert.IsNotNull(resultForm);
            var values = resultForm.GetAllFormFields();
            Assert.AreEqual("First", values["Approval_Manager_Name"].GetValueAsString());
            Assert.AreEqual("Second", values["Approval_Manager_Name_2"].GetValueAsString());
            Assert.AreEqual("Third", values["Approval_Manager_Name_3"].GetValueAsString());
            Assert.AreEqual("Fourth", values["Approval_Manager_Name_4"].GetValueAsString());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void ProcessSignatureBlock_SuffixCollision_AllocatesNextUnusedFieldName()
    {
        const string source = """
            ## Approval

            | Field | Manager |
            | --- | --- |
            | Name | ... |
            | Name_2 | ... |
            | Name | ... |
            """;

        var html = SignatureBlockRenderer.ProcessSignatureBlock(source);

        Assert.Contains("name=\"Approval_Manager_Name\"", html);
        Assert.Contains("name=\"Approval_Manager_Name_2\"", html);
        Assert.Contains("name=\"Approval_Manager_Name_3\"", html);
    }
}
