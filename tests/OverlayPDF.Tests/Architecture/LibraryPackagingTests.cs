using System.Xml.Linq;
using OverlayPDF.Cli;

namespace OverlayPDF.Tests.Architecture;

[TestClass]
public sealed class LibraryPackagingTests
{
    [TestMethod]
    public void PackageProjects_ShareLicenseVersionAndRepositoryMetadataWithoutPackingTheCli()
    {
        var root = FindRoot();
        var props = XDocument.Load(Path.Combine(root, "src", "LibraryPackaging.props"));
        Assert.AreEqual("AGPL-3.0-only", props.Descendants("PackageLicenseExpression").Single().Value);
        Assert.AreEqual("true", props.Descendants("PackageRequireLicenseAcceptance").Single().Value);
        var version = XDocument.Load(Path.Combine(root, "Version.props")).Descendants("OverlayPdfVersion").Single().Value;
        Assert.IsNotEmpty(version);
        Assert.IsEmpty(props.Descendants("Version"));
        var build = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
        Assert.Contains("Version.props", build.Descendants("Import").Select(node => (string?)node.Attribute("Project")));
        Assert.AreEqual("https://github.com/enijburg/OverlayPDF", props.Descendants("RepositoryUrl").Single().Value);
        Assert.AreEqual("snupkg", props.Descendants("SymbolPackageFormat").Single().Value);

        (string Project, string Id)[] packages =
        [
            ("OverlayPDF.Domain", "OverlayPDF.Domain"),
            ("OverlayPDF.Application", "OverlayPDF.Application"),
            ("OverlayPDF.Infrastructure", "OverlayPDF.Library")
        ];
        foreach (var (project, id) in packages)
        {
            var definition = XDocument.Load(Path.Combine(root, "src", project, project + ".csproj"));
            Assert.AreEqual(id, definition.Descendants("PackageId").Single().Value);
            Assert.Contains("../LibraryPackaging.props", definition.Descendants("Import").Select(node => (string?)node.Attribute("Project")));
        }

        var cli = XDocument.Load(Path.Combine(root, "src", "OverlayPDF", "OverlayPDF.csproj"));
        Assert.AreEqual("false", cli.Descendants("IsPackable").Single().Value);
        Assert.AreEqual("'$(PackOverlayPdfTool)' != 'true'", (string?)cli.Descendants("IsPackable").Single().Attribute("Condition"));
        Assert.AreEqual("true", cli.Descendants("PackAsTool").Single().Value);
        Assert.AreEqual("OverlayPDF.Tool", cli.Descendants("PackageId").Single().Value);
        Assert.AreEqual("overlaypdf", cli.Descendants("ToolCommandName").Single().Value);
        Assert.IsTrue(File.Exists(Path.Combine(root, "LICENSE")));
        Assert.IsTrue(File.Exists(Path.Combine(root, "docs", "library", "LICENSING.md")));
        Assert.IsTrue(File.Exists(Path.Combine(root, "docs", "library", "PACKAGE_README.md")));
    }

    [TestMethod]
    public void CliVersion_ReportsInformationalVersionWithoutCommitSuffix()
    {
        Assert.IsNotEmpty(CliApplication.Version);
        Assert.DoesNotContain("+", CliApplication.Version);
        Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--version"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--version", "input.md"]));
    }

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
