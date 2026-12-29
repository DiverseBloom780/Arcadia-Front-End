using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Arcadia.Core;
using Arcadia.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Arcadia.UI.Rendering;

public sealed class ThemeLoadResult
{
    public bool Succeeded { get; init; }
    public ThemeDefinition? Theme { get; init; }
    public string? Error { get; init; }
    public string? SourcePath { get; init; }
}

/// <summary>
/// Loads JSON themes with safe inheritance, validates them before use and resolves
/// platform/game overrides. It never executes theme content.
/// </summary>
public sealed class ThemeRuntimeService
{
    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp",
        ".mp4", ".wmv", ".avi", ".mkv", ".webm"
    };

    public ThemeLoadResult Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new ThemeLoadResult { Error = "No theme file was selected." };
        try
        {
            return LoadInternal(Path.GetFullPath(path), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            return new ThemeLoadResult { Error = $"Theme could not be loaded: {ex.Message}" };
        }
    }

    public ThemeDefinition LoadOrDefault(string? path, out string? error)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            error = null;
            return CreateDefault();
        }
        var result = Load(path);
        if (result.Succeeded && result.Theme != null)
        {
            error = null;
            return result.Theme;
        }
        error = result.Error;
        return CreateDefault();
    }

    public static ThemeDefinition CreateDefault() => new();

    public ThemeDefinition Resolve(ThemeDefinition? theme, Game? game)
    {
        var resolved = Clone(theme ?? CreateDefault());
        if (game == null) return resolved;

        if (!string.IsNullOrWhiteSpace(game.Platform) &&
            resolved.Platforms.TryGetValue(game.Platform, out var platform))
            ApplyOverride(resolved, platform);

        if (!string.IsNullOrWhiteSpace(game.Id) && resolved.Games.TryGetValue(game.Id, out var byId))
            ApplyOverride(resolved, byId);
        else
        {
            var byTitle = resolved.Games
                .FirstOrDefault(pair => string.Equals(
                    string.IsNullOrWhiteSpace(pair.Value.Title) ? pair.Key : pair.Value.Title,
                    game.Title, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(byTitle.Key)) ApplyOverride(resolved, byTitle.Value);
        }
        return resolved;
    }

    public static Arcadia.Core.WheelRenderer.LayoutOptions ToWheelOptions(ThemeDefinition? theme)
    {
        var wheel = theme?.Wheel;
        return new Arcadia.Core.WheelRenderer.LayoutOptions
        {
            Spacing = Clamp(wheel?.Spacing ?? 1.0, 0.25, 3.0, 1.0),
            Scale = Clamp(wheel?.Scale ?? 1.0, 0.25, 3.0, 1.0),
            OffsetX = Clamp(wheel?.X ?? 0.0, -1.0, 1.0, 0.0),
            OffsetY = Clamp(wheel?.Y ?? 0.0, -1.0, 1.0, 0.0),
            Opacity = Clamp(wheel?.Opacity ?? 1.0, 0.0, 1.0, 1.0)
        };
    }

    public static string? ResolveAssetPath(string? source, string? themeDirectory)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        try
        {
            string full = Path.IsPathRooted(source)
                ? Path.GetFullPath(source)
                : Path.GetFullPath(Path.Combine(themeDirectory ?? string.Empty, source));
            if (!File.Exists(full)) return null;
            if (!MediaExtensions.Contains(Path.GetExtension(full))) return null;
            return full;
        }
        catch { return null; }
    }

    public static Color ParseColor(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        try
        {
            return ColorConverter.ConvertFromString(value) is Color color ? color : fallback;
        }
        catch { return fallback; }
    }

    private ThemeLoadResult LoadInternal(string fullPath, HashSet<string> chain)
    {
        if (!Path.GetFileName(fullPath).EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return new ThemeLoadResult { Error = "Themes must be JSON files.", SourcePath = fullPath };
        if (!chain.Add(fullPath))
            return new ThemeLoadResult { Error = "Theme inheritance contains a cycle.", SourcePath = fullPath };
        try
        {
            if (!File.Exists(fullPath))
                return new ThemeLoadResult { Error = "The theme file does not exist.", SourcePath = fullPath };

            string json = File.ReadAllText(fullPath);
            JObject current;
            try { current = JObject.Parse(json); }
            catch (JsonException ex)
            {
                return new ThemeLoadResult { Error = $"Theme JSON is invalid: {ex.Message}", SourcePath = fullPath };
            }

            string? basedOn = current.Value<string>("BasedOn");
            if (!string.IsNullOrWhiteSpace(basedOn))
            {
                string? basePath = ResolveBasePath(fullPath, basedOn, out string? baseError);
                if (basePath == null)
                    return new ThemeLoadResult { Error = baseError, SourcePath = fullPath };
                var baseResult = LoadInternal(basePath, chain);
                if (!baseResult.Succeeded || baseResult.Theme == null)
                    return new ThemeLoadResult
                    {
                        Error = $"Base theme '{basedOn}' could not be loaded: {baseResult.Error}",
                        SourcePath = fullPath
                    };
                var baseObject = JObject.FromObject(baseResult.Theme);
                var derivedObject = (JObject)current.DeepClone();
                var defaults = JObject.FromObject(CreateDefault());
                // A serialized version-1 theme contains every default value. Treat an
                // unchanged default as inherited so a derived theme can override only
                // the fields its author intended to change.
                foreach (var property in derivedObject.Properties().ToList())
                    if (!string.Equals(property.Name, "BasedOn", StringComparison.Ordinal) &&
                        defaults.TryGetValue(property.Name, out var defaultValue) &&
                        JToken.DeepEquals(property.Value, defaultValue))
                        property.Remove();
                baseObject.Merge(derivedObject, new JsonMergeSettings
                {
                    MergeArrayHandling = MergeArrayHandling.Replace,
                    MergeNullValueHandling = MergeNullValueHandling.Ignore
                });
                current = baseObject;
            }

            var theme = current.ToObject<ThemeDefinition>();
            var errors = ThemeDefinitionValidator.Validate(theme);
            if (errors.Count > 0)
                return new ThemeLoadResult { Error = string.Join(" ", errors), SourcePath = fullPath };
            return new ThemeLoadResult { Succeeded = true, Theme = theme, SourcePath = fullPath };
        }
        catch (Exception ex)
        {
            return new ThemeLoadResult { Error = $"Theme could not be loaded: {ex.Message}", SourcePath = fullPath };
        }
        finally { chain.Remove(fullPath); }
    }

    private static string? ResolveBasePath(string themePath, string basedOn, out string? error)
    {
        error = null;
        if (Path.IsPathRooted(basedOn) || basedOn.Split('/', '\\').Any(segment => segment is ".." or "."))
        {
            error = "Theme inheritance must use a local JSON file name without parent-folder traversal.";
            return null;
        }
        string directory = Path.GetDirectoryName(themePath) ?? string.Empty;
        string candidate = basedOn.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? basedOn : basedOn + ".json";
        string full = Path.GetFullPath(Path.Combine(directory, candidate));
        string prefix = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            error = "Theme inheritance escaped the theme folder.";
            return null;
        }
        if (!File.Exists(full))
        {
            error = $"Base theme file '{candidate}' was not found.";
            return null;
        }
        return full;
    }

    private static void ApplyOverride(ThemeDefinition target, ThemeOverride source)
    {
        if (!string.IsNullOrWhiteSpace(source.WheelLayout)) target.WheelLayout = source.WheelLayout;
        if (source.Wheel != null)
        {
            target.Wheel ??= new ThemeWheelSettings();
            target.Wheel.Orientation = source.Wheel.Orientation ?? target.Wheel.Orientation;
            target.Wheel.X = source.Wheel.X ?? target.Wheel.X;
            target.Wheel.Y = source.Wheel.Y ?? target.Wheel.Y;
            target.Wheel.Spacing = source.Wheel.Spacing ?? target.Wheel.Spacing;
            target.Wheel.Scale = source.Wheel.Scale ?? target.Wheel.Scale;
            target.Wheel.Opacity = source.Wheel.Opacity ?? target.Wheel.Opacity;
        }
        if (source.Artwork != null)
            target.Artwork = new ThemeArtworkPlacement
            {
                X = source.Artwork.X,
                Y = source.Artwork.Y,
                Width = source.Artwork.Width,
                Height = source.Artwork.Height,
                Opacity = source.Artwork.Opacity
            };
        target.BackgroundColor = source.BackgroundColor ?? target.BackgroundColor;
        target.AccentColor = source.AccentColor ?? target.AccentColor;
        target.TextColor = source.TextColor ?? target.TextColor;
        target.MutedTextColor = source.MutedTextColor ?? target.MutedTextColor;
        target.FontFamily = source.FontFamily ?? target.FontFamily;
        target.AnimationSpeed = source.AnimationSpeed ?? target.AnimationSpeed;
        target.BackgroundMedia = source.BackgroundMedia ?? target.BackgroundMedia;
        target.BackgroundImage = source.BackgroundImage ?? target.BackgroundImage;
        target.BackgroundOpacity = source.BackgroundOpacity ?? target.BackgroundOpacity;
        target.OverlayOpacity = source.OverlayOpacity ?? target.OverlayOpacity;
        target.Transition = source.Transition ?? target.Transition;
        target.TransitionDurationMs = source.TransitionDurationMs ?? target.TransitionDurationMs;
        if (source.Layers is { Count: > 0 })
            target.Layers = source.Layers.Select(CloneLayer).ToList();
    }

    private static ThemeLayer CloneLayer(ThemeLayer layer) => new()
    {
        Name = layer.Name,
        Type = layer.Type,
        Source = layer.Source,
        Color = layer.Color,
        X = layer.X,
        Y = layer.Y,
        Width = layer.Width,
        Height = layer.Height,
        ZIndex = layer.ZIndex,
        Opacity = layer.Opacity,
        Visible = layer.Visible
    };

    private static ThemeDefinition Clone(ThemeDefinition theme) =>
        JsonConvert.DeserializeObject<ThemeDefinition>(JsonConvert.SerializeObject(theme)) ?? CreateDefault();

    private static double Clamp(double value, double minimum, double maximum, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : fallback;
}
