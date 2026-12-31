using Arcadia.Emulators;

namespace Arcadia.Tests;

public sealed class SystemTitleTrackerTests
{
    private static string TempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "ArcadiaTitleTrackerTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static Dictionary<string, IReadOnlyList<string>> Library(params (string System, string[] Titles)[] entries) =>
        entries.ToDictionary(entry => entry.System, entry => (IReadOnlyList<string>)entry.Titles, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public async Task FirstCheckSavesBaselineThenReportsNewFolderFilesAndLibraryTitles()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "system-tracking.json");
            string folder = Path.Combine(root, "PS5");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Astro Bot.pkg"), "a");
            File.WriteAllText(Path.Combine(folder, "Notes.txt"), "not a title");
            Directory.CreateDirectory(Path.Combine(folder, "Sub"));
            File.WriteAllText(Path.Combine(folder, "Sub", "Returnal.PKG"), "b");

            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("PlayStation 5", folder);
            Assert.Equal(folder, tracker.GetFolder("PlayStation 5"));

            var first = await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5", "PlayStation 4" },
                Library(("PlayStation 5", new[] { "Astro Bot" }), ("PlayStation 4", new[] { "Bloodborne" })),
                new Dictionary<string, string[]> { ["PlayStation 5"] = new[] { ".pkg" }, ["PlayStation 4"] = new[] { ".pkg" } });

            var firstPs5 = first.Single(result => result.SystemName == "PlayStation 5");
            Assert.True(firstPs5.IsFirstCheck);
            Assert.Equal(0, firstPs5.NewTitleCount);
            Assert.Equal(2, firstPs5.FolderTitleCount);
            Assert.Equal(1, firstPs5.LibraryTitleCount);
            Assert.True(firstPs5.FolderExists);
            Assert.Empty(firstPs5.Errors);
            var firstPs4 = first.Single(result => result.SystemName == "PlayStation 4");
            Assert.True(firstPs4.IsFirstCheck);
            Assert.False(firstPs4.HasFolder);

            File.WriteAllText(Path.Combine(folder, "Demon's Souls.pkg"), "c");
            File.WriteAllText(Path.Combine(folder, "cover.jpg"), "ignored");
            var second = await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5", "PlayStation 4" },
                Library(("PlayStation 5", new[] { "Astro Bot", "Demon's Souls" }), ("PlayStation 4", new[] { "Bloodborne", "Ghost of Tsushima" })),
                new Dictionary<string, string[]> { ["PlayStation 5"] = new[] { ".pkg" }, ["PlayStation 4"] = new[] { ".pkg" } });

            var secondPs5 = second.Single(result => result.SystemName == "PlayStation 5");
            Assert.False(secondPs5.IsFirstCheck);
            Assert.Equal(new[] { "Demon's Souls" }, secondPs5.NewFolderTitles);
            Assert.Equal(new[] { "Demon's Souls" }, secondPs5.NewLibraryTitles);
            Assert.Equal(2, secondPs5.NewTitleCount);
            Assert.Equal(3, secondPs5.FolderTitleCount);

            var secondPs4 = second.Single(result => result.SystemName == "PlayStation 4");
            Assert.Equal(new[] { "Ghost of Tsushima" }, secondPs4.NewLibraryTitles);
            Assert.Empty(secondPs4.NewFolderTitles);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SnapshotsAndFoldersPersistAcrossTrackerInstances()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "state", "system-tracking.json");
            string folder = Path.Combine(root, "PS4");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Bloodborne.pkg"), "a");

            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("PlayStation 4", folder);
            await tracker.CheckForNewTitlesAsync(new[] { "PlayStation 4" }, Library(("PlayStation 4", new[] { "Bloodborne" })));
            Assert.True(File.Exists(store));

            File.WriteAllText(Path.Combine(folder, "Ghost of Tsushima.pkg"), "b");
            var reloaded = new SystemTitleTracker(store);
            Assert.Equal(folder, reloaded.GetFolder("PlayStation 4"));
            var result = (await reloaded.CheckForNewTitlesAsync(
                new[] { "PlayStation 4" },
                Library(("PlayStation 4", new[] { "Bloodborne", "Ghost of Tsushima" })))).Single();

            Assert.False(result.IsFirstCheck);
            Assert.Equal(new[] { "Ghost of Tsushima" }, result.NewFolderTitles);
            Assert.Equal(new[] { "Ghost of Tsushima" }, result.NewLibraryTitles);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ChangingFolderResetsFolderBaselineWithoutFalseNewTitles()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "tracking.json");
            string firstFolder = Path.Combine(root, "old");
            string secondFolder = Path.Combine(root, "new");
            Directory.CreateDirectory(firstFolder);
            Directory.CreateDirectory(secondFolder);
            File.WriteAllText(Path.Combine(firstFolder, "Game A.pkg"), "a");
            File.WriteAllText(Path.Combine(secondFolder, "Game A.pkg"), "a");
            File.WriteAllText(Path.Combine(secondFolder, "Game B.pkg"), "b");

            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("PlayStation 5", firstFolder);
            await tracker.CheckForNewTitlesAsync(new[] { "PlayStation 5" }, Library(("PlayStation 5", new[] { "Game A" })));

            tracker.SetFolder("PlayStation 5", secondFolder);
            var afterChange = (await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5" }, Library(("PlayStation 5", new[] { "Game A" })))).Single();
            Assert.False(afterChange.IsFirstCheck);
            Assert.Empty(afterChange.NewFolderTitles);
            Assert.Equal(2, afterChange.FolderTitleCount);

            File.WriteAllText(Path.Combine(secondFolder, "Game C.pkg"), "c");
            var next = (await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5" }, Library(("PlayStation 5", new[] { "Game A" })))).Single();
            Assert.Equal(new[] { "Game C" }, next.NewFolderTitles);

            tracker.SetFolder("PlayStation 5", null);
            Assert.Equal(string.Empty, tracker.GetFolder("PlayStation 5"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MissingFolderIsReportedAndLibraryDetectionStillWorks()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "tracking.json");
            string missing = Path.Combine(root, "does-not-exist");
            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("PlayStation 5", missing);

            var first = (await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5" }, Library(("PlayStation 5", new[] { "Astro Bot" })))).Single();
            Assert.True(first.HasFolder);
            Assert.False(first.FolderExists);
            Assert.Contains(first.Errors, error => error.Contains("Folder not found"));

            var second = (await tracker.CheckForNewTitlesAsync(
                new[] { "PlayStation 5" }, Library(("PlayStation 5", new[] { "Astro Bot", "Returnal" })))).Single();
            Assert.Equal(new[] { "Returnal" }, second.NewLibraryTitles);
            Assert.Contains("Folder not found", second.Errors.Single());
            Assert.Equal(0, second.FolderTitleCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FolderTitlesUsePlayStationGameFolderNameForEbootFiles()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "tracking.json");
            string folder = Path.Combine(root, "PS4");
            string firstGame = Directory.CreateDirectory(Path.Combine(folder, "Bloodborne")).FullName;
            File.WriteAllBytes(Path.Combine(firstGame, "eboot.bin"), new byte[] { 1 });
            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("PlayStation 4", folder);
            var extensions = new Dictionary<string, string[]> { ["PlayStation 4"] = new[] { ".bin" } };

            var first = (await tracker.CheckForNewTitlesAsync(new[] { "PlayStation 4" }, Library(), extensions)).Single();
            Assert.Equal(1, first.FolderTitleCount);

            string secondGame = Directory.CreateDirectory(Path.Combine(folder, "Returnal")).FullName;
            File.WriteAllBytes(Path.Combine(secondGame, "eboot.bin"), new byte[] { 1 });
            var second = (await tracker.CheckForNewTitlesAsync(new[] { "PlayStation 4" }, Library(), extensions)).Single();
            Assert.Equal(new[] { "Returnal" }, second.NewFolderTitles);
            Assert.Equal(2, second.FolderTitleCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DefaultExtensionsAreUsedWhenNoExtensionMapIsProvided()
    {
        string root = TempDirectory();
        try
        {
            string store = Path.Combine(root, "tracking.json");
            string folder = Path.Combine(root, "nds");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Mario Kart DS.nds"), "a");
            File.WriteAllText(Path.Combine(folder, "readme.txt"), "b");
            var tracker = new SystemTitleTracker(store);
            tracker.SetFolder("Nintendo DS", folder);

            var result = (await tracker.CheckForNewTitlesAsync(
                new[] { "Nintendo DS" }, Library(("Nintendo DS", new[] { "Mario Kart DS" })))).Single();

            Assert.Equal(1, result.FolderTitleCount);
            Assert.Contains(".nds", SystemTitleTracker.DefaultExtensionsForSystem("Nintendo DS"));
            Assert.Contains(".pkg", SystemTitleTracker.DefaultExtensionsForSystem("PlayStation 5"));
            Assert.Contains(".iso", SystemTitleTracker.DefaultExtensionsForSystem("Unknown System"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
