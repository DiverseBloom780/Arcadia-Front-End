using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Launchers;
using Arcadia.UI.Tabs;
using Arcadia.UI.Windows;

namespace Arcadia.Tests;

public sealed class SettingsTabSmokeTests
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;

    private static void EnsureWpfApplication()
    {
        if (_dispatcher != null) return;
        using var ready = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/Arcadia;component/Themes/DarkTheme.xaml", UriKind.Relative)
            });
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/Arcadia;component/Themes/PremiumTheme.xaml", UriKind.Relative)
            });
            _dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        ready.Wait();
    }

    private static Exception? RunOnSta(Action action)
    {
        lock (Gate)
        {
            EnsureWpfApplication();
            Exception? error = null;
            _dispatcher!.Invoke(() =>
            {
                try { action(); }
                catch (Exception ex) { error = ex; }
            });
            return error;
        }
    }

    [Fact]
    public void SettingsTabConstructsAndLaysOutAllCategories()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaSettingsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var settings = new SettingsManager(Path.Combine(tempFolder, "settings.json"));
                var tab = new SettingsTab(settings);
                Layout(tab);
                var categories = (ListBox)tab.FindName("SettingsCategories");
                for (int index = 1; index < categories.Items.Count; index++)
                {
                    categories.SelectedIndex = index;
                    Layout(tab);
                }
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SystemsTabConstructsAndLaysOutWithIsolatedDataRoot()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaSystemsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                database.AddGame(new Game { Id = "g1", Title = "Astro Bot", Platform = "PlayStation 5" });
                var manager = new EmulatorManagerService(database);
                var wheel = new WheelManagerService(dataPaths.WheelSettingsFilePath);
                using var tab = new SystemsTab(database, manager, dataPaths, wheel);
                Layout(tab);
                var list = (ListBox)tab.FindName("SystemsList");
                var detail = (Border)tab.FindName("SystemDetailPanel");
                var card = Assert.IsType<SystemCardViewModel>(list.SelectedItem);
                Assert.NotNull(card.TileImage);
                Assert.True(card.TileImage!.IsFrozen);
                Assert.Equal(Visibility.Visible, detail.Visibility);
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SystemArtworkCreatesFrozenTileImagesForConsoleFamilies()
    {
        var error = RunOnSta(() =>
        {
            string[] systems =
            {
                "PlayStation 5", "PlayStation 4", "PlayStation 3", "PlayStation 2", "PlayStation", "PlayStation Portable", "PlayStation Vita",
                "Xbox Series X", "Xbox Series S", "Xbox One", "Xbox 360", "Original Xbox",
                "Nintendo Switch", "Wii U", "Wii", "GameCube", "SNES", "NES", "Nintendo 64", "Game Boy", "Game Boy Advance", "Game Boy Color", "Nintendo DS", "Nintendo 3DS",
                "Sega Genesis", "Dreamcast", "Sega Saturn", "Atari 2600", "Arcade", "Windows", "Custom System"
            };
            foreach (string system in systems)
            {
                var image = SystemArtwork.CreateTileImage(system);
                Assert.NotNull(image);
                Assert.True(image.IsFrozen);
            }
        });
        Assert.Null(error);
    }

    [Fact]
    public void RomImportWindowListsPlatformsAndEmulatorsAndMatchesThem()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaRomImportTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                string exe = Path.Combine(tempFolder, "fakeemu.exe");
                File.WriteAllText(exe, string.Empty);
                database.SaveEmulator(new Emulator
                {
                    Id = "emu1", Name = "Test Emu", ExecutablePath = exe, WorkingDirectory = tempFolder,
                    SupportedPlatforms = new List<string> { "PlayStation 5" },
                    SupportedExtensions = new List<string> { ".rom" }, CommandLineTemplate = "{rom}"
                });
                var manager = new EmulatorManagerService(database);
                var window = new RomImportWindow(manager, new RomImportService(database), database);
                try
                {
                    var platformCombo = (ComboBox)window.FindName("PlatformCombo");
                    var emulatorCombo = (ComboBox)window.FindName("EmulatorCombo");
                    var extensions = (TextBox)window.FindName("ExtensionsBox");
                    Assert.Contains("PlayStation 5", platformCombo.Items.OfType<string>());
                    Assert.Contains("GameCube", platformCombo.Items.OfType<string>());
                    var choice = Assert.IsType<EmulatorChoice>(emulatorCombo.SelectedItem);
                    Assert.Equal("Test Emu", choice.Display);
                    Assert.Equal("PlayStation 5", platformCombo.SelectedItem);
                    Assert.Equal(".rom", extensions.Text);
                }
                finally
                {
                    window.Close();
                }
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LibraryTabShowsDetailsAndClearsStaleSelectionAfterFiltering()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaLibraryTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                database.AddGame(new Game
                {
                    Id = "g1", Title = "Astro Bot", Platform = "PlayStation 5", Genre = "Platformer",
                    IsFavorite = true, PlayTime = 4.5, TimesPlayed = 3
                });
                database.AddGame(new Game { Id = "g2", Title = "Bloodborne", Platform = "PlayStation 4", Genre = "Action RPG" });
                var games = database.GetAllGames();
                var tab = new LibraryTab(games, database);
                Layout(tab);
                var list = (ListView)tab.FindName("GameListView");
                var title = (TextBlock)tab.FindName("SelectedGameTitle");
                var info = (TextBlock)tab.FindName("SelectedGameInfo");
                var placeholder = (StackPanel)tab.FindName("DetailPlaceholderPanel");
                var placeholderText = (TextBlock)tab.FindName("DetailPlaceholderText");
                var launch = (Button)tab.FindName("LaunchGameButton");
                var remove = (Button)tab.FindName("RemoveGameButton");
                var search = (TextBox)tab.FindName("SearchBox");
                Assert.Equal("Select a game", title.Text);
                Assert.False(launch.IsEnabled);
                Assert.False(remove.IsEnabled);
                Assert.Equal(Visibility.Visible, placeholder.Visibility);
                Assert.Equal("Select a game to view details", placeholderText.Text);

                list.SelectedItem = games.First(game => game.Id == "g1");
                Layout(tab);
                Assert.Equal("Astro Bot", title.Text);
                Assert.Contains("Favorite: Yes", info.Text);
                Assert.Contains("Play time: 4.5 h", info.Text);
                Assert.Equal(Visibility.Visible, placeholder.Visibility);
                Assert.Equal("No box art or fan art found for this game yet.", placeholderText.Text);
                Assert.True(launch.IsEnabled);
                Assert.True(remove.IsEnabled);

                search.Text = "Bloodborne";
                Layout(tab);
                Assert.Equal("Select a game", title.Text);
                Assert.Equal(string.Empty, info.Text);
                Assert.False(launch.IsEnabled);
                Assert.False(remove.IsEnabled);
                Assert.Equal(Visibility.Visible, placeholder.Visibility);
                Assert.Equal("Select a game to view details", placeholderText.Text);
                Assert.Single(list.Items);

                list.SelectedItem = list.Items[0];
                Layout(tab);
                Assert.Equal("Bloodborne", title.Text);
                Assert.Contains("Platform: PLAYSTATION 4", info.Text);

                search.Text = string.Empty;
                Layout(tab);
                Assert.Equal("Bloodborne", title.Text);

                tab.RemoveGameFromLibrary(games.First(game => game.Id == "g2"));
                Layout(tab);
                Assert.Null(database.GetGame("g2"));
                Assert.Equal("Astro Bot", Assert.Single(games).Title);
                Assert.Equal("Select a game", title.Text);
                Assert.False(launch.IsEnabled);
                Assert.False(remove.IsEnabled);
                Assert.Equal("1 of 1 games shown", ((TextBlock)tab.FindName("LibraryStatusText")).Text);
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LibraryTabMediaButtonsFollowSelectedGame()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaLibraryMediaTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                database.AddGame(new Game { Id = "g1", Title = "Astro Bot", Platform = "PlayStation 5" });
                string videoPath = Path.Combine(tempFolder, "theme.mp4");
                File.WriteAllBytes(videoPath, new byte[] { 0, 1, 2 });
                database.AddGame(new Game
                {
                    Id = "g2", Title = "Bloodborne", Platform = "PlayStation 4", VideoPreviewPath = videoPath
                });
                var games = database.GetAllGames();
                var tab = new LibraryTab(games, database);
                Layout(tab);
                var list = (ListView)tab.FindName("GameListView");
                var download = (Button)tab.FindName("DownloadArtworkButton");
                var play = (Button)tab.FindName("PlayVideoThemeButton");
                var set = (Button)tab.FindName("SetVideoThemeButton");
                var clear = (Button)tab.FindName("ClearVideoThemeButton");
                var status = (TextBlock)tab.FindName("MediaStatusText");
                Assert.NotNull(tab.FindName("DetailVideoTheme"));
                Assert.False(download.IsEnabled);
                Assert.False(play.IsEnabled);
                Assert.False(set.IsEnabled);
                Assert.False(clear.IsEnabled);

                list.SelectedItem = games.First(game => game.Id == "g1");
                Layout(tab);
                Assert.True(download.IsEnabled);
                Assert.True(set.IsEnabled);
                Assert.False(play.IsEnabled);
                Assert.False(clear.IsEnabled);
                Assert.Equal(string.Empty, status.Text);

                list.SelectedItem = games.First(game => game.Id == "g2");
                Layout(tab);
                Assert.True(download.IsEnabled);
                Assert.True(set.IsEnabled);
                Assert.True(play.IsEnabled);
                Assert.True(clear.IsEnabled);
                Assert.Contains("PLAY VIDEO THEME", play.Content?.ToString());
                Assert.Contains("Video theme ready", status.Text);

                var search = (TextBox)tab.FindName("SearchBox");
                search.Text = "Astro";
                Layout(tab);
                Assert.False(download.IsEnabled);
                Assert.False(play.IsEnabled);
                Assert.False(set.IsEnabled);
                Assert.False(clear.IsEnabled);
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PlatformsTabBindsSavedEmulatorAndClearsFieldsForNoEmulator()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaPlatformsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                string exe = Path.Combine(tempFolder, "fakeemu.exe");
                File.WriteAllText(exe, string.Empty);
                database.SaveEmulator(new Emulator
                {
                    Id = "emu1", Name = "Test Emulator", ExecutablePath = exe, WorkingDirectory = tempFolder,
                    SupportedPlatforms = new List<string> { "PlayStation 2" },
                    SupportedExtensions = new List<string> { ".iso" }, CommandLineTemplate = "{rom}"
                });
                var manager = new EmulatorManagerService(database);
                var platformConfig = new PlatformConfigService(dataPaths.PlatformSettingsFilePath);
                var tab = new PlatformsTab(database, manager, platformConfig, dataPaths);
                Layout(tab);
                var list = (ListBox)tab.FindName("PlatformList");
                var combo = (ComboBox)tab.FindName("EmulatorCombo");
                var executable = (TextBox)tab.FindName("ExecutablePathBox");
                Assert.NotNull(tab.FindName("AddEmulatorButton"));
                var ps2 = ((IEnumerable<PlatformRow>)list.ItemsSource).First(row => row.SystemName == "PlayStation 2");
                list.SelectedItem = ps2;
                Layout(tab);
                var selected = Assert.IsType<EmulatorChoice>(combo.SelectedItem);
                Assert.Equal("emu1", selected.Id);
                Assert.Equal("Test Emulator", selected.Display);
                Assert.True(executable.IsEnabled);
                Assert.Contains(combo.Items.OfType<EmulatorChoice>(), choice => choice.Display == "No emulator assigned");

                combo.SelectedItem = combo.Items.OfType<EmulatorChoice>().First(choice => choice.Id.Length == 0);
                Layout(tab);
                Assert.False(executable.IsEnabled);
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void WorkspaceMenuTabsConstructAndLayOutWithIsolatedDataRoot()
    {
        string tempFolder = Path.Combine(Path.GetTempPath(), "ArcadiaWorkspaceTabsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        try
        {
            var error = RunOnSta(() =>
            {
                var dataPaths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", tempFolder });
                var database = new GameDatabase(dataPaths.DatabaseFilePath);
                database.AddGame(new Game
                {
                    Id = "g1", Title = "Astro Bot", Platform = "PlayStation 5", PlayTime = 3.5, TimesPlayed = 2,
                    LastPlayed = new DateTime(2026, 12, 20, 10, 0, 0)
                });
                database.AddGame(new Game { Id = "g2", Title = "Bloodborne", Platform = "PlayStation 4" });
                var emulatorManager = new EmulatorManagerService(database);
                var settings = new SettingsManager(dataPaths.SettingsFilePath);
                var wheel = new WheelManagerService(dataPaths.WheelSettingsFilePath);
                var platformConfig = new PlatformConfigService(dataPaths.PlatformSettingsFilePath);
                var pluginManager = new PluginManagerService(settings);

                var wheelTab = new WheelManagerTab(database, emulatorManager, wheel);
                Layout(wheelTab);
                var wheelList = (ItemsControl)wheelTab.FindName("SystemsList");
                Assert.True(wheelList.Items.Count >= 2);

                var platformsTab = new PlatformsTab(database, emulatorManager, platformConfig, dataPaths);
                Layout(platformsTab);
                var platformList = (ListBox)platformsTab.FindName("PlatformList");
                Assert.NotNull(platformList.SelectedItem);

                var pluginsTab = new PluginsTab(pluginManager);
                Layout(pluginsTab);
                var pluginList = (ItemsControl)pluginsTab.FindName("PluginsList");
                Assert.Equal(7, pluginList.Items.Count);

                var statsTab = new PlayStatsTab(database);
                Layout(statsTab);
                Assert.Equal("2", ((TextBlock)statsTab.FindName("TotalGamesText")).Text);
            });
            Assert.Null(error);
        }
        finally
        {
            try { Directory.Delete(tempFolder, recursive: true); } catch { }
        }
    }

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(1600, 900));
        element.Arrange(new Rect(0, 0, 1600, 900));
        element.UpdateLayout();
    }
}
