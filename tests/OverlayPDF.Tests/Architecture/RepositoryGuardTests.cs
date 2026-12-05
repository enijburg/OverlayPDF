using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OverlayPDF.Tests.Architecture;

[TestClass]
public sealed class RepositoryGuardTests
{
    [TestMethod]
    public void AuthoredSources_MatchNamespaceOwnership()
    {
        var root = FindRoot();
        List<string> violations = [];
        string[] projects = ["src/OverlayPDF.Domain", "src/OverlayPDF.Application", "src/OverlayPDF.Infrastructure", "src/OverlayPDF", "tests/OverlayPDF.Tests"];
        foreach (var project in projects)
        {
            var directory = Path.Combine(root, project);
            var projectName = Path.GetFileName(directory);
            var projectFile = XDocument.Load(Path.Combine(directory, $"{projectName}.csproj"));
            var rootNamespace = projectFile.Descendants("RootNamespace").SingleOrDefault()?.Value ?? projectName;
            foreach (var file in AuthoredFiles(directory, "*.cs"))
            {
                var syntax = Parse(file);
                if (syntax.Members.Count == 0 || syntax.Members.OfType<GlobalStatementSyntax>().Any())
                    continue;

                var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
                var expected = string.Join(".", new[] { rootNamespace }.Concat(relative.Split('/').SkipLast(1)));
                var namespaces = syntax.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
                if (namespaces.Length != 1 || namespaces[0] is not FileScopedNamespaceDeclarationSyntax ||
                    namespaces[0].Name.ToString() != expected)
                    violations.Add($"{relative}: expected file-scoped namespace {expected}");
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void TestSources_RespectVerticalSliceOwnership()
    {
        var root = FindRoot();
        var testRoot = Path.Combine(root, "tests", "OverlayPDF.Tests");
        var applicationRoot = Path.Combine(root, "src", "OverlayPDF.Application");
        var slices = Directory.EnumerateDirectories(applicationRoot)
            .Where(directory => Directory.EnumerateFiles(directory, "*Handler.cs").Any())
            .Select(directory => Path.GetFileName(directory))
            .ToHashSet(StringComparer.Ordinal);

        List<string> violations = [];
        foreach (var slice in slices)
        {
            var sliceTests = Path.Combine(testRoot, "Features", slice, "Application");
            if (!Directory.Exists(sliceTests) ||
                !AuthoredFiles(sliceTests, "*Tests.cs").Any())
                violations.Add($"Missing application tests for slice {slice}.");
        }

        foreach (var file in AuthoredFiles(testRoot, "*.cs"))
        {
            var relative = Path.GetRelativePath(testRoot, file).Replace('\\', '/');
            var parts = relative.Split('/');
            if (parts.Length < 2)
            {
                violations.Add($"{relative}: test sources must have an explicit owner.");
                continue;
            }

            var owner = parts[0];
            if (owner == "Features")
            {
                if (parts.Length < 3 || !slices.Contains(parts[1]))
                {
                    violations.Add($"{relative}: unknown application slice.");
                    continue;
                }
            }
            else if (owner is not ("Architecture" or "Cli" or "Domain" or "Shared" or "Properties"))
            {
                violations.Add($"{relative}: unknown test owner.");
                continue;
            }

            var syntax = Parse(file);
            foreach (var directive in syntax.DescendantNodes().OfType<UsingDirectiveSyntax>())
            {
                var name = directive.Name?.ToString() ?? string.Empty;
                if (name.StartsWith("global::", StringComparison.Ordinal))
                    name = name[8..];

                foreach (var slice in slices)
                {
                    var prefix = $"OverlayPDF.Tests.Features.{slice}";
                    if ((name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal)) &&
                        (owner != "Features" || parts[1] != slice))
                        violations.Add($"{relative}: must not depend on test code owned by {slice}.");
                }

                if (owner == "Domain" || (owner == "Features" && parts.Length > 3 && parts[2] == "Application"))
                {
                    if (name is "iText" or "Markdig" ||
                        name.StartsWith("iText.", StringComparison.Ordinal) ||
                        name.StartsWith("Markdig.", StringComparison.Ordinal) ||
                        name.StartsWith("OverlayPDF.Tests.Shared.Pdf", StringComparison.Ordinal))
                        violations.Add($"{relative}: domain and application tests must not use PDF rendering infrastructure.");
                }
            }
        }

        Assert.IsNotEmpty(slices, "At least one application slice must exist.");
        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void ProductionSource_DoesNotSuppressNullableWarnings()
    {
        var root = FindRoot();
        List<string> violations = [];
        foreach (var file in AuthoredFiles(Path.Combine(root, "src"), "*.cs"))
        {
            foreach (var node in Parse(file).DescendantNodes().Where(node => node.IsKind(SyntaxKind.SuppressNullableWarningExpression)))
                violations.Add($"{file}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Projects_RespectReviewedDependencyGraph()
    {
        var root = FindRoot();
        const string domain = "src/OverlayPDF.Domain/OverlayPDF.Domain.csproj";
        const string application = "src/OverlayPDF.Application/OverlayPDF.Application.csproj";
        const string infrastructure = "src/OverlayPDF.Infrastructure/OverlayPDF.Infrastructure.csproj";
        const string cli = "src/OverlayPDF/OverlayPDF.csproj";
        const string tests = "tests/OverlayPDF.Tests/OverlayPDF.Tests.csproj";

        var expectedGraph = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [domain] = [],
            [application] = [domain],
            [infrastructure] = [application, domain],
            [cli] = [application, domain, infrastructure],
            [tests] = [cli, application, domain, infrastructure]
        };

        var paths = AuthoredFiles(root, "*.csproj").Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
        var expected = expectedGraph.Keys.Order(StringComparer.Ordinal).ToArray();
        Assert.AreSequenceEqual(expected, paths);

        foreach (var path in paths)
        {
            var fullPath = Path.Combine(root, path);
            var project = XDocument.Load(fullPath);
            var directory = Path.GetDirectoryName(fullPath) ?? throw new InvalidDataException("Project has no directory.");
            var references = project.Descendants("ProjectReference")
                .Select(node => (string?)node.Attribute("Include") ?? throw new InvalidDataException("Project reference has no Include."))
                .Select(reference => Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(directory, reference))).Replace('\\', '/'))
                .Order(StringComparer.Ordinal).ToArray();

            Assert.AreSequenceEqual([.. expectedGraph[path].Order(StringComparer.Ordinal)], references, path);

            var packages = project.Descendants("PackageReference").ToArray();
            Assert.DoesNotContain(node => node.Attribute("Version") is not null || node.Element("Version") is not null, packages);
            if (path is domain or application)
                Assert.IsEmpty(packages, "Domain and application must not depend on external libraries.");
            if (path == cli)
                Assert.AreSequenceEqual<string?>(["Microsoft.Extensions.Hosting"], [.. packages.Select(node => (string?)node.Attribute("Include"))]);
            if (path != tests)
                Assert.DoesNotContain(node => ((string?)node.Attribute("Include"))?.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) == true, packages);
            else
                Assert.AreEqual("MSTest.Sdk", (string?)project.Root?.Attribute("Sdk"));

            if (path == infrastructure)
                Assert.AreEqual("OverlayPDF", project.Descendants("RootNamespace").Single().Value);
        }

        var solution = XDocument.Load(Path.Combine(root, "OverlayPDF.slnx"));
        var solutionProjects = solution.Descendants("Project").Select(node => (string?)node.Attribute("Path")).Order(StringComparer.Ordinal).ToArray();
        Assert.AreSequenceEqual(expected, solutionProjects);
    }

    [TestMethod]
    public void CoreAndCli_DoNotUseRenderingLibraryNamespaces()
    {
        var root = FindRoot();
        string[] projects = ["OverlayPDF.Domain", "OverlayPDF.Application", "OverlayPDF"];
        List<string> violations = [];

        foreach (var project in projects)
        {
            foreach (var file in AuthoredFiles(Path.Combine(root, "src", project), "*.cs"))
            {
                var syntax = Parse(file);
                foreach (var node in syntax.DescendantNodes().Where(node => node is QualifiedNameSyntax or MemberAccessExpressionSyntax or AliasQualifiedNameSyntax))
                {
                    var name = node.ToString();
                    if (name.StartsWith("global::", StringComparison.Ordinal))
                        name = name[8..];

                    if (name is "iText" or "Markdig" ||
                        name.StartsWith("iText.", StringComparison.Ordinal) ||
                        name.StartsWith("Markdig.", StringComparison.Ordinal) ||
                        (project != "OverlayPDF" && name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal)))
                        violations.Add($"{file}: {name}");
                }
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void ProductionDependencyGraph_DoesNotContainNewtonsoftJson()
    {
        var root = FindRoot();
        var assetsPath = Path.Combine(root, "src", "OverlayPDF", "obj", "project.assets.json");
        using var assets = JsonDocument.Parse(File.ReadAllText(assetsPath));
        List<string> forbidden = [];
        foreach (var library in assets.RootElement.GetProperty("libraries").EnumerateObject())
        {
            if (library.Name.StartsWith("Newtonsoft.Json/", StringComparison.OrdinalIgnoreCase))
                forbidden.Add(library.Name);
        }

        Assert.IsEmpty(forbidden, $"Use System.Text.Json instead: {string.Join(", ", forbidden)}");
    }

    [TestMethod]
    [DataRow("OverlayPDF.Infrastructure")]
    [DataRow("OverlayPDF")]
    public void ProductionDependencyGraph_UsesNet11LoggingAndDependencyInjectionImplementations(string project)
    {
        var assetsPath = Path.Combine(FindRoot(), "src", project, "obj", "project.assets.json");
        using var assets = JsonDocument.Parse(File.ReadAllText(assetsPath));
        string[] libraries = [.. assets.RootElement.GetProperty("libraries").EnumerateObject().Select(library => library.Name)];
        string[] implementationPackages = ["Microsoft.Extensions.Logging", "Microsoft.Extensions.DependencyInjection"];

        foreach (var package in implementationPackages)
        {
            var prefix = package + "/";
            string[] matches = [.. libraries.Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))];
            Assert.HasCount(1, matches, $"{project} must resolve one implementation of {package}.");
            var version = Version.Parse(matches[0][prefix.Length..].Split('-')[0]);
            Version minimum = new(11, 0, 0);
            Assert.IsGreaterThanOrEqualTo(minimum, version, $"{project}: {matches[0]} is not aligned with .NET 11.");
        }
    }

    private static CompilationUnitSyntax Parse(string path) =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(path), CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest), path)
            .GetCompilationUnitRoot();

    private static IEnumerable<string> AuthoredFiles(string root, string pattern) =>
        Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(root, file).Replace('\\', '/').Split('/').Any(part => part is "bin" or "obj" or ".git" or "artifacts"));

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OverlayPDF.slnx")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("OverlayPDF repository root not found.");
    }
}
