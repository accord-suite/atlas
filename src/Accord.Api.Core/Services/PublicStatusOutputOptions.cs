namespace Accord.Api.Core.Services;

public sealed class PublicStatusOutputOptions(string outputDirectory)
{
    public string OutputDirectory { get; } = outputDirectory;

    public static string ResolveOutputDirectory(
        string? configuredDirectory, string contentRoot, string? webRoot = null)
    {
        var roots = Ancestors(contentRoot).Concat(Ancestors(AppContext.BaseDirectory));
        var repositoryRoot = roots.FirstOrDefault(path =>
            File.Exists(Path.Combine(path, "src", "Accord.Api", "Accord.Api.csproj")));
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            if (!Path.IsPathRooted(configuredDirectory))
                throw new InvalidOperationException("PublicStatus:OutputDirectory must be an absolute path.");
            var fullPath = Path.GetFullPath(configuredDirectory);
            var staticRoot = webRoot ??
                (repositoryRoot is null ? null : Path.Combine(repositoryRoot, "src", "Accord.Api", "wwwroot"));
            if (staticRoot is not null && IsWithin(fullPath, staticRoot))
                throw new InvalidOperationException("Public status HTML must be stored outside the app's static web root.");
            return fullPath;
        }

        if (repositoryRoot is null)
            throw new InvalidOperationException(
                "Set PublicStatus:OutputDirectory to an absolute, non-public artifact folder.");

        return Path.Combine(repositoryRoot, "src", "Accord.Api", "App_Data", "PublicStatus");
    }

    private static bool IsWithin(string path, string directory)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(directory), Path.GetFullPath(path));
        return relative == "." || (!Path.IsPathRooted(relative) &&
            relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        while (directory is not null)
        {
            yield return directory.FullName;
            directory = directory.Parent;
        }
    }
}
