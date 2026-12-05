using iText.Html2pdf;
using iText.IO.Font;
using iText.IO.Font.Constants;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Layout.Font;
using OverlayPDF.Markdown;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Fonts;

[TestClass]
public sealed class StandardFontRegistrationTests
{
    [TestMethod]
    public void AddTo_PreservesAllStandardFontDescriptorsAndOrder()
    {
        var original = CreateOriginalProvider();
        var candidate = CreateCandidateProvider();

        FontInfo[] expected = [.. original.GetFontSet().GetFonts()];
        FontInfo[] actual = [.. candidate.GetFontSet().GetFonts()];

        Assert.HasCount(14, actual);
        // FontInfo equality includes name, encoding and Unicode range, but not the descriptor or alias.
        Assert.AreSequenceEqual(expected, actual);
        for (var i = 0; i < expected.Length; i++)
        {
            var before = expected[i];
            var after = actual[i];
            Assert.AreEqual(before.GetAlias(), after.GetAlias());
            Assert.IsNull(after.GetEncoding());

            var beforeDescriptor = before.GetDescriptor();
            var afterDescriptor = after.GetDescriptor();
            Assert.AreEqual(beforeDescriptor.GetFontName(), afterDescriptor.GetFontName());
            Assert.AreEqual(beforeDescriptor.GetFullNameLowerCase(), afterDescriptor.GetFullNameLowerCase());
            Assert.AreEqual(beforeDescriptor.GetFamilyNameLowerCase(), afterDescriptor.GetFamilyNameLowerCase());
            Assert.AreEqual(beforeDescriptor.GetFamilyName2LowerCase(), afterDescriptor.GetFamilyName2LowerCase());
            Assert.AreEqual(beforeDescriptor.GetFontWeight(), afterDescriptor.GetFontWeight());
            Assert.AreEqual(beforeDescriptor.GetStyle(), afterDescriptor.GetStyle());
            Assert.AreEqual(beforeDescriptor.GetItalicAngle(), afterDescriptor.GetItalicAngle());
            Assert.AreEqual(beforeDescriptor.IsBold(), afterDescriptor.IsBold());
            Assert.AreEqual(beforeDescriptor.IsItalic(), afterDescriptor.IsItalic());
            Assert.AreEqual(beforeDescriptor.IsMonospace(), afterDescriptor.IsMonospace());
        }
    }

    [TestMethod]
    public void AddTo_SeparateProvidersReuseProgramsButNotDocumentFonts()
    {
        var first = CreateCandidateProvider();
        var second = CreateCandidateProvider();
        FontInfo[] firstFonts = [.. first.GetFontSet().GetFonts()];
        FontInfo[] secondFonts = [.. second.GetFontSet().GetFonts()];

        Assert.AreNotSame(first.GetFontSet(), second.GetFontSet());
        Assert.AreSequenceEqual(firstFonts, secondFonts);
        foreach (var (firstInfo, secondInfo) in firstFonts.Zip(secondFonts))
        {
            var firstFont = first.GetPdfFont(firstInfo);
            var secondFont = second.GetPdfFont(secondInfo);
            Assert.AreNotSame(firstFont, secondFont);
            Assert.AreSame(firstFont.GetFontProgram(), secondFont.GetFontProgram());
            Assert.AreSame(FontProgramFactory.CreateFont(firstInfo.GetFontName(), cached: true), firstFont.GetFontProgram());
        }
    }

