namespace OverlayPDF.Cli;

internal enum CliExitCode
{
    Success = 0,
    UnexpectedFailure = 1,
    InvalidArguments = 2,
    InvalidConfiguration = 3,
    InputUnavailable = 4,
    ProcessingFailed = 5,
    OutputUnavailable = 6,
    Cancelled = 130
}
