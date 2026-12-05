using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Domain;
using OverlayPDF.Tests.Shared.Application;

namespace OverlayPDF.Tests.Features.ComposeDocuments.Application;

[TestClass]
public sealed class ComposeDocumentsHandlerTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Execute_ForwardsImmutableOrderedInputsAndPolicy(bool withStationery)
    {
        DocumentInput[] inputs = [DocumentInput.Create("first.md"), DocumentInput.Create("second.pdf")];
        var first = inputs[0];
        var output = PdfOutput.Create("result.pdf", overwriteExisting: false);
        var stationery = withStationery ? new StationeryTemplates(DocumentPath.Create("first.pdf"), DocumentPath.Create("next.pdf")) : null;
        var command = new ComposeDocumentsCommand(inputs, output, stationery);
        inputs[0] = DocumentInput.Create("changed.pdf");
        var renderer = new RecordingRenderer();
        using var cancellation = new CancellationTokenSource();

        new ComposeDocumentsHandler(renderer).Execute(command, cancellation.Token);

        Assert.AreEqual("compose", renderer.Operation);
        Assert.IsNotNull(renderer.Inputs);
        Assert.AreEqual(first, renderer.Inputs[0]);
        Assert.AreEqual(inputs[1], renderer.Inputs[1]);
        Assert.AreEqual(output, renderer.Output);
        Assert.AreEqual(stationery, renderer.Stationery);
        Assert.AreEqual(cancellation.Token, renderer.Token);
    }

    [TestMethod]
    public void Command_RequiresAtLeastTwoInputs()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            new ComposeDocumentsCommand([], PdfOutput.Create("result.pdf")));
        Assert.ThrowsExactly<ArgumentException>(() =>
            new ComposeDocumentsCommand([DocumentInput.Create("only.md")], PdfOutput.Create("result.pdf")));
    }

    [TestMethod]
    public void Execute_PreCancelled_DoesNotInvokeRenderer()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var renderer = new RecordingRenderer();
        var command = new ComposeDocumentsCommand([DocumentInput.Create("a.md"), DocumentInput.Create("b.pdf")],
            PdfOutput.Create("result.pdf"));

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            new ComposeDocumentsHandler(renderer).Execute(command, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsNull(renderer.Operation);
    }
}
