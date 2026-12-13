using System.Runtime.InteropServices;

namespace UAF.Common;

/// <summary>
/// Writes an unhandled exception to a file the user can send with a bug report.
/// </summary>
/// <remarks>
/// The original leaves <c>UafErr_Edit.txt</c> beside the design; this keeps the same idea for a
/// crash that happens before a design is open. The preferred directory is the application
/// directory, falling back to the per-user application-data folder when a signed app bundle or a
/// packaged install is read-only.
/// </remarks>
public static class CrashLog
{
    /// <summary>The file written beside the application, or in the fallback folder.</summary>
    public const string FileName = "UAFCrash.txt";

    /// <summary>Installs a process-wide handler that writes a crash report and exits.</summary>
    public static void Install(string preferredDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(preferredDirectory);

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            if (eventArgs.ExceptionObject is Exception exception)
            {
                Write(exception, preferredDirectory);
            }
        };
    }

    /// <summary>Writes <paramref name="exception"/> and returns the path, or null on failure.</summary>
    public static string? Write(Exception exception, string preferredDirectory)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentException.ThrowIfNullOrWhiteSpace(preferredDirectory);

        string report = Describe(exception);

        foreach (string directory in Locations(preferredDirectory))
        {
            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, FileName);
                File.AppendAllText(path, report);
                return path;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                        or ArgumentException or NotSupportedException)
            {
                // Try the next location.
            }
        }

        return null;
    }

    /// <summary>The text of one crash report.</summary>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return $"""
            ===== {DateTimeOffset.Now:O} =====
            {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.OSDescription}
            {exception.GetType().FullName}: {exception.Message}

            {exception.StackTrace}
            """;
    }

    private static IEnumerable<string> Locations(string preferred)
    {
        yield return preferred;

        string? local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local))
        {
            yield return Path.Combine(local, "DungeonCraft");
        }
    }
}
