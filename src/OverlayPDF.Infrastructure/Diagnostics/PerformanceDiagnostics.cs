using System.Diagnostics;

namespace OverlayPDF.Diagnostics;

/// <summary>
/// Optional, fixed-name rendering phases. No activity is allocated when no listener samples the source.
/// </summary>
public static class PerformanceDiagnostics
{
    /// <summary>The activity source used by OverlayPDF's optional performance profiler.</summary>
    public const string SourceName = "OverlayPDF.Performance";

    private static readonly ActivitySource Source = new(SourceName);

    /// <summary>Starts a phase for an interested diagnostic listener.</summary>
    public static Activity? StartPhase(string name) => Source.StartActivity(name);
}
