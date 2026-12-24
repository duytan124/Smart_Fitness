namespace SmartFitness.Core.Common;

/// <summary>
/// Tải các tệp .env từ thư mục chạy hiện tại và các thư mục cha trong phạm vi workspace
/// (hỗ trợ chạy `dotnet run` từ `backend/SmartFitness.Api` mà vẫn nạp được `backend/.env`).
/// </summary>
public static class DotEnvLoader
{
    private const int MaxParentDepth = 6;

    public static IReadOnlyList<string> LoadFromHierarchy(
        string? workingDirectory = null,
        string? baseDirectory = null)
    {
        var loadedFiles = new List<string>();
        var candidates = DiscoverCandidateFiles(
            workingDirectory ?? Directory.GetCurrentDirectory(),
            baseDirectory ?? AppContext.BaseDirectory);

        foreach (var filePath in candidates)
        {
            if (!File.Exists(filePath))
            {
                continue;
            }

            ApplyDotEnvFile(filePath);
            loadedFiles.Add(filePath);
        }

        return loadedFiles;
    }

    public static IReadOnlyList<string> DiscoverCandidateFiles(
        string workingDirectory,
        string? baseDirectory = null)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string path)
        {
            var full = Path.GetFullPath(path);
            if (seen.Add(full))
            {
                results.Add(full);
            }
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            var dir = new DirectoryInfo(Path.GetFullPath(workingDirectory));
            for (var depth = 0; depth <= MaxParentDepth && dir is not null; depth++)
            {
                AddCandidate(Path.Combine(dir.FullName, ".env"));
                AddCandidate(Path.Combine(dir.FullName, "backend", ".env"));

                var isRepoRoot =
                    Directory.Exists(Path.Combine(dir.FullName, ".git")) ||
                    File.Exists(Path.Combine(dir.FullName, "SmartFitness.slnx")) &&
                    dir.Parent is not null &&
                    Directory.Exists(Path.Combine(dir.Parent.FullName, ".git"));

                if (Directory.Exists(Path.Combine(dir.FullName, ".git")))
                {
                    break;
                }

                dir = dir.Parent;
                _ = isRepoRoot;
            }
        }

        if (!string.IsNullOrWhiteSpace(baseDirectory))
        {
            AddCandidate(Path.Combine(Path.GetFullPath(baseDirectory), ".env"));
        }

        return results;
    }

    private static void ApplyDotEnvFile(string filePath)
    {
        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line["export ".Length..].TrimStart();
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                value = value[1..^1];
            }

            if (!string.IsNullOrEmpty(key) && Environment.GetEnvironmentVariable(key) is null)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
