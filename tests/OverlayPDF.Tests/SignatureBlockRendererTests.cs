using iText.Forms;
using iText.Html2pdf;
using iText.Kernel.Pdf;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests;

/// <summary>
/// Tests for converting HTML with signature blocks to PDF with AcroForm fields.
/// </summary>
[TestClass]
public sealed class SignatureBlockRendererTests
{
    [TestMethod]
    public void ConvertSignatureBlockHtmlToPdf_WithAcroForm_Success()
    {
        // Arrange
        var html = GetTestSignatureBlockHtml();
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_signature_block_{Guid.NewGuid()}.pdf");

        try
        {
            // Act
            ConvertHtmlToPdfWithAcroForm(html, outputPath);

            // Assert
            Assert.IsTrue(File.Exists(outputPath), "PDF file should be created");

            // Verify the PDF contains AcroForm fields
            using var pdfDoc = new PdfDocument(new PdfReader(outputPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);

            Assert.IsNotNull(acroForm);

            var fields = acroForm.GetAllFormFields();
            Assert.IsNotEmpty(fields);

            // Verify expected fields exist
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

            // Verify field count matches expected (10 fields total)
            Assert.HasCount(10, fields);
        }
        finally
        {
            // Cleanup
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [TestMethod]
    public void ConvertSignatureBlockHtmlToPdf_CanFillFields()
    {
        // Arrange
        var html = GetTestSignatureBlockHtml();
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_signature_filled_{Guid.NewGuid()}.pdf");
        var filledOutputPath = Path.Combine(Path.GetTempPath(), $"test_signature_filled_result_{Guid.NewGuid()}.pdf");

        try
        {
            // Act - Create PDF with form fields
            ConvertHtmlToPdfWithAcroForm(html, outputPath);

            // Fill in the form fields
            using (var pdfDoc = new PdfDocument(new PdfReader(outputPath), new PdfWriter(filledOutputPath)))
            {
                var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);
                Assert.IsNotNull(acroForm);

                // Fill in some test data
                acroForm.GetField("ApprovalSignatures_ProjectManager_Name")?.SetValue("Alice Johnson");
                acroForm.GetField("ApprovalSignatures_ProjectManager_Signature")?.SetValue("A. Johnson");
                acroForm.GetField("ApprovalSignatures_ProjectManager_Date")?.SetValue("2025-01-20");
                acroForm.GetField("ApprovalSignatures_Director_Name")?.SetValue("Bob Williams");
                acroForm.GetField("ApprovalSignatures_Director_Signature")?.SetValue("B. Williams");
                acroForm.GetField("ApprovalSignatures_Director_Date")?.SetValue("2025-01-20");
            }

            // Assert - Verify filled values
            using (var pdfDoc = new PdfDocument(new PdfReader(filledOutputPath)))
            {
                var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);
                Assert.IsNotNull(acroForm);

                var fields = acroForm.GetAllFormFields();
                Assert.AreEqual("Alice Johnson", fields["ApprovalSignatures_ProjectManager_Name"].GetValueAsString());
                Assert.AreEqual("A. Johnson", fields["ApprovalSignatures_ProjectManager_Signature"].GetValueAsString());
                Assert.AreEqual("2025-01-20", fields["ApprovalSignatures_ProjectManager_Date"].GetValueAsString());
                Assert.AreEqual("Bob Williams", fields["ApprovalSignatures_Director_Name"].GetValueAsString());
                Assert.AreEqual("B. Williams", fields["ApprovalSignatures_Director_Signature"].GetValueAsString());
                Assert.AreEqual("2025-01-20", fields["ApprovalSignatures_Director_Date"].GetValueAsString());
            }
        }
        finally
        {
            // Cleanup
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
            if (File.Exists(filledOutputPath))
            {
                File.Delete(filledOutputPath);
            }
        }
    }

    /// <summary>
    /// Converts HTML to PDF with AcroForm support enabled.
    /// </summary>
    private static void ConvertHtmlToPdfWithAcroForm(string html, string outputPath)
    {
        using var writer = new PdfWriter(outputPath);
        using var pdfDoc = new PdfDocument(writer);

        var properties = new ConverterProperties();
        properties.SetCreateAcroForm(true);

        HtmlConverter.ConvertToPdf(html, pdfDoc, properties);
    }

    /// <summary>
    /// Returns the test signature block HTML generated from markdown using SignatureBlockRenderer.
    /// </summary>
    private static string GetTestSignatureBlockHtml()
    {
        var markdown = """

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
                       | **Date** | 2025-01-15 | ... |

                       """;

        var renderer = new SignatureBlockRenderer();
        return renderer.ProcessSignatureBlock(markdown);
    }

    [TestMethod]
    public void ProcessSignatureBlock_WithEmptyHeaderPlaceholders_Success()
    {
        // Arrange
        var markdown = """

                       ## Approval Signatures

                       |               | Project Manager  | Director |
                       |---------------|------------------|----------|
                       | **Name**      |                  |          |
                       | **Signature** |                  |          |
                       | **Date**      |                  |          |

                       ---

                       ## Client Signatures

                       |               | Client Representative | Witness |
                       |---------------|-----------------------|---------|
                       | **Name**      | John Smith            |         |
                       | **Signature** |                       |         |
                       | **Date**      | 2025-01-15            |         |

                       """;
        var renderer = new SignatureBlockRenderer();

        // Act
        var html = renderer.ProcessSignatureBlock(markdown);

        // Assert
        Assert.Contains("<table", html);
        Assert.Contains("ApprovalSignatures_ProjectManager_Name", html);
        Assert.Contains("ApprovalSignatures_Director_Name", html);
        Assert.Contains("ClientSignatures_ClientRepresentative_Name", html);
        Assert.Contains("ClientSignatures_Witness_Name", html);

        // Verify empty headers are handled with non-breaking spaces
        Assert.Contains("&nbsp;", html);

        // Convert to PDF and verify fields exist
        var outputPath = Path.Combine(Path.GetTempPath(), $"test_empty_headers_{Guid.NewGuid()}.pdf");
        try
        {
            ConvertHtmlToPdfWithAcroForm(html, outputPath);

            using var pdfDoc = new PdfDocument(new PdfReader(outputPath));
            var acroForm = PdfAcroForm.GetAcroForm(pdfDoc, false);
            Assert.IsNotNull(acroForm);

            var fields = acroForm.GetAllFormFields();

            // All fields should be created even with empty headers in first column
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
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }
}
