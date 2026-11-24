using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// The template design's level, read through the editor's upgrade path.
/// </summary>
/// <remarks>
/// The codec-level round-trip test reads <c>Level000.lvl</c> straight off disk, before the event id
/// conversion, and therefore reports the raw legacy keys as unwritable. The editor opens the design
/// through <see cref="LoadedDesign.Level"/>, which runs <see cref="EventIdUpgrade"/> against the
/// design's databases; this is the claim that matters for File &gt; New and Save.
/// </remarks>
public class LevelLegacyUpgradeTests
{
    private static string? TemplateDesign()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Shared")))
        {
            dir = dir.Parent;
        }

        string? root = dir is null
            ? null
            : Path.Combine(dir.FullName, "src", "UAFWinEd", "DefaultDesign.dsn");

        return root is not null && Directory.Exists(root) ? root : null;
    }

    [Fact]
    public void The_templates_level_upgrades_to_a_writable_level()
    {
        if (TemplateDesign() is not { } root)
        {
            return;
        }

        using var design = LoadedDesign.Open(root, role: ArchiveRole.Editor);
        var level = design.Level(0);

        Assert.NotNull(level);
        Assert.True(LevelFileWriter.CanWrite(level!, out string reason), reason);
    }
}
