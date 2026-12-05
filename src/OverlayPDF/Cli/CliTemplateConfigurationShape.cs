using System.Reflection;
using Microsoft.Extensions.Configuration;

namespace OverlayPDF.Cli;

internal static class CliTemplateConfigurationShape
{
    // ConfigurationBinder may ignore a scalar supplied where an object is expected.
    // The opt-in authoring command checks public DTO shape before normal binding.
    internal static void Validate(IConfigurationSection section, Type type)
    {
        if (section.Value is not null)
            throw new InvalidOperationException($"Configuration section '{section.Path}' must be an object.");

        foreach (var child in section.GetChildren())
        {
            var property = type.GetProperty(child.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property is null)
                throw new InvalidOperationException($"Unknown configuration setting '{child.Path}'.");

            if (property.PropertyType == typeof(Dictionary<string, string>))
            {
                if (child.Value is not null)
                    throw new InvalidOperationException($"Configuration section '{child.Path}' must be an object of named string values.");
                foreach (var entry in child.GetChildren())
                    ValidateScalar(entry);
            }
            else if (property.PropertyType.IsClass && property.PropertyType != typeof(string))
                Validate(child, property.PropertyType);
            else
                ValidateScalar(child);
        }
    }

    private static void ValidateScalar(IConfigurationSection section)
    {
        if (section.GetChildren().Any())
            throw new InvalidOperationException($"Configuration setting '{section.Path}' must be a scalar value.");
    }
}
