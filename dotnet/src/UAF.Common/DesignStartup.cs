namespace UAF.Common;

/// <summary>What the player executable should do with its command line.</summary>
public enum DesignLaunchAction
{
    RunDesign,
    Help,
    Version,
    Invalid,
}

/// <summary>Parsed command-line arguments for the player host.</summary>
/// <param name="Action">Whether to run a design, print help/version or fail on bad arguments.</param>
/// <param name="DesignPath">An explicit design directory, or null to ask with the folder picker.</param>
/// <param name="DumpPath">Path for a single-frame dump, when requested.</param>
/// <param name="DumpSteps">How many input steps to simulate before dumping.</param>
/// <param name="Benchmark">Whether to run the headless render benchmark.</param>
/// <param name="Error">The argument error when <paramref name="Action"/> is <see cref="DesignLaunchAction.Invalid"/>.</param>
public sealed record DesignLaunchArguments(
    DesignLaunchAction Action,
    string? DesignPath = null,
    string? DumpPath = null,
    int DumpSteps = 200,
    bool Benchmark = false,
    string? Error = null);

/// <summary>
/// Command-line parsing and design-folder selection for the player host, kept free of SDL so it
/// can be tested without a display or a native dialog.
/// </summary>
public static class DesignStartup
{
    /// <summary>The standard usage text.</summary>
    public static string Usage(string version) =>
        $"""
         usage: UAFcore <design-directory> [--dump <path>] [--steps <n>] [--benchmark]
         usage: UAFcore                       (opens the design folder picker)

           Dungeon Craft {version}

           The directory containing Data/ and Resources/, e.g.
           reference/SomethingWild.dsn
         """;

    /// <summary>Parses player arguments. No design path means the runtime should open the picker.</summary>
    public static DesignLaunchArguments Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Contains("--version", StringComparer.Ordinal))
        {
            return new DesignLaunchArguments(DesignLaunchAction.Version);
        }

        if (args.Any(arg => arg is "--help" or "-h"))
        {
            return new DesignLaunchArguments(DesignLaunchAction.Help);
        }

        string? design = null;
        string? dump = null;
        int dumpSteps = 200;
        bool benchmark = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--benchmark":
                    benchmark = true;
                    break;

                case "--dump":
                    if (i + 1 >= args.Length)
                    {
                        return Invalid("--dump needs an output path");
                    }

                    dump = args[++i];
                    break;

                case "--steps":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out int requestedSteps))
                    {
                        return Invalid("--steps needs an integer");
                    }

                    dumpSteps = Math.Max(0, requestedSteps);
                    break;

                default:
                    // Finder/LaunchServices can pass Process Serial Number arguments on older
                    // macOS versions; they are not user options and must not become design paths.
                    if (arg.StartsWith("-psn_", StringComparison.Ordinal))
                    {
                        break;
                    }

                    if (arg.StartsWith("-", StringComparison.Ordinal))
                    {
                        return Invalid($"unknown option: {arg}");
                    }

                    if (design is not null)
                    {
                        return Invalid($"unexpected argument: {arg}");
                    }

                    design = arg;
                    break;
            }
        }

        return new DesignLaunchArguments(
            DesignLaunchAction.RunDesign, design, dump, dumpSteps, benchmark);
    }

    /// <summary>
    /// Repeatedly asks for a design folder until a valid one is chosen or the user cancels.
    /// </summary>
    public static string? PickDesign(Func<string?> pickFolder, Action<string>? reportInvalid = null)
    {
        ArgumentNullException.ThrowIfNull(pickFolder);

        while (true)
        {
            string? picked = pickFolder();
            if (string.IsNullOrWhiteSpace(picked))
            {
                return null;
            }

            if (File.Exists(Path.Combine(picked, "Data", "game.dat")))
            {
                return picked;
            }

            reportInvalid?.Invoke($"'{picked}' is not a design (no Data/game.dat)");
        }
    }

    private static DesignLaunchArguments Invalid(string error) =>
        new(DesignLaunchAction.Invalid, Error: error);
}
