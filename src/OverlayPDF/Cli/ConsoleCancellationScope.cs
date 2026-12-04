namespace OverlayPDF.Cli;

internal sealed class ConsoleCancellationScope : IDisposable
{
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _source = new();
    private bool _disposed;

    internal ConsoleCancellationScope()
    {
        Token = _source.Token;
        Console.CancelKeyPress += OnCancelKeyPress;
    }

    internal CancellationToken Token { get; }

    internal void RequestCancellation()
    {
        lock (_gate)
        {
            if (!_disposed)
                _source.Cancel();
        }
    }

    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
    {
        args.Cancel = true;
        RequestCancellation();
    }

    public void Dispose()
    {
        Console.CancelKeyPress -= OnCancelKeyPress;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _source.Dispose();
        }
    }
}
