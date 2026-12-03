namespace uCollectAssist.Core;

/// <summary>Resolves paths relative to the folder holding the exe (not the current directory).</summary>
public static class AppPaths
{
    public static string BaseDirectory { get; } = AppContext.BaseDirectory;

    public static string Resolve(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(BaseDirectory, path));

    /// <summary>
    /// Resolves a relative folder next to the exe; if it is not there, looks in parent folders.
    /// This lets `dotnet run` (exe in bin/Debug/...) find the llama folder at the repository root.
    /// </summary>
    public static string ResolveFolder(string path)
    {
        if (Path.IsPathRooted(path)) return path;
        var dir = new DirectoryInfo(BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, path);
            if (Directory.Exists(candidate)) return Path.GetFullPath(candidate);
            dir = dir.Parent;
        }
        return Resolve(path);
    }
}
