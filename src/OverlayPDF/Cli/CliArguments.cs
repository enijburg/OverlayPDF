namespace OverlayPDF.Cli;

internal sealed record CliArguments(string InputPath, string? TemplateName, bool NoTemplate)
{
    internal static CliArguments Parse(string[] args)
    {
        string? input = null;
        string? template = null;
        var noTemplate = false;
        var positionalOnly = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!positionalOnly && arg == "--")
            {
                positionalOnly = true;
                continue;
            }

            if (!positionalOnly && (arg.Equals("--template", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-t", StringComparison.OrdinalIgnoreCase)))
            {
                if (template is not null || i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    throw new ArgumentException("Specify exactly one template name after --template or -t.");
                template = args[++i];
                continue;
            }

            if (!positionalOnly && (arg.StartsWith("--template=", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("-t=", StringComparison.OrdinalIgnoreCase)))
            {
                if (template is not null)
                    throw new ArgumentException("Specify only one template.");
                template = arg[(arg.IndexOf('=') + 1)..];
                continue;
            }

            if (!positionalOnly && (arg.Equals("--no-template", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--no-template=true", StringComparison.OrdinalIgnoreCase)))
            {
                noTemplate = true;
                continue;
            }

            if (!positionalOnly && arg.StartsWith('-'))
                throw new ArgumentException($"Unknown option: {arg}.");
            if (input is not null)
                throw new ArgumentException("Specify exactly one input file.");
            input = arg;
        }

        if (string.IsNullOrWhiteSpace(input))
            throw new ArgumentException("No input file specified.");
        if (template is not null && string.IsNullOrWhiteSpace(template))
            throw new ArgumentException("The template name must not be empty.");
        if (template is not null && noTemplate)
            throw new ArgumentException("--template and --no-template cannot be combined.");

        var path = Path.GetFullPath(input);
        var extension = Path.GetExtension(path);
        if (!extension.Equals(".md", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .md and .pdf inputs are supported.");
        if (noTemplate && !extension.Equals(".md", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("--no-template is supported only for Markdown inputs.");

        return new(path, template, noTemplate);
    }
}
