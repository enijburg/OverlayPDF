# Digital signature fields

OverlayPDF supports two distinct field types in Markdown-generated PDFs:

| Fence | Blank signature cells | Other blank cells |
| --- | --- | --- |
| `signatures` | Editable text fields (`/FT /Tx`) | Editable text fields |
| `digital-signatures` | Unsigned native signature fields (`/FT /Sig`) on exact Signature or Digital Signature rows | Editable text fields |

Use the original `signatures` fence for typing names or print-and-sign workflows. Use `digital-signatures` for documents intended for an external certificate-signing application. The two forms may coexist. Neither creates a cryptographic signature during generation.

## Authoring

~~~~markdown
```digital-signatures
## Approval

| Field | Manager | Director |
| --- | --- | --- |
| Name | ... | ... |
| Signature | ... | ... |
| Date | ... | ... |
```
~~~~

Only a complete top-level fence with no arguments is recognized. Row labels are case-insensitive after removing bold Markdown markers; blank cells and the legacy ellipsis placeholders become form fields. Prefilled values remain static text. Malformed digital-signatures tables and data rows with a different column count from the header are rejected rather than silently dropping requested cells. Use explicit leading and trailing pipes for empty cells. Native fields use the same document-wide field-name registry as text fields, with dots replaced by underscores to keep native names flat. Repeated names receive deterministic suffixes. Arbitrary HTML form fields are not selected by a substring match.

## Configuration

Inside the selected template's `MarkdownLayout`:

```json
{
  "DigitalSignatures": {
    "WidthPercent": 98,
    "HeightPoints": 75,
    "BorderWidthPoints": 1,
    "BorderColor": "#777777"
  }
}
```

All settings are optional. Width is a percentage of the available table cell; height and border are PDF points. `BackgroundColor` may be a three- or six-digit hexadecimal RGB colour; omit it for transparency. Border width zero disables the border. Actual dimensions follow pdfHTML's table layout. The border must fit the actual widget rectangle; invalid geometry fails rendering.

## Rendering and publication

The Markdown preprocessor records the exact native field names while generating temporary text-input layout placeholders. The finalizer reopens only the final content PDF and replaces each recorded empty, single-widget text field with an iText `SignatureFormFieldBuilder` field at the same page and rectangle. A blank form XObject gives the unsigned widget its configured border and optional background. The AcroForm signature-exists flag is set; no signature value, signature dictionary, certificate, or private key is created.

The finalizer runs after numbered-TOC pagination stabilizes, in the existing standalone finalization or stationery stamping pass. It preserves other text fields, internal links, named destinations, page geometry and bookmarks. Missing, populated, ambiguous or invalid placeholders cause rendering failure instead of silently publishing a document without the requested field. Cancellation and errors retain the previous destination under the existing atomic publication contract.

## Signing workflow

1. Generate the PDF with all content, stationery, page numbers and signature fields finalized.
2. Open the PDF in an external application that supports certificate-based signing of existing AcroForm signature fields.
3. Select the intended unsigned field and complete signing with that application's certificate and trust workflow.
4. Verify the resulting signatures using the signing application or a dedicated verifier.

An unsigned signature field is not a digital signature, and its presence says nothing about identity, certificate trust, signature validity or legal qualification. Browser PDF viewers vary in support for certificate signing. The chosen signing application and certificate workflow must be validated separately. OverlayPDF intentionally does not store certificates, perform signing or verify signatures. Its existing stamping path rejects signed or certified PDFs; apply all stationery before signing.

## Implementation and tests

The production code uses the existing iText dependency. Feature tests inspect the serialized field type, absent signature value, unique names, widget page/geometry/appearance, mixed text fields, and preservation of navigation and publication semantics. A test-only signing round trip uses an ephemeral in-memory self-signed certificate to verify that an existing generated field can be signed while retaining the other fields and widget geometry. This verifies cryptographic integrity, not certificate trust or compatibility with every external viewer. External signing compatibility should be confirmed with the intended signing application.

- [iText digital signatures documentation](https://kb.itextpdf.com/itext/digital-signatures)
- [Adobe digital signatures documentation](https://www.adobe.com/devnet-docs/acrobatetk/tools/DigSig/index.html)
