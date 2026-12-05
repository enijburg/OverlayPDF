using OverlayPDF.Domain;

namespace OverlayPDF.Cli;

internal sealed record CliArguments(
    DocumentInput? Document,
    string? TemplateName,
    bool NoTemplate,
    PdfOutput? ExplicitOutput = null,
    bool OverwriteExisting = true,
    DocumentPath? ConfigurationFile = null,
    bool ListTemplates = false,
    IReadOnlyList<DocumentInput>? CompositionInputs = null,
    CliMetadataOverrides? MetadataOverrides = null,
    bool ValidateTemplates = false)
{
    internal DocumentInput Input => Document ?? throw new InvalidOperationException("This command has no input document.");

    internal static CliArguments Parse(string[] args)
    {
        List<string> inputs = [];
        string? template = null;
        string? output = null;
        string? config = null;
        bool? overwrite = null;
        var noTemplate = false;
        var listTemplates = false;
        var validateTemplates = false;
        var compose = false;
        CliMetadataOverrides metadata = new();
        var positionalOnly = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!positionalOnly && arg == "--")
            {
                positionalOnly = true;
                continue;
            }

            if (!positionalOnly && arg.StartsWith('-'))
            {
                if (arg.Equals("--no-template=true", StringComparison.OrdinalIgnoreCase))
                {
                    noTemplate = true;
                    continue;
                }

                var separator = arg.IndexOf('=');
                var option = separator < 0 ? arg : arg[..separator];
                switch (option.ToLowerInvariant())
                {
                    case "--template" or "-t":
                        template = ReadOptionValue(args, ref i, separator, template, "--template");
                        break;
                    case "--output" or "-o":
                        output = ReadOptionValue(args, ref i, separator, output, "--output");
                        break;
                    case "--config" or "-c":
                        config = ReadOptionValue(args, ref i, separator, config, "--config");
                        break;
                    case "--title":
                        metadata.Title = ReadOptionValue(args, ref i, separator, metadata.Title, "--title");
                        break;
                    case "--author":
                        metadata.Author = ReadOptionValue(args, ref i, separator, metadata.Author, "--author");
                        break;
                    case "--subject":
                        metadata.Subject = ReadOptionValue(args, ref i, separator, metadata.Subject, "--subject");
                        break;
                    case "--keywords":
                        metadata.Keywords = ReadOptionValue(args, ref i, separator, metadata.Keywords, "--keywords");
                        break;
                    case "--metadata-policy":
                        if (metadata.Policy.HasValue)
                            throw new ArgumentException("Specify only one metadata policy.");
                        metadata.Policy = CliMetadataOverrides.ParsePolicy(ReadOptionValue(args, ref i, separator, null, "--metadata-policy"));
                        break;
                    case "--xmp" or "--no-xmp" when separator < 0:
                        if (metadata.WriteXmp.HasValue)
                            throw new ArgumentException("Specify only one XMP creation policy.");
                        metadata.WriteXmp = option.Equals("--xmp", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "--property":
                        metadata.AddProperty(ReadOptionValue(args, ref i, separator, null, "--property"));
                        break;
                    case "--no-template" when separator < 0:
                        noTemplate = true;
                        break;
                    case "--compose" when separator < 0:
                        compose = true;
                        break;
                    case "--validate-templates" when separator < 0:
                        if (validateTemplates)
                            throw new ArgumentException("Specify --validate-templates only once.");
                        validateTemplates = true;
                        break;
                    case "--list-templates" when separator < 0:
                        listTemplates = true;
                        break;
                    case "--overwrite" or "--no-overwrite" when separator < 0:
                        if (overwrite.HasValue)
                            throw new ArgumentException("Specify only one overwrite policy.");
                        overwrite = option.Equals("--overwrite", StringComparison.OrdinalIgnoreCase);
                        break;
                    default:
                        throw new ArgumentException($"Unknown option: {arg}.");
                }
                continue;
            }

            inputs.Add(arg);
        }

        var configurationFile = config is null ? null : DocumentPath.Create(config);
        if (listTemplates)
        {
            if (inputs.Count != 0 || template is not null || noTemplate || output is not null || overwrite.HasValue || compose || metadata.IsSpecified || validateTemplates)
                throw new ArgumentException("--list-templates may only be combined with --config.");
            return new(null, null, false, ConfigurationFile: configurationFile, ListTemplates: true);
        }

        if (validateTemplates)
        {
            if (inputs.Count != 0 || output is not null || overwrite.HasValue || compose || metadata.IsSpecified)
                throw new ArgumentException("--validate-templates accepts only --config and an optional --template or --no-template selection.");
            if (template is not null && noTemplate)
                throw new ArgumentException("--template and --no-template cannot be combined.");

            return new(null, template, noTemplate, ConfigurationFile: configurationFile, ValidateTemplates: true);
        }

        if (inputs.Count == 0 || inputs.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("No input file specified.");
        if (compose && (inputs.Count < 2 || output is null))
            throw new ArgumentException("--compose requires at least two input files and an explicit --output.");
        if (!compose && inputs.Count != 1)
            throw new ArgumentException("Specify exactly one input file or use --compose.");
        if (template is not null && noTemplate)
            throw new ArgumentException("--template and --no-template cannot be combined.");

        DocumentInput[] documents = [.. inputs.Select(DocumentInput.Create)];
        var document = documents[0];
        if (!compose && noTemplate && document.Kind != DocumentKind.Markdown)
            throw new ArgumentException("--no-template is supported only for Markdown inputs.");

        var overwriteExisting = overwrite ?? true;
        var explicitOutput = output is null ? null : PdfOutput.Create(output, overwriteExisting);
        if (explicitOutput is not null &&
            documents.Any(source => explicitOutput.Path.Value.Equals(source.Path.Value,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
            throw new ArgumentException("The output PDF cannot overwrite the input document.");

        return new(document, template, noTemplate, explicitOutput, overwriteExisting, configurationFile,
            CompositionInputs: compose ? Array.AsReadOnly(documents) : null,
            MetadataOverrides: metadata.IsSpecified ? metadata : null);
    }

    private static string ReadOptionValue(string[] args, ref int index, int separator, string? currentValue, string option)
    {
        if (currentValue is not null)
            throw new ArgumentException($"Specify only one {option} value.");

        string value;
        if (separator >= 0)
            value = args[index][(separator + 1)..];
        else
        {
            if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                throw new ArgumentException($"Specify a value after {option}.");
            value = args[++index];
        }

        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"The {option} value must not be empty.");
        return value;
    }
}
