using Arcadia.UI.Tabs;

namespace Arcadia.Tests;

public sealed class DiscoverStoreParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EpicParserListsCurrentAndUpcomingFreeGames()
    {
        const string json = """
            {"data":{"Catalog":{"searchStore":{"elements":[
              {"title":"Free Now Game","description":"Free Now Game","productSlug":"free-now-game-123",
               "price":{"totalPrice":{"discountPrice":0,"originalPrice":1999,"currencyCode":"USD","fmtPrice":{"originalPrice":"$19.99"}}},
               "promotions":{"promotionalOffers":[{"promotionalOffers":[
                 {"startDate":"2026-12-20T16:00:00.000Z","endDate":"2026-12-21T16:00:00.000Z"}]}],"upcomingPromotionalOffers":[]}},
              {"title":"Mystery Game 6 - Holiday Sale","description":"Mystery Game 6 - Holiday Sale","productSlug":"[]",
               "price":{"totalPrice":{"discountPrice":0,"originalPrice":0}},
               "promotions":{"promotionalOffers":[],"upcomingPromotionalOffers":[{"promotionalOffers":[
                 {"startDate":"2026-12-21T16:00:00.000Z","endDate":"2026-12-22T16:00:00.000Z"}]}]}},
              {"title":"Normal Paid Game","price":{"totalPrice":{"discountPrice":2999,"originalPrice":2999}},
               "promotions":{"promotionalOffers":[],"upcomingPromotionalOffers":[]}},
              {"title":"Slug From Mapping","productSlug":null,
               "price":{"totalPrice":{"discountPrice":0,"originalPrice":0}},
               "catalogNs":{"mappings":[{"pageSlug":"mapped-game-slug"}]},
               "promotions":{"promotionalOffers":[{"promotionalOffers":[
                 {"startDate":"2026-12-20T16:00:00.000Z","endDate":"2026-12-21T16:00:00.000Z"}]}],"upcomingPromotionalOffers":[]}}
            ]}}}}
            """;

        var items = DiscoverStoreParser.ParseEpicFreeGames(json, Now);

        Assert.Equal(3, items.Count);
        Assert.Equal("Free Now Game", items[0].Title);
        Assert.StartsWith("FREE NOW", items[0].Subtitle);
        Assert.Contains("$19.99", items[0].Subtitle);
        Assert.Equal("https://store.epicgames.com/en-US/p/free-now-game-123", items[0].Url);
        Assert.Equal("Slug From Mapping", items[1].Title);
        Assert.Equal("https://store.epicgames.com/en-US/p/mapped-game-slug", items[1].Url);
        Assert.Equal("Mystery Game 6 - Holiday Sale", items[2].Title);
        Assert.StartsWith("FREE SOON", items[2].Subtitle);
        Assert.Equal("https://store.epicgames.com/en-US/free-games", items[2].Url);
        Assert.DoesNotContain(items, item => item.Title == "Normal Paid Game");
    }

    [Fact]
    public void EpicParserReturnsEmptyListForMissingElements()
    {
        var items = DiscoverStoreParser.ParseEpicFreeGames("""{"data":{"Catalog":{"searchStore":{"elements":[]}}}}""", Now);
        Assert.Empty(items);
    }

    [Fact]
    public void GogFreeParserSkipsDemosAndLabelsGiveaways()
    {
        const string json = """
            {"products":[
              {"title":"Always Free Game","slug":"always_free_game",
               "genres":[{"name":"Shooter"},{"name":"Horror"}],
               "price":{"discount":null,"final":"$0.00","base":"$0.00",
                        "finalMoney":{"amount":"0.00"},"baseMoney":{"amount":"0.00"}},
               "storeLink":"https://www.gog.com/en/game/always_free_game"},
              {"title":"Free Demo","slug":"free_demo",
               "price":{"discount":null,"final":"$0.00","base":"$0.00","finalMoney":{"amount":"0.00"}},
               "storeLink":"https://www.gog.com/en/game/free_demo"},
              {"title":"Giveaway Game","slug":"giveaway_game",
               "price":{"discount":"-100%","final":"$0.00","base":"$8.99",
                        "finalMoney":{"amount":"0.00"},"baseMoney":{"amount":"8.99"}},
               "storeLink":"https://www.gog.com/en/game/giveaway_game"},
              {"title":"Paid Game","slug":"paid_game",
               "price":{"discount":"-50%","final":"$4.99","base":"$9.99","finalMoney":{"amount":"4.99"}},
               "storeLink":"https://www.gog.com/en/game/paid_game"}
            ]}
            """;

        var items = DiscoverStoreParser.ParseGogFreeGames(json);

        Assert.Equal(2, items.Count);
        Assert.Equal("Always Free Game", items[0].Title);
        Assert.Equal("FREE · permanently free", items[0].Subtitle);
        Assert.Contains("Shooter", items[0].Description);
        Assert.Equal("https://www.gog.com/en/game/always_free_game", items[0].Url);
        Assert.Equal("Giveaway Game", items[1].Title);
        Assert.Contains("FREE TO KEEP", items[1].Subtitle);
        Assert.Contains("$8.99", items[1].Subtitle);
        Assert.DoesNotContain(items, item => item.Title.Contains("Demo"));
    }

    [Fact]
    public void GogSaleParserSkipsFreeItemsAndKeepsDiscountText()
    {
        const string json = """
            {"products":[
              {"title":"Half Off Game","slug":"half_off_game",
               "price":{"discount":"-50%","final":"$4.99","base":"$9.99"},
               "storeLink":"https://www.gog.com/en/game/half_off_game"},
              {"title":"Free Giveaway","slug":"free_giveaway",
               "price":{"discount":"-100%","final":"$0.00","base":"$8.99"},
               "storeLink":"https://www.gog.com/en/game/free_giveaway"}
            ]}
            """;

        var items = DiscoverStoreParser.ParseGogSales(json);

        var item = Assert.Single(items);
        Assert.Equal("Half Off Game", item.Title);
        Assert.Equal("-50% · $4.99 (was $9.99)", item.Subtitle);
        Assert.Equal("https://www.gog.com/en/game/half_off_game", item.Url);
    }

    [Fact]
    public void FeedParserCleansHtmlAndPrefersAlternateAtomLink()
    {
        const string rss = """
            <rss version="2.0"><channel><title>Test</title>
              <item>
                <title>News &amp;amp; Notes</title>
                <pubDate>Mon, 21 Dec 2026 08:00:00 GMT</pubDate>
                <description>&lt;p&gt;Hello &amp;amp; &lt;b&gt;world&lt;/b&gt;&lt;/p&gt;</description>
                <link> https://example.com/news </link>
              </item>
            </channel></rss>
            """;
        const string atom = """
            <feed xmlns="http://www.w3.org/2005/Atom">
              <title>Test</title>
              <entry>
                <title>Release 1.0</title>
                <updated>2026-12-21T08:00:00Z</updated>
                <link rel="self" href="https://example.com/feed" />
                <link rel="alternate" href="https://example.com/release" />
              </entry>
            </feed>
            """;

        var rssEntry = Assert.Single(DiscoverFeedParser.Parse("RSS source", rss));
        Assert.Equal("News & Notes", rssEntry.Title);
        Assert.Equal("Hello & world", rssEntry.Description);
        Assert.Equal("https://example.com/news", rssEntry.Url);

        var atomEntry = Assert.Single(DiscoverFeedParser.Parse("Atom source", atom));
        Assert.Equal("https://example.com/release", atomEntry.Url);
        Assert.Contains("Atom source", atomEntry.Subtitle);
    }
}
