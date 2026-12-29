namespace GitHubReviewBot.Options;

public static class DotEnvLoader
{
    /// <summary>
    /// Walks up from the current directory (max 4 levels) looking for a .env file
    /// and loads entries that are not already defined in the process environment.
    /// </summary>
    public static void LoadIfPresent()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        string? envPath = null;

        for (int i = 0; i < 4 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                envPath = candidate;
                break;
            }
        }

        if (envPath is null)
        {
            return;
        }

        foreach (var rawLine in File.ReadAllLines(envPath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            var separatorIdx = line.IndexOf('=');
            if (separatorIdx <= 0)
            {
                continue;
            }

            var key = line[..separatorIdx].Trim();
            var value = line[(separatorIdx + 1)..].Trim();

            if (
                value.Length >= 2
                && ((value.StartsWith('"') && value.EndsWith('"')) || (value.StartsWith('\'') && value.EndsWith('\'')))
            )
            {
                value = value[1..^1];
            }

            // Do not overwrite real environment variables (e.g. from Docker Compose or shell)
            if (Environment.GetEnvironmentVariable(key) is null)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
