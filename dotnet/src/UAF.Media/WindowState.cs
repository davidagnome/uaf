using System.Text.Json;

namespace UAF.Media;

/// <summary>Where the game window was and how big it was when it last closed.</summary>
public sealed record WindowState(int Width, int Height, int X, int Y, bool Fullscreen);

/// <summary>
/// Reads and writes the small window-state JSON beside the user's application data.
/// </summary>
/// <remarks>
/// A malformed or missing file is not an error: the caller falls back to the default window. The
/// file is written through a staging file so a crash while saving cannot leave a half-JSON file.
/// </remarks>
public static class WindowStateFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
    };

    /// <summary>The saved state, or null when there is none or it cannot be read.</summary>
    public static WindowState? Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<WindowState>(File.ReadAllText(path), Options)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                    or JsonException or ArgumentException
                                    or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Writes the state, replacing the previous file atomically.</summary>
    public static void Write(string path, WindowState state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(state);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string staging = path + ".saving";
        File.WriteAllText(staging, JsonSerializer.Serialize(state, Options));
        File.Move(staging, path, overwrite: true);
    }
}
