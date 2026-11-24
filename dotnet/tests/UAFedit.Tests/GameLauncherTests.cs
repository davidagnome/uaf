using UAFedit;

namespace UAFedit.Tests;

/// <summary>Covers the playtest launcher's resolution, without starting a process.</summary>
public class GameLauncherTests
{
    private static string Temp(string name) =>
        Path.Combine(Path.GetTempPath(), $"uaf-launcher-{name}-{Guid.NewGuid():N}");

    [Fact]
    public void An_executable_beside_the_editor_is_found()
    {
        string root = Temp("beside");
        Directory.CreateDirectory(root);
        string exe = Path.Combine(root, OperatingSystem.IsWindows()
            ? "UAFcoreApp.exe"
            : "UAFcoreApp");
        File.WriteAllText(exe, string.Empty);

        try
        {
            Assert.Equal(exe, GameLauncher.FindExecutable(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_published_editor_finds_the_game_one_level_up()
    {
        string root = Temp("published");
        string editor = Path.Combine(root, "editor");
        Directory.CreateDirectory(editor);

        string exe = Path.Combine(root, OperatingSystem.IsWindows()
            ? "UAFcoreApp.exe"
            : "UAFcoreApp");
        File.WriteAllText(exe, string.Empty);

        try
        {
            Assert.Equal(exe, GameLauncher.FindExecutable(editor));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void The_development_project_is_found_by_walking_up()
    {
        string root = Temp("project");
        string nested = Path.Combine(root, "a", "b", "c");
        Directory.CreateDirectory(nested);

        string project = Path.Combine(root, "dotnet", "src", "UAFcore.App",
                                      "UAFcore.App.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        File.WriteAllText(project, string.Empty);

        try
        {
            Assert.Equal(project, GameLauncher.FindProject(nested));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_machine_with_neither_reports_why()
    {
        string root = Temp("missing");
        Directory.CreateDirectory(root);

        try
        {
            Assert.Null(GameLauncher.FindExecutable(root));
            Assert.Null(GameLauncher.FindProject(root));
            Assert.Contains("Could not find UAFcoreApp",
                            GameLauncher.StartFrom(Path.Combine(root, "Design.dsn"), root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
