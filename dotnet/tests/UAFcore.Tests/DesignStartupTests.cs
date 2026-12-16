using UAF.Common;

namespace UAFcore.Tests;

/// <summary>Player command-line parsing and design-folder picker behavior.</summary>
public class DesignStartupTests
{
    [Fact]
    public void No_arguments_means_pick_a_design_instead_of_showing_usage()
    {
        var launch = DesignStartup.Parse([]);

        Assert.Equal(DesignLaunchAction.RunDesign, launch.Action);
        Assert.Null(launch.DesignPath);
        Assert.Null(launch.DumpPath);
        Assert.False(launch.Benchmark);
        Assert.Equal(200, launch.DumpSteps);
    }

    [Fact]
    public void An_explicit_design_path_is_kept_and_flags_are_parsed()
    {
        var launch = DesignStartup.Parse(
            ["design.dsn", "--dump", "frame.raw", "--steps", "42", "--benchmark"]);

        Assert.Equal(DesignLaunchAction.RunDesign, launch.Action);
        Assert.Equal("design.dsn", launch.DesignPath);
        Assert.Equal("frame.raw", launch.DumpPath);
        Assert.Equal(42, launch.DumpSteps);
        Assert.True(launch.Benchmark);
    }

    [Fact]
    public void Help_and_version_do_not_require_a_design_or_open_the_picker()
    {
        Assert.Equal(DesignLaunchAction.Version, DesignStartup.Parse(["--version"]).Action);
        Assert.Equal(DesignLaunchAction.Version,
                     DesignStartup.Parse(["design.dsn", "--version"]).Action);
        Assert.Equal(DesignLaunchAction.Help, DesignStartup.Parse(["--help"]).Action);
        Assert.Equal(DesignLaunchAction.Help, DesignStartup.Parse(["-h"]).Action);
    }

    [Fact]
    public void Dump_path_is_not_mistaken_for_the_design_path()
    {
        var launch = DesignStartup.Parse(["--dump", "frame.raw"]);

        Assert.Equal(DesignLaunchAction.RunDesign, launch.Action);
        Assert.Null(launch.DesignPath);
        Assert.Equal("frame.raw", launch.DumpPath);
    }

    [Fact]
    public void Legacy_finder_process_serial_arguments_are_ignored()
    {
        var launch = DesignStartup.Parse(["-psn_0_12345"]);

        Assert.Equal(DesignLaunchAction.RunDesign, launch.Action);
        Assert.Null(launch.DesignPath);
    }

    [Fact]
    public void Missing_option_values_and_unknown_options_are_errors()
    {
        Assert.Equal(DesignLaunchAction.Invalid, DesignStartup.Parse(["--dump"]).Action);
        Assert.Equal(DesignLaunchAction.Invalid, DesignStartup.Parse(["--steps", "nope"]).Action);
        Assert.Equal(DesignLaunchAction.Invalid, DesignStartup.Parse(["--unknown"]).Action);
        Assert.Equal(DesignLaunchAction.Invalid,
                     DesignStartup.Parse(["one.dsn", "two.dsn"]).Action);
    }

    [Fact]
    public void Picker_retries_invalid_folders_and_returns_null_on_cancel()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-picker-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(scratch, "Data"));
        File.WriteAllBytes(Path.Combine(scratch, "Data", "game.dat"), []);

        try
        {
            string invalid = Path.Combine(scratch, "not-a-design");
            Directory.CreateDirectory(invalid);
            var reported = new List<string>();
            var picks = new Queue<string?>([invalid, scratch]);
            string? selected = DesignStartup.PickDesign(
                () => picks.Dequeue(), reported.Add);

            Assert.Equal(scratch, selected);
            Assert.Single(reported);
            Assert.Contains("not a design", reported[0]);

            Assert.Null(DesignStartup.PickDesign(() => null));
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }
}
