using System.Xml.Linq;

namespace EnterpriseKnowledgeHub.ArchitectureTests;

public sealed class ProjectReferenceTests
{
    private const string SolutionFile = "EnterpriseKnowledgeHub.slnx";
    private const string ModulesFolder = "src/Modules/";
    private const string BuildingBlocksProject = "src/BuildingBlocks/EnterpriseKnowledgeHub.BuildingBlocks/EnterpriseKnowledgeHub.BuildingBlocks.csproj";
    private const string ContractsProject = "src/Api/EnterpriseKnowledgeHub.Contracts/EnterpriseKnowledgeHub.Contracts.csproj";
    private const string ApiProject = "src/Api/EnterpriseKnowledgeHub.Api/EnterpriseKnowledgeHub.Api.csproj";
    private const string ApplicationProject = "src/Api/EnterpriseKnowledgeHub.Application/EnterpriseKnowledgeHub.Application.csproj";
    private const string InfrastructureProject = "src/Api/EnterpriseKnowledgeHub.Infrastructure/EnterpriseKnowledgeHub.Infrastructure.csproj";

    [Fact]
    public void ModulesCanOnlyReferenceBuildingBlocks()
    {
        var violations = ReadProductionReferences().Where(reference =>
            reference.Source.StartsWith(ModulesFolder, StringComparison.Ordinal)
            && reference.Target != BuildingBlocksProject);

        AssertNoViolations("Modules may reference BuildingBlocks.", violations);
    }

    [Fact]
    public void BuildingBlocksAndApiContractsHaveNoProjectReferences()
    {
        var violations = ReadProductionReferences().Where(reference =>
            reference.Source is BuildingBlocksProject or ContractsProject);

        AssertNoViolations("BuildingBlocks and API Contracts must be independent projects.", violations);
    }

    [Fact]
    public void OnlyTheApiHostCanReferenceApiContractsInProduction()
    {
        var violations = ReadProductionReferences().Where(reference =>
            reference.Target == ContractsProject && reference.Source != ApiProject);

        AssertNoViolations("Only the API host may reference API Contracts in production.", violations);
    }

    [Fact]
    public void ApiApplicationAndInfrastructureDependOnModulesOrBuildingBlocks()
    {
        var violations = ReadProductionReferences().Where(reference =>
            (reference.Source is ApplicationProject or InfrastructureProject)
            && reference.Target != BuildingBlocksProject
            && !reference.Target.StartsWith(ModulesFolder, StringComparison.Ordinal));

        AssertNoViolations("API Application and Infrastructure may reference modules and BuildingBlocks.", violations);
    }

    private static IEnumerable<ProjectReference> ReadProductionReferences()
    {
        var root = FindSolutionDirectory();
        var solution = XDocument.Load(Path.Combine(root, SolutionFile));
        var projects = solution.Descendants("Project")
            .Select(project => NormalizePath(root, root, (string)project.Attribute("Path")!))
            .Where(project => project.StartsWith("src/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(projects);
        foreach (var source in projects)
        {
            var projectPath = Path.Combine(root, source);
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var project = XDocument.Load(projectPath);

            foreach (var reference in project.Descendants().Where(element => element.Name.LocalName == "ProjectReference"))
            {
                if ((string?)reference.Attribute("Include") is { } include)
                {
                    yield return new ProjectReference(source, NormalizePath(root, projectDirectory, include));
                }
            }
        }
    }

    private static string FindSolutionDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
            {
                return directory.FullName;
            }
        }

        throw new FileNotFoundException($"Could not find {SolutionFile} above {AppContext.BaseDirectory}.");
    }

    private static string NormalizePath(string root, string baseDirectory, string path) =>
        Path.GetRelativePath(root, Path.GetFullPath(path.Replace('\\', '/'), baseDirectory)).Replace('\\', '/');

    private static void AssertNoViolations(string rule, IEnumerable<ProjectReference> references)
    {
        var violations = references.Select(reference => $"{reference.Source} -> {reference.Target}").ToArray();
        Assert.True(violations.Length == 0, $"{rule}{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    private sealed record ProjectReference(string Source, string Target);
}
