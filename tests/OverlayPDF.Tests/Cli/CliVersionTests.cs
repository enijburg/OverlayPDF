using OverlayPDF.Cli;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliVersionTests
{
    [TestMethod]
    public void Version_ReportsInformationalVersionWithoutCommitSuffix()
    {
        Assert.IsNotEmpty(CliApplication.Version);
        Assert.DoesNotContain("+", CliApplication.Version);
        Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--version"]));
    }

    [TestMethod]
    public void Version_WithRenderingArguments_IsRejected()
    {
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--version", "input.md"]));
    }

    [TestMethod]
    public void Version_PreCancelled_ReturnsCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.AreEqual(CliExitCode.Cancelled, CliApplication.Run(["--version"], cancellationToken: cancellation.Token));
    }
}
