using System.IO;
using Arcadia.UI.Tabs;

namespace Arcadia.Tests;

public sealed class DiscoverFeedParserTests
{
    [Fact]
    public void ParsesRssAndAtomFeedsWithLinks()
    {
        const string rss = """
            <rss version="2.0"><channel>
              <title>Test</title>
              <item>
                <title>RSS game</title>
                <pubDate>Today</pubDate>
                <description>RSS description</description>
                <link>https://example.com/rss</link>
              </item>
            </channel></rss>
            """;
        const string atom = """
            <feed xmlns="http://www.w3.org/2005/Atom">
              <title>Test</title>
              <entry>
                <title>Atom game</title>
                <updated>Today</updated>
                <link href="https://example.com/atom" />
              </entry>
            </feed>
            """;

        var rssEntry = Assert.Single(DiscoverFeedParser.Parse("RSS source", rss));
        Assert.Equal("RSS game", rssEntry.Title);
        Assert.Contains("RSS source", rssEntry.Subtitle);
        Assert.Equal("RSS description", rssEntry.Description);
        Assert.Equal("https://example.com/rss", rssEntry.Url);

        var atomEntry = Assert.Single(DiscoverFeedParser.Parse("Atom source", atom));
        Assert.Equal("Atom game", atomEntry.Title);
        Assert.Contains("Atom source", atomEntry.Subtitle);
        Assert.Equal("https://example.com/atom", atomEntry.Url);
    }

    [Fact]
    public void RejectsUnknownFeedFormats()
    {
        Assert.Throws<InvalidDataException>(() => DiscoverFeedParser.Parse("Test", "<html></html>"));
    }
}
