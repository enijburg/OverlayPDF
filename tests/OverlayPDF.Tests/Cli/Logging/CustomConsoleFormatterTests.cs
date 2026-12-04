using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OverlayPDF.Utilities;

namespace OverlayPDF.Tests.Cli.Logging;

[TestClass]
public sealed class CustomConsoleFormatterTests
{
    [TestMethod]
    [DataRow(LogLevel.Trace, "\e[37m")]
    [DataRow(LogLevel.Debug, "\e[36m")]
    [DataRow(LogLevel.Information, "\e[32m")]
    [DataRow(LogLevel.Warning, "\e[33m")]
    [DataRow(LogLevel.Error, "\e[31m")]
    [DataRow(LogLevel.Critical, "\e[35m")]
    [DataRow(LogLevel.None, "\e[0m")]
    public void Write_LogLevel_FormatsMessageAndResetsColor(LogLevel level, string color)
    {
        var formatter = new CustomConsoleFormatter();
        var entry = new LogEntry<string>(level, "coverage", new EventId(1), "message", null, static (state, _) => state);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        formatter.Write(in entry, null, writer);

        Assert.AreEqual($"{level}: {color}message\e[0m{Environment.NewLine}", writer.ToString());
    }
}
