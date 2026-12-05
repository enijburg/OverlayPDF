using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using iText.Bouncycastle.Crypto;
using iText.Bouncycastle.X509;
using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Crypto;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Signatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Signatures;

[TestClass]
public sealed class DigitalSignatureSigningCompatibilityTests
{
    [TestMethod]
    public void GeneratedNativeField_CanBeSignedUsingEphemeralCertificate()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-signing-compatibility-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var unsignedPath = Path.Combine(directory.FullName, "unsigned.pdf");
            var signedPath = Path.Combine(directory.FullName, "signed.pdf");
            File.WriteAllText(source, """
                # Approval

                ```digital-signatures
                ## Review

                | Field | Reviewer | Director |
                | --- | --- | --- |
                | Name | ... | ... |
                | Signature | ... | ... |
                ```
                """);

            PdfGenerator generator = new(Options.Create(PdfTestFixtures.CreateOptions()),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
                NullLogger<PdfGenerator>.Instance);
            generator.GeneratePdfFromMarkdown(source, unsignedPath, PageSize.A4);

            const string reviewerField = "Review_Reviewer_Signature";
            const string directorField = "Review_Director_Signature";
            int pageCount;
            Rectangle unsignedRectangle;
            using (var unsigned = new PdfDocument(new PdfReader(unsignedPath)))
            {
                pageCount = unsigned.GetNumberOfPages();
                var form = PdfAcroForm.GetAcroForm(unsigned, false);
                Assert.IsNotNull(form);
                unsignedRectangle = form.GetField(reviewerField).GetWidgets().Single().GetRectangle().ToRectangle();
                Assert.HasCount(2, new SignatureUtil(unsigned).GetBlankSignatureNames());
            }

            // Test-only key material, generated in memory. No certificates, passwords or keys are stored in the repository.
            using var rsa = RSA.Create(2048);
            CertificateRequest request = new("CN=OverlayPDF test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            var privateKey = new PrivateKeyBC(DotNetUtilities.GetRsaKeyPair(rsa).Private);
            var signingCertificate = new X509CertificateBC(new X509CertificateParser().ReadCertificate(certificate.RawData));
            using (var reader = new PdfReader(unsignedPath))
            using (var destination = File.Create(signedPath))
            {
                PdfSigner signer = new(reader, destination, new StampingProperties().UseAppendMode());
                signer.SetSignerProperties(new SignerProperties().SetFieldName(reviewerField));
                signer.SignDetached(new PrivateKeySignature(privateKey, DigestAlgorithms.SHA256),
                    [signingCertificate], null, null, null, 0, PdfSigner.CryptoStandard.CMS);
            }

            using var signed = new PdfDocument(new PdfReader(signedPath));
            Assert.AreEqual(pageCount, signed.GetNumberOfPages());
            var signatures = new SignatureUtil(signed);
            Assert.AreSequenceEqual<string>([reviewerField], [.. signatures.GetSignatureNames()]);
            Assert.AreSequenceEqual<string>([directorField], [.. signatures.GetBlankSignatureNames()]);
            Assert.IsTrue(signatures.SignatureCoversWholeDocument(reviewerField));
            var signature = signatures.ReadSignatureData(reviewerField);
            Assert.IsNotNull(signature);
            Assert.IsTrue(signature.VerifySignatureIntegrityAndAuthenticity());

            // This verifies the cryptographic round trip, not trust in the self-signed test certificate.
            var signedForm = PdfAcroForm.GetAcroForm(signed, false);
            Assert.IsNotNull(signedForm);
            Assert.HasCount(4, signedForm.GetAllFormFields());
            Assert.IsExactInstanceOfType<PdfTextFormField>(signedForm.GetField("Review_Reviewer_Name"));
            Assert.IsExactInstanceOfType<PdfTextFormField>(signedForm.GetField("Review_Director_Name"));
            var signedRectangle = signedForm.GetField(reviewerField).GetWidgets().Single().GetRectangle().ToRectangle();
            Assert.AreEqual(unsignedRectangle.GetX(), signedRectangle.GetX(), 0.1f);
            Assert.AreEqual(unsignedRectangle.GetY(), signedRectangle.GetY(), 0.1f);
            Assert.AreEqual(unsignedRectangle.GetWidth(), signedRectangle.GetWidth(), 0.1f);
            Assert.AreEqual(unsignedRectangle.GetHeight(), signedRectangle.GetHeight(), 0.1f);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
