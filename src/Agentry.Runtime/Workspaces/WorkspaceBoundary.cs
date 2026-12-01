namespace Agentry.Runtime.Workspaces;

public static class WorkspaceBoundary
{
    private static readonly HashSet<string> ExcludedSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".agentry", ".ssh", ".aws", ".azure", "bin", "obj", ".vs", "node_modules", "secrets.json",
    };
    private static readonly HashSet<string> ExcludedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pem", ".key", ".pfx",
    };

    public static string Resolve(string root, string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || relativePath.Contains(':'))
        {
            throw new UnauthorizedAccessException("Only relative workspace paths are allowed.");
        }

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var fullPath = Path.GetFullPath(relativePath, fullRoot);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!string.Equals(fullPath, fullRoot, comparison) &&
            !fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison))
        {
            throw new UnauthorizedAccessException("The path escapes the assigned workspace.");
        }

        var current = fullRoot;
        RejectLink(current);

        foreach (var segment in Path.GetRelativePath(fullRoot, fullPath).Split(Path.DirectorySeparatorChar))
        {
            var isPrivate = ExcludedSegments.Contains(segment) ||
                segment.StartsWith(".env", StringComparison.OrdinalIgnoreCase) ||
                ExcludedExtensions.Contains(Path.GetExtension(segment));
            var isWindowsAlias = OperatingSystem.IsWindows() && segment != "." &&
                (segment.EndsWith('.') || segment.EndsWith(' '));

            if (isPrivate || isWindowsAlias)
            {
                throw new UnauthorizedAccessException("The path is not available to workspace tools.");
            }

            current = Path.Combine(current, segment);
            RejectLink(current);
        }

        return fullPath;
    }

    private static void RejectLink(string path)
    {
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new UnauthorizedAccessException("Workspace tools cannot follow symbolic links or reparse points.");
            }
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
