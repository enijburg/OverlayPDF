using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests;

/// <summary>
/// Tests for PdfGenerator's signature block generation functionality.
/// </summary>
[TestClass]
public sealed class PdfGeneratorSignatureTests
{
    [TestMethod]
    public void GeneratePdfFromMarkdown_WithSignatureBlock_CreatesAcroFormFields()
    {
        // Arrange
        var markdownPath = Path.Combine(Path.GetTempPath(), $"test_signatures_{Guid.NewGuid()}.md");
        var outputPdfPath = Path.Combine(Path.GetTempPath(), $"test_signatures_output_{Guid.NewGuid()}.pdf");

        var markdownContent = """
                              # Test Document

                              ## Introduction
                              This document contains signature blocks.

                              ```signatures
                              ## Approval Signatures

                              | Field | Project Manager | Director |
                              |-------|----------------|----------|
                              | **Name** | ... | ... |
                              | **Signature** | ... | ... |
                              | **Date** | ... | ... |

                              ---

                              ## Client Signatures

                              | Field | Client Representative | Witness |
                              |-------|----------------------|---------|
                              | **Name** | John Smith | ... |
                              | **Signature** | ... | ... |
                              | **Date** | [Date] | ... |
                              ```

                              ## Conclusion
                              Document ends here.

                              """;

        File.WriteAllText(markdownPath, markdownContent);

        try
        {
            var pdfGenerator = CreatePdfGenerator();

            // Act
            pdfGenerator.GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            // Assert
            Assert.IsTrue(File.Exists(outputPdfPath), "PDF file should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);

            Assert.IsNotNull(acroForm);

            var fields = acroForm.GetAllFormFields();
            Assert.IsNotEmpty(fields);

            // Verify expected signature fields exist
            Assert.Contains("ApprovalSignatures_ProjectManager_Name", fields.Keys);
            Assert.Contains("ApprovalSignatures_ProjectManager_Signature", fields.Keys);
            Assert.Contains("ApprovalSignatures_ProjectManager_Date", fields.Keys);
            Assert.Contains("ApprovalSignatures_Director_Name", fields.Keys);
            Assert.Contains("ApprovalSignatures_Director_Signature", fields.Keys);
            Assert.Contains("ApprovalSignatures_Director_Date", fields.Keys);
            Assert.Contains("ClientSignatures_Witness_Name", fields.Keys);
            Assert.Contains("ClientSignatures_ClientRepresentative_Signature", fields.Keys);
            Assert.Contains("ClientSignatures_Witness_Signature", fields.Keys);
            Assert.Contains("ClientSignatures_Witness_Date", fields.Keys);

            // Verify field count (10 editable fields)
            Assert.HasCount(10, fields);
        }
        finally
        {
            // Cleanup
            if (File.Exists(markdownPath))
            {
                File.Delete(markdownPath);
            }
            if (File.Exists(outputPdfPath))
            {
                File.Delete(outputPdfPath);
            }
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithMultipleSignatureBlocks_CreatesAllFields()
    {
        // Arrange
        var markdownPath = Path.Combine(Path.GetTempPath(), $"test_multiple_sigs_{Guid.NewGuid()}.md");
        var outputPdfPath = Path.Combine(Path.GetTempPath(), $"test_multiple_sigs_output_{Guid.NewGuid()}.pdf");

        var markdownContent = """
                              # Multi-Signature Document

                              ```signatures
                              ## Internal Approval

                              | Field | Manager | Executive |
                              |-------|---------|-----------|
                              | **Name** | ... | ... |
                              | **Date** | ... | ... |
                              ```

                              Some content between signature blocks.

                              ```signatures
                              ## External Approval

                              | Field | Partner | Auditor |
                              |-------|---------|---------|
                              | **Name** | ... | ... |
                              | **Signature** | ... | ... |
                              ```

                              """;

        File.WriteAllText(markdownPath, markdownContent);

        try
        {
            var pdfGenerator = CreatePdfGenerator();

            // Act
            pdfGenerator.GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            // Assert
            Assert.IsTrue(File.Exists(outputPdfPath), "PDF file should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);

            Assert.IsNotNull(acroForm);

            var fields = acroForm.GetAllFormFields();
            Assert.IsNotEmpty(fields);

            // First block fields
            Assert.Contains("InternalApproval_Manager_Name", fields.Keys);
            Assert.Contains("InternalApproval_Executive_Name", fields.Keys);
            Assert.Contains("InternalApproval_Manager_Date", fields.Keys);
            Assert.Contains("InternalApproval_Executive_Date", fields.Keys);

            // Second block fields
            Assert.Contains("ExternalApproval_Partner_Name", fields.Keys);
            Assert.Contains("ExternalApproval_Auditor_Name", fields.Keys);
            Assert.Contains("ExternalApproval_Partner_Signature", fields.Keys);
            Assert.Contains("ExternalApproval_Auditor_Signature", fields.Keys);

            // Total: 8 fields (4 from each block)
            Assert.HasCount(8, fields);
        }
        finally
        {
            // Cleanup
            if (File.Exists(markdownPath))
            {
                File.Delete(markdownPath);
            }
            if (File.Exists(outputPdfPath))
            {
                File.Delete(outputPdfPath);
            }
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_SignatureFieldsCanBeFilled()
    {
        // Arrange
        var markdownPath = Path.Combine(Path.GetTempPath(), $"test_fill_sigs_{Guid.NewGuid()}.md");
        var outputPdfPath = Path.Combine(Path.GetTempPath(), $"test_fill_sigs_output_{Guid.NewGuid()}.pdf");
        var filledPdfPath = Path.Combine(Path.GetTempPath(), $"test_fill_sigs_filled_{Guid.NewGuid()}.pdf");

        var markdownContent = """
                              # Fillable Signature Document

                              ```signatures
                              ## Approvals

                              | Field | Approver |
                              |-------|----------|
                              | **Name** | ... |
                              | **Title** | ... |
                              | **Signature** | ... |
                              | **Date** | ... |
                              ```

                              """;

        File.WriteAllText(markdownPath, markdownContent);

        try
        {
            var pdfGenerator = CreatePdfGenerator();

            // Act - Generate PDF
            pdfGenerator.GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            // Fill the form fields
            using (var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath), new PdfWriter(filledPdfPath)))
            {
                var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);
                Assert.IsNotNull(acroForm);

                acroForm.GetField("Approvals_Approver_Name")?.SetValue("Jane Doe");
                acroForm.GetField("Approvals_Approver_Title")?.SetValue("Senior Manager");
                acroForm.GetField("Approvals_Approver_Signature")?.SetValue("J. Doe");
                acroForm.GetField("Approvals_Approver_Date")?.SetValue("2025-01-20");
            }

            // Assert - Verify filled values
            using (var pdfDoc = new PdfDocument(new PdfReader(filledPdfPath)))
            {
                var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);
                Assert.IsNotNull(acroForm);

                var fields = acroForm.GetAllFormFields();
                Assert.AreEqual("Jane Doe", fields["Approvals_Approver_Name"].GetValueAsString());
                Assert.AreEqual("Senior Manager", fields["Approvals_Approver_Title"].GetValueAsString());
                Assert.AreEqual("J. Doe", fields["Approvals_Approver_Signature"].GetValueAsString());
                Assert.AreEqual("2025-01-20", fields["Approvals_Approver_Date"].GetValueAsString());
            }
        }
        finally
        {
            // Cleanup
            if (File.Exists(markdownPath))
            {
                File.Delete(markdownPath);
            }
            if (File.Exists(outputPdfPath))
            {
                File.Delete(outputPdfPath);
            }
            if (File.Exists(filledPdfPath))
            {
                File.Delete(filledPdfPath);
            }
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithPrefilledValues_MixesFieldsAndStaticText()
    {
        // Arrange
        var markdownPath = Path.Combine(Path.GetTempPath(), $"test_prefilled_{Guid.NewGuid()}.md");
        var outputPdfPath = Path.Combine(Path.GetTempPath(), $"test_prefilled_output_{Guid.NewGuid()}.pdf");

        var markdownContent = """
                              # Mixed Signature Document

                              ```signatures
                              ## Review

                              | Field | Reviewer | Manager |
                              |-------|----------|---------|
                              | **Name** | Alice Smith | ... |
                              | **Status** | Approved | ... |
                              | **Date** | 2025-01-15 | ... |
                              ```

                              """;

        File.WriteAllText(markdownPath, markdownContent);

        try
        {
            var pdfGenerator = CreatePdfGenerator();

            // Act
            pdfGenerator.GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            // Assert
            Assert.IsTrue(File.Exists(outputPdfPath), "PDF file should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);

            Assert.IsNotNull(acroForm);

            var fields = acroForm.GetAllFormFields();

            // Only 3 fields should be editable (Manager columns)
            // The Reviewer column has pre-filled values, so no form fields
            Assert.HasCount(3, fields);
            Assert.Contains("Review_Manager_Name", fields.Keys);
            Assert.Contains("Review_Manager_Status", fields.Keys);
            Assert.Contains("Review_Manager_Date", fields.Keys);
        }
        finally
        {
            // Cleanup
            if (File.Exists(markdownPath))
            {
                File.Delete(markdownPath);
            }
            if (File.Exists(outputPdfPath))
            {
                File.Delete(outputPdfPath);
            }
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithoutSignatureBlocks_NoAcroFormFields()
    {
        // Arrange
        var markdownPath = Path.Combine(Path.GetTempPath(), $"test_no_sigs_{Guid.NewGuid()}.md");
        var outputPdfPath = Path.Combine(Path.GetTempPath(), $"test_no_sigs_output_{Guid.NewGuid()}.pdf");

        var markdownContent = """
                              # Regular Document

                              ## Section 1
                              This is a regular markdown document without any signature blocks.

                              ## Section 2
                              Just normal content here.

                              """;

        File.WriteAllText(markdownPath, markdownContent);

        try
        {
            var pdfGenerator = CreatePdfGenerator();

            // Act
            pdfGenerator.GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            // Assert
            Assert.IsTrue(File.Exists(outputPdfPath), "PDF file should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);

            // No form fields should exist
            if (acroForm != null)
            {
                var fields = acroForm.GetAllFormFields();
                Assert.IsEmpty(fields);
            }
        }
        finally
        {
            // Cleanup
            if (File.Exists(markdownPath))
            {
                File.Delete(markdownPath);
            }
            if (File.Exists(outputPdfPath))
            {
                File.Delete(outputPdfPath);
            }
        }
    }

    private static PdfGenerator CreatePdfGenerator()
    {
        var options = Options.Create(new PdfOverlayOptions
        {
            TemplateDirectory = Path.GetTempPath(),
            DefaultFontFamily = "Helvetica",
            FontsDirectory = null,
            FirstPageTemplate = "dummy.pdf",
            ContinuationPageTemplate = "dummy.pdf"
        });

        var timelineRenderer = new Markdown.TimelineRenderer();
        var signatureBlockRenderer = new SignatureBlockRenderer();

        var flowchartRenderer = new FlowchartRenderer();
        var mermaidRenderer = new MermaidRenderer(Microsoft.Extensions.Logging.Abstractions.NullLogger<MermaidRenderer>.Instance, flowchartRenderer);
        var markdownProcessor = new Markdown.MarkdownProcessor(timelineRenderer, signatureBlockRenderer, mermaidRenderer);

        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<PdfGenerator>.Instance;

        return new PdfGenerator(options, markdownProcessor, logger);
    }
}
