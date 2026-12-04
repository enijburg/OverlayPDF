using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OverlayPDF.Tests.Architecture;

[TestClass]
public sealed class RepositoryGuardTests
{
    [TestMethod]
    public void AuthoredSources_MatchNamespaceOwnership()
    {
        var root = FindRoot();
        List<string> violations = [];
        string[] projects = ["src/OverlayPDF", "tests/OverlayPDF.Tests"];
        foreach (var project in projects)
        {
            var directory = Path.Combine(root, project);
            foreach (var file in AuthoredFiles(directory, "*.cs"))
            {
                var syntax = Parse(file);
                if (syntax.Members.Count == 0 || syntax.Members.OfType<GlobalStatementSyntax>().Any())
                    continue;

                var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
                var expected = string.Join(".", new[] { Path.GetFileName(directory) }.Concat(relative.Split('/').SkipLast(1)));
                var namespaces = syntax.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
                if (namespaces.Length != 1 || namespaces[0] is not FileScopedNamespaceDeclarationSyntax ||
                    namespaces[0].Name.ToString() != expected)
                    violations.Add($"{relative}: expected file-scoped namespace {expected}");
            }
        }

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
        var paths = AuthoredFiles(root, "*.csproj").Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order().ToArray();
        string[] expected = ["src/OverlayPDF/OverlayPDF.csproj", "tests/OverlayPDF.Tests/OverlayPDF.Tests.csproj"];
        Assert.AreSequenceEqual(expected, paths);

        foreach (var path in paths)
        {
            var project = XDocument.Load(Path.Combine(root, path));
            var references = project.Descendants("ProjectReference").Select(node => (string?)node.Attribute("Include")).ToArray();
            if (path.StartsWith("src/", StringComparison.Ordinal))
            {
                Assert.IsEmpty(references);
                Assert.DoesNotContain(node =>
                    ((string?)node.Attribute("Include"))?.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) == true, project.Descendants("PackageReference"));
            }
            else
            {
                string[] expectedReferences = ["../../src/OverlayPDF/OverlayPDF.csproj"];
                Assert.AreSequenceEqual(expectedReferences, references);
                Assert.AreEqual("MSTest.Sdk", (string?)project.Root?.Attribute("Sdk"));
            }

            Assert.DoesNotContain(node => node.Attribute("Version") is not null || node.Element("Version") is not null, project.Descendants("PackageReference"));
        }

        var solution = XDocument.Load(Path.Combine(root, "OverlayPDF.slnx"));
        var solutionProjects = solution.Descendants("Project").Select(node => (string?)node.Attribute("Path")).Order().ToArray();
        Assert.AreSequenceEqual(expected, solutionProjects);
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
