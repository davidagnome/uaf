namespace UAFcore.Tests;

/// <summary>
/// A saved game reloaded and saved again must be byte-identical.
/// </summary>
/// <remarks>
/// The savegame writer and reader were already proven against real files; this is the projection
/// in both directions. A difference is a field the live game restores differently from the record
/// it wrote, which is the class of bug the full-state audit exists to find.
/// </remarks>
public class SaveGameFixpointTests : IDisposable
{
    private readonly string scratch =
        Path.Combine(Path.GetTempPath(), $"uaf-save-fixpoint-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    public static IEnumerable<object[]> Designs()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Shared")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            yield break;
        }

        foreach (string relative in new[]
                 {
                     "SomethingWild.dsn", "Case.dsn", "Ambassador's_Letter",
                     "ci-tier3",
                 })
        {
            string root = Path.Combine(dir.FullName, "reference", relative);
            if (Directory.Exists(Path.Combine(root, "Data"))
                || File.Exists(Path.Combine(root, "game.dat")))
            {
                yield return [root];
            }
        }
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void Save_load_save_is_a_fixpoint(string root)
    {
        using var design = LoadedDesign.Open(root);
        var game = new Game(design);
        game.SaveDirectory = scratch;

        string? first = game.SaveToSlot(0);
        if (first is not null)
        {
            // Some designs contain content the projection deliberately cannot write; that is a
            // refusal, not a fixpoint failure.
            Assert.Contains("cannot save", first, StringComparison.OrdinalIgnoreCase);
            return;
        }

        Assert.Null(game.LoadFromSlot(0));
        Assert.Null(game.SaveToSlot(1));

        byte[] a = File.ReadAllBytes(Path.Combine(scratch, SaveSlots.FileName(0)));
        byte[] b = File.ReadAllBytes(Path.Combine(scratch, SaveSlots.FileName(1)));
        Assert.Equal(a, b);
    }
}
