using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arcadia.UI.Tabs;

/// <summary>One store feed item shown in the Discover tab.</summary>
public sealed record DiscoverStoreItem(string Title, string Subtitle, string Description, string Url);

/// <summary>
/// Tolerant parsers for the public Epic Games Store and GOG catalog responses.
/// No credentials are used and no store account is required.
/// </summary>
public static class DiscoverStoreParser
{
    private static readonly Regex DemoTitlePattern = new(@"\b(demo|playtest|benchmark)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Lists games that are free on the Epic Games Store now and games announced as free soon.
    /// Handles missing fields, "Mystery Game" placeholders and broken product slugs.
    /// </summary>
    public static List<DiscoverStoreItem> ParseEpicFreeGames(string json, DateTimeOffset now)
    {
        var result = new List<DiscoverStoreItem>();
        using var document = JsonDocument.Parse(json);
        if (!TryGetPath(document.RootElement, out var elements, "data", "Catalog", "searchStore", "elements") ||
            elements.ValueKind != JsonValueKind.Array)
            return result;

        var current = new List<DiscoverStoreItem>();
        var upcoming = new List<(DateTimeOffset? Start, DiscoverStoreItem Item)>();

        foreach (var item in elements.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            string title = GetString(item, "title").Trim();
            if (title.Length == 0) continue;
            if (!item.TryGetProperty("promotions", out var promotions) || promotions.ValueKind != JsonValueKind.Object) continue;

            string description = GetString(item, "description").Trim();
            if (string.Equals(description, title, StringComparison.OrdinalIgnoreCase)) description = string.Empty;
            string originalPrice = ReadEpicOriginalPrice(item);
            string url = ResolveEpicUrl(item, title);

            var activeWindows = ReadEpicWindows(promotions, "promotionalOffers");
            var active = activeWindows.FirstOrDefault(window =>
                (window.Start == null || window.Start <= now) && (window.End == null || window.End >= now));
            if (active != default)
            {
                string subtitle = "FREE NOW";
                if (active.End is { } end) subtitle += $" · ends {FormatDate(end)}";
                if (originalPrice.Length > 0) subtitle += $" · normally {originalPrice}";
                current.Add(new DiscoverStoreItem(title, subtitle, description, url));
                continue;
            }

            var nextWindows = ReadEpicWindows(promotions, "upcomingPromotionalOffers");
            var next = nextWindows.FirstOrDefault(window => window.End == null || window.End >= now);
            if (next != default)
            {
                string subtitle = "FREE SOON";
                if (next.Start is { } start && next.End is { } nextEnd)
                    subtitle += $" · {FormatDate(start)} – {FormatDate(nextEnd)}";
                else if (next.Start is { } onlyStart)
                    subtitle += $" · starts {FormatDate(onlyStart)}";
                if (originalPrice.Length > 0) subtitle += $" · normally {originalPrice}";
                upcoming.Add((next.Start, new DiscoverStoreItem(title, subtitle, description, url)));
            }
        }

        result.AddRange(current);
        result.AddRange(upcoming.OrderBy(entry => entry.Start ?? DateTimeOffset.MaxValue).Select(entry => entry.Item));
        return result.Take(12).ToList();
    }

    /// <summary>Lists free and 100%-off GOG games. Demos and playtests are excluded.</summary>
    public static List<DiscoverStoreItem> ParseGogFreeGames(string json, int limit = 25)
    {
        var result = new List<DiscoverStoreItem>();
        if (!TryReadGogProducts(json, out var products)) return result;

        foreach (var product in products.EnumerateArray())
        {
            if (product.ValueKind != JsonValueKind.Object) continue;
            string title = GetString(product, "title").Trim();
            if (title.Length == 0 || DemoTitlePattern.IsMatch(title)) continue;
            if (!product.TryGetProperty("price", out var price) || price.ValueKind != JsonValueKind.Object) continue;

            string discount = GetString(price, "discount");
            string finalPrice = GetString(price, "final");
            string basePrice = GetString(price, "base");
            string finalAmount = GetMoneyAmount(price, "finalMoney");
            string baseAmount = GetMoneyAmount(price, "baseMoney");

            bool freeByAmount = finalAmount is "0" or "0.00" || ParseAmount(finalAmount) == 0 && finalAmount.Length > 0;
            bool isFree = string.Equals(discount, "-100%", StringComparison.OrdinalIgnoreCase) ||
                          freeByAmount ||
                          string.Equals(finalPrice, "$0.00", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(finalPrice, "Free", StringComparison.OrdinalIgnoreCase);
            if (!isFree) continue;

            bool wasPaid = string.Equals(discount, "-100%", StringComparison.OrdinalIgnoreCase) || ParseAmount(baseAmount) > 0;
            string subtitle = wasPaid && basePrice.Length > 0 &&
                              !string.Equals(basePrice, "$0.00", StringComparison.OrdinalIgnoreCase) &&
                              !string.Equals(basePrice, "Free", StringComparison.OrdinalIgnoreCase)
                ? $"FREE TO KEEP · was {basePrice}"
                : "FREE · permanently free";

            result.Add(new DiscoverStoreItem(title, subtitle, BuildGogDescription(product), ResolveGogUrl(product)));
            if (result.Count >= limit) break;
        }
        return result;
    }

    /// <summary>Lists discounted GOG games, largest discount first as returned by the catalog.</summary>
    public static List<DiscoverStoreItem> ParseGogSales(string json, int limit = 20)
    {
        var result = new List<DiscoverStoreItem>();
        if (!TryReadGogProducts(json, out var products)) return result;

        foreach (var product in products.EnumerateArray())
        {
            if (product.ValueKind != JsonValueKind.Object) continue;
            string title = GetString(product, "title").Trim();
            if (title.Length == 0) continue;
            if (!product.TryGetProperty("price", out var price) || price.ValueKind != JsonValueKind.Object) continue;

            string discount = GetString(price, "discount");
            if (!discount.StartsWith('-') || discount == "-100%") continue;

            string finalPrice = GetString(price, "final");
            string basePrice = GetString(price, "base");
            string subtitle = $"{discount} · {finalPrice}" + (basePrice.Length > 0 ? $" (was {basePrice})" : string.Empty);
            result.Add(new DiscoverStoreItem(title, subtitle, BuildGogDescription(product), ResolveGogUrl(product)));
            if (result.Count >= limit) break;
        }
        return result;
    }

    private static bool TryReadGogProducts(string json, out JsonElement products)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("products", out var array) &&
            array.ValueKind == JsonValueKind.Array)
        {
            // Clone so the element stays valid after the document is disposed.
            products = array.Clone();
            return true;
        }
        products = default;
        return false;
    }

