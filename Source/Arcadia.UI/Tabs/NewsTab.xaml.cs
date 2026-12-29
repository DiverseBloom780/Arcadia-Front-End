using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Arcadia.UI.Tabs
{
    public partial class NewsTab : UserControl
    {
        private const string EpicFreeGamesPage = "https://store.epicgames.com/en-US/free-games";
        private const string GogFreeGamesPage = "https://www.gog.com/en/promo/free_games";
        private const string EpicUrl = "https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=en-US&country=US&allowCountries=US";
        private const string GogFreeUrl = "https://catalog.gog.com/v1/catalog?countryCode=US&locale=en-US&currencyCode=USD&productType=in%3Agame&price=between%3A0%2C0&limit=48&order=desc%3Apopularity";
        private const string GogSaleUrl = "https://catalog.gog.com/v1/catalog?countryCode=US&locale=en-US&currencyCode=USD&limit=30&order=desc%3Adiscount&productType=in%3Agame";

        private static readonly HttpClient Client = CreateClient();

        public NewsTab()
        {
            InitializeComponent();
            Loaded += async (_, _) => await RefreshAsync();
        }

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Arcadia/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json, application/atom+xml, application/rss+xml, application/xml, text/xml, */*");
            return client;
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

        private async Task RefreshAsync()
        {
            StatusText.Text = "Refreshing free games, store deals and news...";
            var results = await Task.WhenAll(
                LoadSourceAsync("Epic Games Store", LoadEpicAsync),
                LoadSourceAsync("GOG free games", LoadGogFreeAsync),
                LoadSourceAsync("GOG sale feed", LoadGogSaleAsync),
                LoadSourceAsync("PC game news", LoadUpcomingAsync),
                LoadSourceAsync("shadPS4 releases", () => LoadEmulationAsync("shadPS4", "https://github.com/shadps4-emu/shadPS4/releases.atom")),
                LoadSourceAsync("RPCS3 releases", () => LoadEmulationAsync("RPCS3", "https://github.com/RPCS3/rpcs3/releases.atom")),
                LoadSourceAsync("SharpEmu commits", () => LoadEmulationAsync("SharpEmu", "https://github.com/sharpemu/sharpemu/commits/main.atom")));

            var epic = results[0];
            var gogFree = results[1];
            var gogSale = results[2];
            var upcoming = results[3];
            var shadPs4 = results[4];
            var rpcs3 = results[5];
            var sharpEmu = results[6];

            EpicList.ItemsSource = epic.Items;
            GogFreeList.ItemsSource = gogFree.Items;
            GogList.ItemsSource = gogSale.Items;
            UpcomingList.ItemsSource = upcoming.Items;
            EmulationList.ItemsSource = shadPs4.Items.Concat(rpcs3.Items).Concat(sharpEmu.Items)
                .GroupBy(item => item.Title + "|" + item.Url, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            var failures = results.Where(result => result.Error != null).Select(result => result.Name).ToList();
            int liveItems = results.Where(result => result.Error == null).Sum(result => result.LiveCount);
            StatusText.Text = failures.Count == 0
                ? $"Updated {DateTime.Now:g}  •  {liveItems} live items  •  Double-click an item to open its source."
                : $"Updated {DateTime.Now:g}  •  Could not load: {string.Join(", ", failures)}. Other sources still loaded.";
        }

        private static async Task<SourceResult> LoadSourceAsync(string name, Func<Task<List<DiscoverItem>>> loader)
        {
            try
            {
                var items = await loader();
                return new SourceResult(name, items, null, items.Count(item => !string.IsNullOrWhiteSpace(item.Url)));
            }
            catch (Exception ex)
            {
                string reason = string.IsNullOrWhiteSpace(ex.Message) ? "The source did not respond." : ex.Message;
                var fallback = new List<DiscoverItem>
                {
                    new($"Could not load {name}", "Check your connection and select REFRESH. " + reason, string.Empty, string.Empty)
                };
                return new SourceResult(name, fallback, reason, 0);
            }
        }

        private static async Task<List<DiscoverItem>> LoadEpicAsync()
        {
            string json = await Client.GetStringAsync(EpicUrl);
            var items = DiscoverStoreParser.ParseEpicFreeGames(json, DateTimeOffset.UtcNow).Select(ToDiscoverItem).ToList();
            if (items.Count == 0)
                items.Add(new DiscoverItem("No Epic giveaways listed right now",
                    "Epic has not published a current or upcoming free game for this region yet.",
                    "Open the Epic free games page to check again later.", EpicFreeGamesPage));
            return items;
        }

        private static async Task<List<DiscoverItem>> LoadGogFreeAsync()
        {
            string json = await Client.GetStringAsync(GogFreeUrl);
            var items = DiscoverStoreParser.ParseGogFreeGames(json).Select(ToDiscoverItem).ToList();
            if (items.Count == 0)
                items.Add(new DiscoverItem("No free GOG games found right now",
                    "GOG lists no free or 100%-off games for this region at the moment.",
                    "Open the GOG free games page to check again later.", GogFreeGamesPage));
            return items;
        }

        private static async Task<List<DiscoverItem>> LoadGogSaleAsync()
        {
            string json = await Client.GetStringAsync(GogSaleUrl);
            var items = DiscoverStoreParser.ParseGogSales(json).Select(ToDiscoverItem).ToList();
            if (items.Count == 0)
                items.Add(new DiscoverItem("No GOG sales found right now",
                    "The GOG catalog returned no discounted games for this region.",
                    string.Empty, "https://www.gog.com/en/games?discounted=true"));
            return items;
        }

        private static async Task<List<DiscoverItem>> LoadUpcomingAsync()
        {
            var items = await LoadFeedAsync("PC game news", "https://www.pcgamer.com/rss/");
            var keywords = new[] { "release", "announce", "upcoming", "revealed", "launch", "coming" };
            var filtered = items.Where(item => keywords.Any(word => item.Title.Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();
            return (filtered.Count > 0 ? filtered : items).Take(15).ToList();
        }

        private static async Task<List<DiscoverItem>> LoadEmulationAsync(string name, string url)
        {
            var items = await LoadFeedAsync(name, url);
            foreach (var item in items) item.Subtitle = name + "  •  " + item.Subtitle;
            return items.Take(10).ToList();
        }

        private static async Task<List<DiscoverItem>> LoadFeedAsync(string source, string url)
        {
            string xml = await Client.GetStringAsync(url);
            return DiscoverFeedParser.Parse(source, xml)
                .Select(entry => new DiscoverItem(entry.Title, entry.Subtitle, entry.Description, entry.Url))
                .ToList();
        }

        private static DiscoverItem ToDiscoverItem(DiscoverStoreItem item) =>
            new(item.Title, item.Subtitle, item.Description, item.Url);

        private void Item_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBox list && list.SelectedItem is DiscoverItem item &&
                Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
        }

        private sealed record SourceResult(string Name, List<DiscoverItem> Items, string? Error, int LiveCount);

        private sealed class DiscoverItem
        {
            public string Title { get; }
            public string Subtitle { get; set; }
            public string Description { get; }
            public string Url { get; }
            public DiscoverItem(string title, string subtitle, string description, string url) =>
                (Title, Subtitle, Description, Url) = (title, subtitle, description, url);
        }
    }
}
