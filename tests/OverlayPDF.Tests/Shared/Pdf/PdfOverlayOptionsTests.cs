namespace OverlayPDF.Tests.Shared.Pdf;

[TestClass]
public sealed class PdfOverlayOptionsTests
{
    [TestMethod]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void Validate_InvalidMargin_RejectsConfiguration(float value)
    {
        var options = CreateOptions() with { LeftMarginPoints = value };
        Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void Validate_MissingFontFamily_RejectsConfiguration(string fontFamily)
    {
        var options = CreateOptions() with { DefaultFontFamily = fontFamily };
        Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    public void Validate_UnknownAlignment_RejectsConfiguration()
    {
        var options = CreateOptions() with { PageNumberAlignment = (PageNumberAlignment)999 };
        Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    public void Validate_UnknownFitPolicy_RejectsConfiguration()
    {
        var options = CreateOptions() with { ExistingPdfTemplateFit = (ExistingPdfTemplateFit)999 };
        Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    [DataRow(float.NaN, 842f)]
    [DataRow(595f, float.PositiveInfinity)]
    [DataRow(0f, 842f)]
    [DataRow(595f, 0f)]
    [DataRow(120f, 842f)]
    [DataRow(595f, 108f)]
    public void ValidateForPage_InvalidDimensionsOrMargins_RejectsConfiguration(float width, float height)
    {
        var options = CreateOptions();
        Assert.ThrowsExactly<InvalidOperationException>(() => options.ValidateForPage(width, height));
    }

    [TestMethod]
    public void ValidateForPage_FirstPageMarginsConsumeHeight_RejectsConfiguration()
    {
        var options = CreateOptions() with { FirstPageTopMarginPoints = 420, FirstPageBottomMarginPoints = 422 };
        Assert.ThrowsExactly<InvalidOperationException>(() => options.ValidateForPage(595, 842));
    }

    private static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };
}
