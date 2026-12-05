using OverlayPDF.Cli;

using var cancellation = new ConsoleCancellationScope();
return (int)CliPerformanceProfile.Run(args,
    Environment.GetEnvironmentVariable("OVERLAYPDF_PROFILE") == "1", Console.Error,
    cancellationToken: cancellation.Token);
