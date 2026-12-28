namespace VDev.Services;

public static class WorkspaceHelpers
{
    /// <summary>Legge il branch Git corrente senza dipendere dal binario git.</summary>
    public static string? GetGitBranch(string? workspaceRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(workspaceRoot))
            {
                return null;
            }

            var directory = new DirectoryInfo(workspaceRoot);
            while (directory is not null)
            {
                var dotGit = Path.Combine(directory.FullName, ".git");
                if (Directory.Exists(dotGit))
                {
                    return ReadHead(dotGit);
                }

                if (File.Exists(dotGit))
                {
                    var content = File.ReadAllText(dotGit).Trim();
                    const string prefix = "gitdir:";
                    if (content.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        var gitDir = content[prefix.Length..].Trim();
                        if (!Path.IsPathRooted(gitDir))
                        {
                            gitDir = Path.GetFullPath(Path.Combine(directory.FullName, gitDir));
                        }

                        return ReadHead(gitDir);
                    }
                }

                directory = directory.Parent;
            }
        }
        catch
        {
            // niente git o repository corrotto
        }

        return null;
    }

    private static string? ReadHead(string gitDirectory)
    {
        var headPath = Path.Combine(gitDirectory, "HEAD");
        if (!File.Exists(headPath))
        {
            return null;
        }

        var head = File.ReadAllText(headPath).Trim();
        const string refPrefix = "ref:";
        if (head.StartsWith(refPrefix, StringComparison.Ordinal))
        {
            var reference = head[refPrefix.Length..].Trim();
            const string heads = "refs/heads/";
            return reference.StartsWith(heads, StringComparison.Ordinal) ? reference[heads.Length..] : reference;
        }

        return head.Length >= 7 ? head[..7] : head;
    }

    public static bool IsInside(string path, string root)
    {
        var fullPath = Path.GetFullPath(path);
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(fullRoot, StringComparison.Ordinal);
    }

    public static string ToRelative(string path, string root)
    {
        if (!IsInside(path, root))
        {
            return path;
        }

        return Path.GetRelativePath(root, path).Replace('\\', '/');
    }
}
