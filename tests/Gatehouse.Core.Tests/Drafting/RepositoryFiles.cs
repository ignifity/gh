using System.Text.Json;

namespace Gatehouse.Core.Tests;

/// <summary>The files of the repository that the hub and the scripts both read, such as those of
/// registration/. A test finds them above the folder it runs from, as the prompt tests find
/// prompts/.</summary>
internal static class RepositoryFiles
{
    public static string Text(params string[] path)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine([directory.FullName, .. path]);
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"{string.Join('/', path)} was not found above {AppContext.BaseDirectory}");
    }

    /// <summary>Every prompt file of prompts/, by its name without the ending.</summary>
    public static IReadOnlyDictionary<string, string> Prompts()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var folder = Path.Combine(directory.FullName, "prompts");
            if (Directory.Exists(folder) && Directory.GetFiles(folder, "assessment-v*.md").Length > 0)
            {
                return Directory.GetFiles(folder, "*.md").ToDictionary(
                    file => Path.GetFileNameWithoutExtension(file), File.ReadAllText, StringComparer.Ordinal);
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"prompts/ was not found above {AppContext.BaseDirectory}");
    }
}
