using System.Runtime.InteropServices;
using UAF.Common;

namespace UAFcore.Tests;

/// <summary>
/// The unhandled-exception report written beside the application.
/// </summary>
public class CrashLogTests
{
    [Fact]
    public void A_report_names_the_exception_and_its_message()
    {
        string text = CrashLog.Describe(new InvalidOperationException("the design is broken"));

        Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
        Assert.Contains("the design is broken", text, StringComparison.Ordinal);
        Assert.Contains(RuntimeInformation.FrameworkDescription, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Writing_appends_to_one_file()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"uaf-crash-{Guid.NewGuid():N}");

        try
        {
            string? path = CrashLog.Write(new Exception("first"), directory);

            Assert.NotNull(path);
            Assert.True(File.Exists(path));

            CrashLog.Write(new Exception("second"), directory);

            string text = File.ReadAllText(path!);
            Assert.Contains("first", text, StringComparison.Ordinal);
            Assert.Contains("second", text, StringComparison.Ordinal);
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