    [TestMethod]
    public void AddTo_PreCancelled_DoesNotRegisterFonts()
    {
        var provider = new FontProvider();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => StandardFontRegistration.AddTo(provider, cancellation.Token));
        Assert.IsEmpty(provider.GetFontSet().GetFonts());
    }

    [TestMethod]
    [DataRow("Courier", "normal", "normal", "Courier café", false)]
    [DataRow("Courier", "bold", "normal", "Courier bold café", false)]
    [DataRow("Courier", "normal", "italic", "Courier italic café", false)]
    [DataRow("Courier", "bold", "italic", "Courier bold italic café", false)]
    [DataRow("Helvetica", "normal", "normal", "Helvetica café", false)]
    [DataRow("Helvetica", "bold", "normal", "Helvetica bold café", false)]
    [DataRow("Helvetica", "normal", "italic", "Helvetica italic café", false)]
    [DataRow("Helvetica", "bold", "italic", "Helvetica bold italic café", false)]
    [DataRow("Times-Roman", "normal", "normal", "Times café", false)]
    [DataRow("Times", "bold", "normal", "Times bold café", false)]
    [DataRow("Times", "normal", "italic", "Times italic café", false)]
    [DataRow("Times", "bold", "italic", "Times bold italic café", false)]
    [DataRow("Symbol", "normal", "normal", "Symbol αβΩ", false)]
    [DataRow("ZapfDingbats", "normal", "normal", "Dingbats ✓", false)]
    [DataRow("'Missing Family', Helvetica, serif", "normal", "normal", "Fallback café € Ω", false)]
    [DataRow("SyntheticAlias, Helvetica", "normal", "normal", "Alias café", true)]
    public void AddTo_HtmlConversion_MatchesOriginalTextFontsAndPositions(
        string family, string weight, string style, string sample, bool withAlias)
    {
        var original = CreateOriginalProvider();
        var candidate = CreateCandidateProvider();
        if (withAlias)
        {
            // A second registration of an existing program with a distinct encoding and alias
            // exercises FontSet precedence without relying on installed or private font files.
            var program = FontProgramFactory.CreateFont(StandardFonts.TIMES_ROMAN);
            Assert.IsTrue(original.GetFontSet().AddFont(program, PdfEncodings.WINANSI, "SyntheticAlias"));
            Assert.IsTrue(candidate.GetFontSet().AddFont(program, PdfEncodings.WINANSI, "SyntheticAlias"));
            Assert.AreSequenceEqual(original.GetFontSet().GetFonts(), candidate.GetFontSet().GetFonts());
        }

        var html = $"""
            <html><body>
            <p style="font-family: Helvetica">OverlayPDF probe</p>
            <p style="font-family: {family}; font-weight: {weight}; font-style: {style}">{sample}</p>
            </body></html>
            """;

        var expected = RenderText(original, html);
        var actual = RenderText(candidate, html);

        Assert.Contains("OverlayPDF probe", string.Concat(expected.Select(entry => entry.Text)));
        Assert.AreSequenceEqual(expected, actual);
    }

    private static FontProvider CreateOriginalProvider()
    {
        var provider = new FontProvider();
        provider.AddStandardPdfFonts();
        return provider;
    }

    private static FontProvider CreateCandidateProvider()
    {
        var provider = new FontProvider();
        StandardFontRegistration.AddTo(provider, CancellationToken.None);
        return provider;
    }

    private static IReadOnlyList<TextEntry> RenderText(FontProvider provider, string html)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfWriter(output))
        using (var document = new PdfDocument(writer))
            HtmlConverter.ConvertToPdf(html, document, new ConverterProperties().SetFontProvider(provider));

        using var input = new MemoryStream(output.ToArray());
        using var reader = new PdfReader(input);
        using var reopened = new PdfDocument(reader);
        Assert.AreEqual(1, reopened.GetNumberOfPages());
        var listener = new TextListener();
        new PdfCanvasProcessor(listener).ProcessPageContent(reopened.GetPage(1));
        Assert.IsNotEmpty(listener.Entries);
        return listener.Entries;
    }

    private sealed record TextEntry(string Text, string? FontName, float StartX, float StartY, float EndX, float EndY);

    private sealed class TextListener : IEventListener
    {
        private readonly List<TextEntry> _entries = [];

        internal IReadOnlyList<TextEntry> Entries => _entries;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT || data is not TextRenderInfo text)
                return;

            var baseline = text.GetBaseline();
            var start = baseline.GetStartPoint();
            var end = baseline.GetEndPoint();
            var name = text.GetFont().GetPdfObject().GetAsName(PdfName.BaseFont)?.GetValue();
            _entries.Add(new(text.GetText(), name, start.Get(0), start.Get(1), end.Get(0), end.Get(1)));
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_TEXT];
    }
}
