using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Diagnostics;

namespace OverlayPDF.Cli;

/// <summary>
/// Collects an opt-in, process-local profile without recording document paths or content.
/// </summary>
internal sealed class CliPerformanceProfile : IDisposable
{
    internal const string Prefix = "OVERLAYPDF_PROFILE ";
    private const string StartProperty = "OverlayPDF.Performance.Start";

    private readonly Activity _root;
    private readonly ActivityListener _listener;
    private readonly Lock _gate = new();
    private readonly List<PhaseSample> _phases = [];
    private readonly long _started;
    private readonly long _allocated;
    private readonly int _gen0;
    private readonly int _gen1;
    private readonly int _gen2;

    private CliPerformanceProfile()
    {
        // Give each invocation its own trace even when embedded in a process with ambient activities.
        _root = new Activity("OverlayPDF.Profile")
            .SetIdFormat(ActivityIdFormat.W3C)
            .SetParentId(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom())
            .Start();
        _listener = new()
        {
            ShouldListenTo = static source => source.Name == PerformanceDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> options) =>
                options.TraceId == _root.TraceId ? ActivitySamplingResult.AllData : ActivitySamplingResult.None,
            ActivityStarted = OnStarted,
            ActivityStopped = OnStopped
        };
        ActivitySource.AddActivityListener(_listener);

        _started = Stopwatch.GetTimestamp();
        _allocated = GC.GetTotalAllocatedBytes(precise: true);
        _gen0 = GC.CollectionCount(0);
        _gen1 = GC.CollectionCount(1);
        _gen2 = GC.CollectionCount(2);
    }

    internal static CliExitCode Run(string[] args, bool enabled, TextWriter output,
        IConfiguration? configurationOverrides = null, CancellationToken cancellationToken = default)
    {
        if (!enabled)
            return CliApplication.Run(args, configurationOverrides, cancellationToken);

        using var profile = new CliPerformanceProfile();
        var result = CliApplication.Run(args, configurationOverrides, cancellationToken);
        profile.Write(output, result);
        return result;
    }

    private void OnStarted(Activity activity)
    {
        if (activity.TraceId == _root.TraceId)
            activity.SetCustomProperty(StartProperty,
                new PhaseStart(Stopwatch.GetTimestamp(), GC.GetTotalAllocatedBytes(precise: true)));
    }

    private void OnStopped(Activity activity)
    {
        if (activity.TraceId != _root.TraceId || activity.GetCustomProperty(StartProperty) is not PhaseStart start)
            return;

        var elapsed = Stopwatch.GetElapsedTime(start.Timestamp).TotalMilliseconds;
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - start.Allocated;
        var pages = activity.GetTagItem("pdf.pages") is int count ? count : (int?)null;
        PhaseSample sample = new(activity.OperationName, activity.SpanId.ToHexString(),
            activity.ParentSpanId.ToHexString(), start.Timestamp, elapsed, allocated, pages);
        lock (_gate)
            _phases.Add(sample);
    }

    private void Write(TextWriter output, CliExitCode exitCode)
    {
        var elapsed = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - _allocated;
        var gen0 = GC.CollectionCount(0) - _gen0;
        var gen1 = GC.CollectionCount(1) - _gen1;
        var gen2 = GC.CollectionCount(2) - _gen2;
        PhaseSample[] phases;
        lock (_gate)
            phases = [.. _phases.OrderBy(phase => phase.Timestamp)];

        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("schemaVersion", 1);
            json.WriteNumber("exitCode", (int)exitCode);
            json.WriteString("rootSpanId", _root.SpanId.ToHexString());
            json.WriteNumber("elapsedMilliseconds", elapsed);
            json.WriteNumber("managedAllocatedBytes", allocated);
            json.WriteNumber("gen0Collections", gen0);
            json.WriteNumber("gen1Collections", gen1);
            json.WriteNumber("gen2Collections", gen2);
            json.WriteStartArray("phases");
            foreach (var phase in phases)
            {
                json.WriteStartObject();
                json.WriteString("name", phase.Name);
                json.WriteString("id", phase.Id);
                json.WriteString("parentId", phase.ParentId);
                json.WriteNumber("startMilliseconds", Stopwatch.GetElapsedTime(_started, phase.Timestamp).TotalMilliseconds);
                json.WriteNumber("elapsedMilliseconds", phase.ElapsedMilliseconds);
                json.WriteNumber("managedAllocatedBytes", phase.AllocatedBytes);
                if (phase.Pages is int pages)
                    json.WriteNumber("pdfPages", pages);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }

        try
        {
            output.WriteLine(Prefix + Encoding.UTF8.GetString(buffer.WrittenSpan));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // Diagnostics must not change the result of a command that has already completed.
            // A benchmark requiring a profile will reject the missing record.
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        _root.Dispose();
    }

    private readonly record struct PhaseStart(long Timestamp, long Allocated);
    private sealed record PhaseSample(string Name, string Id, string ParentId, long Timestamp,
        double ElapsedMilliseconds, long AllocatedBytes, int? Pages);
}
