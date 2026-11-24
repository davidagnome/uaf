using System.Diagnostics;

namespace UAFedit;

/// <summary>
/// Starts the game on the design the editor has open.
/// </summary>
/// <remarks>
/// <para>
/// <b>The editor and the game are separate executables, and that is deliberate.</b> The game keeps
/// SDL out of Avalonia and the editor keeps Avalonia out of the engine; playtest therefore launches
/// a process rather than hosting a second renderer in the editor.
/// </para>
/// <para>
/// A published editor sits in an <c>editor/</c> folder beside <c>UAFcoreApp</c>; a development
/// build sits under <c>dotnet/src/UAFedit/bin</c> and has no game executable beside it. The second
/// case falls back to <c>dotnet run</c> on the game project, found by walking up for the repository
/// layout. Both are best-effort: a message the user can act on is better than a silent no-op.
/// </para>
/// </remarks>
public static class GameLauncher
{
    /// <summary>
    /// Starts the game at <paramref name="designRoot"/> and returns a status line.
    /// </summary>
    public static string Start(string designRoot) =>
        StartFrom(designRoot, AppContext.BaseDirectory);

    /// <summary>Starts the game, searching for it from an explicit directory.</summary>
    /// <remarks>
    /// Public so a test can use a temporary directory instead of the layout around the running
    /// test host; the production entry point always searches from <see cref="AppContext.BaseDirectory"/>.
    /// </remarks>
    public static string StartFrom(string designRoot, string searchStart)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(designRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(searchStart);

        if (FindExecutable(searchStart) is { } executable)
        {
            return Launch(executable, [], designRoot, "UAFcoreApp");
        }

        if (FindProject(searchStart) is { } project)
        {
            return Launch("dotnet", ["run", "--project", project, "-c", "Release", "--"],
                          designRoot, "dotnet run");
        }

        return "Could not find UAFcoreApp or the UAFcore.App project; build or publish the game "
               + "beside the editor first.";
    }

    /// <summary>The game executable beside or one level above the editor, or null.</summary>
    /// <remarks>
    /// Public so the resolution can be tested without launching a process. The parent check is the
    /// published layout: <c>&lt;root&gt;/UAFcoreApp</c> and <c>&lt;root&gt;/editor/UAFedit</c>.
    /// </remarks>
    public static string? FindExecutable(string start)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(start);

        string[] names = OperatingSystem.IsWindows()
            ? ["UAFcoreApp.exe"]
            : ["UAFcoreApp"];

        string? parent = Directory.GetParent(start)?.FullName;

        foreach (string directory in new[] { start, parent }.OfType<string>())
        {
            foreach (string name in names)
            {
                string candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>The game project, found by walking up for the repository layout, or null.</summary>
    /// <remarks>
    /// The marker is <c>dotnet/src/UAFcore.App/UAFcore.App.csproj</c>, which is stable across a
    /// checkout, a worktree and a test output directory. A maximum depth keeps a stray
    /// <c>/</c> from walking the whole filesystem.
    /// </remarks>
    public static string? FindProject(string start)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(start);

        var directory = new DirectoryInfo(start);
        for (int depth = 0; directory is not null && depth < 10; depth++)
        {
            string candidate = Path.Combine(directory.FullName, "dotnet", "src", "UAFcore.App",
                                            "UAFcore.App.csproj");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static string Launch(string executable, IReadOnlyList<string> leading,
                                 string designRoot, string what)
    {
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(designRoot) ?? designRoot,
            };

            foreach (string argument in leading)
            {
                start.ArgumentList.Add(argument);
            }

            start.ArgumentList.Add(designRoot);
            Process.Start(start);
            return $"Playing {Path.GetFileName(designRoot)} through {what}.";
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception
                                    or IOException)
        {
            return $"Could not start the game: {e.Message}";
        }
    }
}
