namespace UAFcore;

/// <summary>
/// The editor's template design, and making a new design out of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The port copies the template; the reference edits it in place.</b> <c>UAFWinEd</c>'s File &gt;
/// New points the runtime's folders at <c>ede.TemplateDir()</c> and relies on the user doing a Save
/// As before saving anything (<c>UAFWinEd.cpp:579</c>). This editor's Save writes back to the
/// folder it opened, so doing the same would quietly overwrite the template the first time
/// somebody pressed Ctrl+S — and there is only one of it.
/// </para>
/// <para>
/// <b>Only <c>Data</c> and <c>Resources</c> are copied.</b> The template folder also carries a
/// <c>CVS</c> directory, a readme and a copy of <c>UAFWin.exe</c>, none of which is part of a
/// design.
/// </para>
/// </remarks>
public static class DesignTemplate
{
    /// <summary>The folder name every design template and copy uses for its records.</summary>
    private static readonly string[] DesignFolders = ["Data", "Resources"];

    /// <summary>
    /// Where the modern template lives, or null when it cannot be found.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Beside the executable first, which is where a built editor ships it, and in
    /// <c>../Resources</c> for a macOS app bundle (where codesign requires non-code folders to
    /// live); then up the tree for the copy in the source, which is where it is during
    /// development. A design is identified by having <c>Data/game.dat</c>, not by its name, so a
    /// folder that merely happens to be called <c>DefaultDesign.dsn</c> is not mistaken for one.
    /// </para>
    /// <para>
    /// <b>The modern template is preferred over the legacy one.</b> The reference editor's
    /// template is still in <c>src/UAFWinEd/DefaultDesign.dsn</c> and is the oracle's fixture, but
    /// its <c>Bcd1</c>/<c>CL1</c>/<c>RaceV1</c> records cannot be written by this port. A new
    /// design made from that folder would be un-editable in exactly the databases that matter.
    /// <see cref="LocateLegacy"/> keeps it reachable for the migration tests.
    /// </para>
    /// </remarks>
    public static string? Locate()
    {
        string beside = Path.Combine(AppContext.BaseDirectory, "DefaultDesign.dsn");
        if (IsDesign(beside))
        {
            return beside;
        }

        // A macOS .app keeps non-code resources in Contents/Resources rather than beside the
        // executable in Contents/MacOS. The editor's published template is moved there so the
        // bundle can be code-signed.
        string bundledResources = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "Resources", "DefaultDesign.dsn"));
        if (IsDesign(bundledResources))
        {
            return bundledResources;
        }

        return Walk("dotnet", "src", "UAFedit", "DefaultDesign.dsn")
            ?? Walk("src", "UAFedit", "DefaultDesign.dsn")
            ?? LocateLegacy();
    }

    /// <summary>
    /// Where the reference editor's legacy template lives, or null when it cannot be found.
    /// </summary>
    /// <remarks>
    /// Kept separate from <see cref="Locate"/> because the port cannot write its three tagged
    /// databases. It is the fixture for the legacy-upgrade tests and for any future guided
    /// migration; it is not what File &gt; New should copy.
    /// </remarks>
    public static string? LocateLegacy() =>
        Walk("src", "UAFWinEd", "DefaultDesign.dsn");

    private static string? Walk(params string[] relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine([dir.FullName, .. relative]);
            if (IsDesign(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    /// <summary>
    /// The name a copied file takes, which is its own except for the template's one level.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The template ships <c>Level000.lvl</c>, and no design can reach it.</b> A level file is
    /// named for its index <b>plus one</b> (<c>Shared/Level.cpp:3643</c>), so <c>Level000</c> would
    /// be index -1 — a level that cannot exist. The template's <c>startLevel</c> is 0, so both the
    /// reference and this port look for <c>Level001.lvl</c>, find nothing, and give up: the
    /// reference says "Cannot open file … Level001.lvl" and then "Failed to load start level for
    /// design", and opens an empty editor.
    /// </para>
    /// <para>
    /// <b>So the copy renames it.</b> A new design's one level becomes index 0, which is what its
    /// own <c>startLevel</c> points at. Renaming rather than rewriting <c>startLevel</c> because
    /// the level is the thing that is misnamed — every other design in the corpus starts at
    /// <c>Level001.lvl</c>.
    /// </para>
    /// </remarks>
    private static string LevelName(string name) =>
        name.Equals("Level000.lvl", StringComparison.OrdinalIgnoreCase)
            ? "Level001.lvl"
            : name;

    /// <summary>Whether a folder holds a design.</summary>
    public static bool IsDesign(string root) =>
        !string.IsNullOrWhiteSpace(root)
        && File.Exists(Path.Combine(root, "Data", "game.dat"));

    /// <summary>
    /// Copies the template into <paramref name="destination"/>, which must be empty or absent.
    /// </summary>
    /// <returns>The new design's root — the same path, for chaining into an open.</returns>
    /// <exception cref="InvalidOperationException">
    /// When the template cannot be found, or the destination already holds something. <b>Refusing
    /// a non-empty folder is the whole safety of this</b>: a new design that merged itself into an
    /// existing one would be indistinguishable from a corrupted design afterwards.
    /// </exception>
    public static string CreateAt(string destination) => CreateAt(destination, Locate());

    /// <summary>
    /// Copies <paramref name="templateRoot"/> into <paramref name="destination"/>, which must be
    /// empty or absent.
    /// </summary>
    /// <param name="templateRoot">
    /// The design folder to copy, or null to use <see cref="Locate"/>. The override exists so a
    /// test — or a deliberate guided migration — can start from the legacy template without
    /// changing which template File &gt; New uses.
    /// </param>
    public static string CreateAt(string destination, string? templateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);

        if (templateRoot is not { } template || !IsDesign(template))
        {
            throw new InvalidOperationException(
                "The template design could not be found. It should ship with the editor as "
                + "'DefaultDesign.dsn', beside it or in Resources/.");
        }

        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
        {
            throw new InvalidOperationException(
                $"'{destination}' is not empty. A new design needs a folder of its own.");
        }

        foreach (string folder in DesignFolders)
        {
            string from = Path.Combine(template, folder);
            if (!Directory.Exists(from))
            {
                continue;                        // the template ships no Resources of its own
            }

            string to = Path.Combine(destination, folder);
            Directory.CreateDirectory(to);

            foreach (string file in Directory.EnumerateFiles(from))
            {
                File.Copy(file, Path.Combine(to, LevelName(Path.GetFileName(file))));
            }
        }

        if (!IsDesign(destination))
        {
            throw new InvalidOperationException(
                $"The copy of the template into '{destination}' did not produce a design.");
        }

        return destination;
    }
}
