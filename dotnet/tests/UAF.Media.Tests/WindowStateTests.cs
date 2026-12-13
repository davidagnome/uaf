using UAF.Media;

namespace UAF.Media.Tests;

/// <summary>The small window-state file the game writes on exit.</summary>
public class WindowStateTests
{
    private static string TempDirectory() =>
        Path.Combine(Path.GetTempPath(), $"uaf-window-{Guid.NewGuid():N}");

    [Fact]
    public void A_state_round_trips()
    {
        string directory = TempDirectory();
        string path = Path.Combine(directory, "window.json");

        try
        {
            var state = new WindowState(1024, 768, 40, 60, Fullscreen: true);
            WindowStateFile.Write(path, state);

            Assert.Equal(state, WindowStateFile.Read(path));
            Assert.False(File.Exists(path + ".saving"));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void A_missing_or_malformed_file_is_not_an_error()
    {
        string directory = TempDirectory();
        string path = Path.Combine(directory, "window.json");

        try
        {
            Assert.Null(WindowStateFile.Read(path));

            Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ not json");
            Assert.Null(WindowStateFile.Read(path));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