    private static bool TryGetPath(JsonElement root, out JsonElement result, params string[] path)
    {
        result = root;
        foreach (string segment in path)
        {
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty(segment, out result))
            {
                result = default;
                return false;
            }
        }
        return true;
    }

    private static List<(DateTimeOffset? Start, DateTimeOffset? End)> ReadEpicWindows(JsonElement promotions, string property)
    {
        var windows = new List<(DateTimeOffset?, DateTimeOffset?)>();
        if (!promotions.TryGetProperty(property, out var groups) || groups.ValueKind != JsonValueKind.Array) return windows;
        foreach (var group in groups.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object ||
                !group.TryGetProperty("promotionalOffers", out var offers) ||
                offers.ValueKind != JsonValueKind.Array) continue;
            foreach (var offer in offers.EnumerateArray())
            {
                if (offer.ValueKind != JsonValueKind.Object) continue;
                windows.Add((ParseDate(GetString(offer, "startDate")), ParseDate(GetString(offer, "endDate"))));
            }
        }
        return windows;
    }

    private static string ResolveEpicUrl(JsonElement item, string title)
    {
        string slug = GetString(item, "productSlug").Trim();
        if (!IsUsableSlug(slug))
        {
            slug = FirstMappingSlug(item, "catalogNs");
            if (!IsUsableSlug(slug)) slug = FirstMappingSlug(item, "offerMappings");
        }
        if (title.Contains("Mystery Game", StringComparison.OrdinalIgnoreCase) || !IsUsableSlug(slug))
            return "https://store.epicgames.com/en-US/free-games";
        return "https://store.epicgames.com/en-US/p/" + slug;
    }

    private static string FirstMappingSlug(JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out var node) || node.ValueKind != JsonValueKind.Object) return string.Empty;
        if (!node.TryGetProperty("mappings", out var mappings) || mappings.ValueKind != JsonValueKind.Array) return string.Empty;
        foreach (var mapping in mappings.EnumerateArray())
        {
            string slug = GetString(mapping, "pageSlug").Trim();
            if (IsUsableSlug(slug)) return slug;
        }
        return string.Empty;
    }

    private static bool IsUsableSlug(string slug) =>
        !string.IsNullOrWhiteSpace(slug) &&
        !slug.Equals("[]", StringComparison.Ordinal) &&
        !slug.Equals("null", StringComparison.OrdinalIgnoreCase) &&
        !slug.Contains(' ');

    private static string ReadEpicOriginalPrice(JsonElement item)
    {
        if (!item.TryGetProperty("price", out var price) || price.ValueKind != JsonValueKind.Object) return string.Empty;
        if (!price.TryGetProperty("totalPrice", out var total) || total.ValueKind != JsonValueKind.Object) return string.Empty;
        if (!TryGetNumber(total, "originalPrice", out double originalCents) || originalCents <= 0) return string.Empty;
        if (total.TryGetProperty("fmtPrice", out var formatted) && formatted.ValueKind == JsonValueKind.Object)
        {
            string text = GetString(formatted, "originalPrice");
            if (!string.IsNullOrWhiteSpace(text) && text != "0") return text;
        }
        string currency = GetString(total, "currencyCode");
        string amount = (originalCents / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
        return currency.Length > 0 ? $"{amount} {currency}" : amount;
    }

    private static string BuildGogDescription(JsonElement product)
    {
        var genres = new List<string>();
        if (product.TryGetProperty("genres", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var genre in array.EnumerateArray())
            {
                string name = GetString(genre, "name").Trim();
                if (name.Length > 0 && !genres.Contains(name, StringComparer.OrdinalIgnoreCase)) genres.Add(name);
                if (genres.Count >= 3) break;
            }
        }
        string genreText = string.Join(", ", genres);
        return genreText.Length > 0 ? $"{genreText} · DRM-free on GOG" : "DRM-free on GOG";
    }

    private static string ResolveGogUrl(JsonElement product)
    {
        string storeLink = GetString(product, "storeLink").Trim();
        if (storeLink.Length > 0) return storeLink;
        string slug = GetString(product, "slug").Trim();
        return slug.Length > 0 ? "https://www.gog.com/en/game/" + slug : "https://www.gog.com/";
    }

    private static string GetMoneyAmount(JsonElement price, string property)
    {
        if (!price.TryGetProperty(property, out var money) || money.ValueKind != JsonValueKind.Object) return string.Empty;
        return GetString(money, "amount").Trim();
    }

    private static double ParseAmount(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;

    private static string GetString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return string.Empty;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty
        };
    }

    private static bool TryGetNumber(JsonElement element, string name, out double result)
    {
        result = 0;
        if (!element.TryGetProperty(name, out var value)) return false;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out result)) return true;
        if (value.ValueKind == JsonValueKind.String &&
            double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result)) return true;
        return false;
    }

    private static DateTimeOffset? ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
}
