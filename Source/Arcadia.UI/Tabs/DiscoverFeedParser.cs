using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Arcadia.UI.Tabs;

public sealed record DiscoverFeedEntry(string Title, string Subtitle, string Description, string Url);

/// <summary>Parses the RSS 2.0 and Atom feeds used by the Discover tab and cleans HTML for display.</summary>
public static class DiscoverFeedParser
{
    private static readonly Regex HtmlTagPattern = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex WhitespacePattern = new(@"\s+", RegexOptions.Compiled);

    public static IReadOnlyList<DiscoverFeedEntry> Parse(string source, string xml)
    {
        var document = XDocument.Parse(xml);
        var root = document.Root ?? throw new InvalidDataException("The feed is empty.");

        if (root.Name.LocalName == "feed")
        {
            XNamespace ns = root.Name.Namespace;
            return root.Elements(ns + "entry").Select(entry =>
            {
                string title = Clean(entry.Element(ns + "title")?.Value, 200);
                string updated = entry.Element(ns + "updated")?.Value ?? entry.Element(ns + "published")?.Value ?? string.Empty;
                string link = entry.Elements(ns + "link")
                    .OrderBy(item => string.Equals((string?)item.Attribute("rel"), "alternate", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .Select(item => (string?)item.Attribute("href"))
                    .FirstOrDefault(href => !string.IsNullOrWhiteSpace(href)) ?? string.Empty;
                return new DiscoverFeedEntry(
                    title.Length == 0 ? "Untitled" : title,
                    $"{source}  •  {FormatDate(updated)}".TrimEnd(' ', '•'),
                    string.Empty,
                    link.Trim());
            }).ToArray();
        }

        if (root.Name.LocalName == "rss")
        {
            var channel = root.Element("channel") ?? throw new InvalidDataException("The RSS feed has no channel.");
            return channel.Elements("item").Select(item =>
            {
                string title = Clean(item.Element("title")?.Value, 200);
                string date = item.Element("pubDate")?.Value ??
                              item.Element("{http://purl.org/dc/elements/1.1/}date")?.Value ?? string.Empty;
                string link = (item.Element("link")?.Value ?? item.Element("guid")?.Value ?? string.Empty).Trim();
                return new DiscoverFeedEntry(
                    title.Length == 0 ? "Untitled" : title,
                    $"{source}  •  {FormatDate(date)}".TrimEnd(' ', '•'),
                    Clean(item.Element("description")?.Value, 280),
                    link);
            }).ToArray();
        }

        throw new InvalidDataException($"Unsupported feed format: {root.Name.LocalName}.");
    }

    /// <summary>Strips HTML markup, decodes entities and bounds the text length.</summary>
    public static string Clean(string? value, int maxLength = 280)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string text = WebUtility.HtmlDecode(value);
        text = HtmlTagPattern.Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = WhitespacePattern.Replace(text, " ").Trim();
        if (text.Length <= maxLength) return text;
        return text[..(maxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>Formats ISO/RFC dates in local time; unknown values are kept as-is.</summary>
    public static string FormatDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
        return value.Trim();
    }
}
