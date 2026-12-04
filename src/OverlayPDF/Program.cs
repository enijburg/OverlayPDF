using OverlayPDF.Cli;

using var cancellation = new ConsoleCancellationScope();
return (int)CliApplication.Run(args, cancellationToken: cancellation.Token);
