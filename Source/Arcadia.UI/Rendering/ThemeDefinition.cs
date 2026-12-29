using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Arcadia.UI.Rendering;

/// <summary>Version 1 theme data. Coordinates are fractions of the available viewport.</summary>
public sealed class ThemeDefinition
{
    public int SchemaVersion { get; set; } = 1;
    public string Name { get; set; } = "Arcadia Dark";
    public string? BasedOn { get; set; }
    public string WheelLayout { get; set; } = "Vertical";
    public ThemeWheelSettings Wheel { get; set; } = new();
    public ThemeArtworkPlacement Artwork { get; set; } = new();
    public string BackgroundColor { get; set; } = "#101014";
    public string AccentColor { get; set; } = "#00D9FF";
    public string TextColor { get; set; } = "#FFFFFF";
    public string MutedTextColor { get; set; } = "#CCCCCC";
    public string FontFamily { get; set; } = "Segoe UI";
    public double AnimationSpeed { get; set; } = 1.0;
    public string DisplayOrientation { get; set; } = "Landscape";
    public string? BackgroundMedia { get; set; }
    public string? BackgroundImage { get; set; }
    public double BackgroundOpacity { get; set; } = 0.4;
    public double OverlayOpacity { get; set; } = 0.65;
    public string Transition { get; set; } = "Fade";
    public double TransitionDurationMs { get; set; } = 250;
    public List<ThemeLayer> Layers { get; set; } = new();
    public Dictionary<string, ThemePlatformOverride> Platforms { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ThemeGameOverride> Games { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ThemeWheelSettings
{
    public string? Orientation { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public double? Spacing { get; set; }
    public double? Scale { get; set; }
    public double? Opacity { get; set; }
}

public sealed class ThemeArtworkPlacement
{
    public double X { get; set; } = 0.5;
    public double Y { get; set; } = 0.5;
    public double Width { get; set; } = 0.42;
    public double Height { get; set; } = 0.18;
    public double Opacity { get; set; } = 0.4;
}

public sealed class ThemeLayer
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "Image";
    public string? Source { get; set; }
    public string Color { get; set; } = "#00000000";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 1.0;
    public double Height { get; set; } = 1.0;
    public int ZIndex { get; set; }
    public double Opacity { get; set; } = 1.0;
    public bool Visible { get; set; } = true;
}

public class ThemeOverride
{
    public string? WheelLayout { get; set; }
    public ThemeWheelSettings? Wheel { get; set; }
    public ThemeArtworkPlacement? Artwork { get; set; }
    public string? BackgroundColor { get; set; }
    public string? AccentColor { get; set; }
    public string? TextColor { get; set; }
    public string? MutedTextColor { get; set; }
    public string? FontFamily { get; set; }
    public double? AnimationSpeed { get; set; }
    public string? BackgroundMedia { get; set; }
    public string? BackgroundImage { get; set; }
    public double? BackgroundOpacity { get; set; }
    public double? OverlayOpacity { get; set; }
    public string? Transition { get; set; }
    public double? TransitionDurationMs { get; set; }
    public List<ThemeLayer>? Layers { get; set; }
}

public sealed class ThemePlatformOverride : ThemeOverride
{
}

public sealed class ThemeGameOverride : ThemeOverride
{
    public string? Title { get; set; }
}

public static class ThemeDefinitionValidator
{
    private static readonly HashSet<string> WheelLayouts = new(StringComparer.OrdinalIgnoreCase)
        { "Vertical", "Horizontal", "Curved", "Angled" };
    private static readonly HashSet<string> Transitions = new(StringComparer.OrdinalIgnoreCase)
        { "Fade", "Slide", "Cut", "None" };
    private static readonly HashSet<string> LayerTypes = new(StringComparer.OrdinalIgnoreCase)
        { "Image", "Solid", "Gradient", "Video" };

    public static IReadOnlyList<string> Validate(ThemeDefinition? theme)
    {
        var errors = new List<string>();
        if (theme == null) return new[] { "Theme document is empty." };
        if (theme.SchemaVersion != 1) errors.Add($"Unsupported theme schema version: {theme.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(theme.Name)) errors.Add("Theme name is required.");
        if (!string.IsNullOrWhiteSpace(theme.BasedOn) && !SafeThemeReference(theme.BasedOn))
            errors.Add("Theme inheritance must use a local JSON file name without parent-folder traversal.");
        if (!WheelLayouts.Contains(theme.WheelLayout ?? string.Empty))
            errors.Add("Wheel layout must be Vertical, Horizontal, Curved or Angled.");
        if (theme.Wheel == null) errors.Add("Wheel settings must be a valid object.");
        else ValidateWheel(theme.Wheel, "Wheel", errors);
        if (!ValidColor(theme.BackgroundColor)) errors.Add("Background color must be a #RRGGBB or #AARRGGBB value.");
        if (!ValidColor(theme.AccentColor)) errors.Add("Accent color must be a #RRGGBB or #AARRGGBB value.");
        if (!ValidColor(theme.TextColor)) errors.Add("Text color must be a #RRGGBB or #AARRGGBB value.");
        if (!ValidColor(theme.MutedTextColor)) errors.Add("Muted text color must be a #RRGGBB or #AARRGGBB value.");
        if (string.IsNullOrWhiteSpace(theme.FontFamily)) errors.Add("Font family is required.");
        if (!double.IsFinite(theme.AnimationSpeed) || theme.AnimationSpeed is < 0.1 or > 3.0)
            errors.Add("Animation speed must be between 0.1 and 3.0.");
        if (theme.DisplayOrientation is not ("Landscape" or "Portrait"))
            errors.Add("Display orientation must be Landscape or Portrait.");
        if (theme.Artwork == null || !Unit(theme.Artwork.X) || !Unit(theme.Artwork.Y) ||
            !PositiveUnit(theme.Artwork.Width) || !PositiveUnit(theme.Artwork.Height))
            errors.Add("Artwork position and dimensions must use normalized values between 0 and 1.");
        if (theme.Artwork != null && !Unit(theme.Artwork.Opacity))
            errors.Add("Artwork opacity must be between 0 and 1.");
        if (!Unit(theme.BackgroundOpacity)) errors.Add("Background opacity must be between 0 and 1.");
        if (!Unit(theme.OverlayOpacity)) errors.Add("Overlay opacity must be between 0 and 1.");
        if (!Transitions.Contains(theme.Transition ?? string.Empty))
            errors.Add("Transition must be Fade, Slide, Cut or None.");
        if (!double.IsFinite(theme.TransitionDurationMs) || theme.TransitionDurationMs is < 0 or > 5000)
            errors.Add("Transition duration must be between 0 and 5000 milliseconds.");
        if (theme.Platforms == null) errors.Add("Platform overrides must be a valid object.");
        else foreach (var pair in theme.Platforms) ValidateOverride(pair.Value, $"Platform '{pair.Key}'", errors);
        if (theme.Games == null) errors.Add("Game overrides must be a valid object.");
        else foreach (var pair in theme.Games) ValidateOverride(pair.Value, $"Game '{pair.Key}'", errors);
        if (theme.Layers == null) errors.Add("Theme layers must be a valid list.");
        else foreach (var layer in theme.Layers) ValidateLayer(layer, "Theme layer", errors);
        return errors;
    }

    private static void ValidateOverride(ThemeOverride? value, string scope, List<string> errors)
    {
        if (value == null) { errors.Add($"{scope} override must be a valid object."); return; }
        if (!string.IsNullOrWhiteSpace(value.WheelLayout) && !WheelLayouts.Contains(value.WheelLayout))
            errors.Add($"{scope} wheel layout must be Vertical, Horizontal, Curved or Angled.");
        if (value.Wheel != null) ValidateWheel(value.Wheel, $"{scope} wheel", errors);
        if (value.Artwork != null && (!Unit(value.Artwork.X) || !Unit(value.Artwork.Y) ||
            !PositiveUnit(value.Artwork.Width) || !PositiveUnit(value.Artwork.Height) || !Unit(value.Artwork.Opacity)))
            errors.Add($"{scope} artwork must use normalized values between 0 and 1.");
        if (value.BackgroundColor != null && !ValidColor(value.BackgroundColor)) errors.Add($"{scope} background color is invalid.");
        if (value.AccentColor != null && !ValidColor(value.AccentColor)) errors.Add($"{scope} accent color is invalid.");
        if (value.TextColor != null && !ValidColor(value.TextColor)) errors.Add($"{scope} text color is invalid.");
        if (value.MutedTextColor != null && !ValidColor(value.MutedTextColor)) errors.Add($"{scope} muted text color is invalid.");
        if (value.FontFamily != null && string.IsNullOrWhiteSpace(value.FontFamily)) errors.Add($"{scope} font family is empty.");
        if (value.AnimationSpeed is double speed && (!double.IsFinite(speed) || speed is < 0.1 or > 3.0))
            errors.Add($"{scope} animation speed must be between 0.1 and 3.0.");
        if (value.BackgroundOpacity is double background && !Unit(background)) errors.Add($"{scope} background opacity must be between 0 and 1.");
        if (value.OverlayOpacity is double overlay && !Unit(overlay)) errors.Add($"{scope} overlay opacity must be between 0 and 1.");
        if (value.Transition != null && !Transitions.Contains(value.Transition)) errors.Add($"{scope} transition is invalid.");
        if (value.TransitionDurationMs is double duration && (!double.IsFinite(duration) || duration is < 0 or > 5000))
            errors.Add($"{scope} transition duration must be between 0 and 5000 milliseconds.");
        if (value.Layers != null) foreach (var layer in value.Layers) ValidateLayer(layer, $"{scope} layer", errors);
    }

    private static void ValidateWheel(ThemeWheelSettings wheel, string scope, List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(wheel.Orientation) && !WheelLayouts.Contains(wheel.Orientation))
            errors.Add($"{scope} orientation must be Vertical, Horizontal, Curved or Angled.");
        if (wheel.X is double x && (!double.IsFinite(x) || x is < -1 or > 1)) errors.Add($"{scope} X offset must be between -1 and 1.");
        if (wheel.Y is double y && (!double.IsFinite(y) || y is < -1 or > 1)) errors.Add($"{scope} Y offset must be between -1 and 1.");
        if (wheel.Spacing is double spacing && (!double.IsFinite(spacing) || spacing is < 0.25 or > 3.0)) errors.Add($"{scope} spacing must be between 0.25 and 3.0.");
        if (wheel.Scale is double scale && (!double.IsFinite(scale) || scale is < 0.25 or > 3.0)) errors.Add($"{scope} scale must be between 0.25 and 3.0.");
        if (wheel.Opacity is double opacity && !Unit(opacity)) errors.Add($"{scope} opacity must be between 0 and 1.");
    }

    private static void ValidateLayer(ThemeLayer? layer, string scope, List<string> errors)
    {
        if (layer == null) { errors.Add($"{scope} must be a valid object."); return; }
        if (!LayerTypes.Contains(layer.Type ?? string.Empty)) errors.Add($"{scope} type must be Image, Solid, Gradient or Video.");
        if (!Unit(layer.X) || !Unit(layer.Y) || !PositiveUnit(layer.Width) || !PositiveUnit(layer.Height) || !Unit(layer.Opacity))
            errors.Add($"{scope} position and dimensions must use normalized values between 0 and 1.");
        if (!ValidColor(layer.Color)) errors.Add($"{scope} color is invalid.");
        if ((string.Equals(layer.Type, "Image", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(layer.Type, "Video", StringComparison.OrdinalIgnoreCase)) && string.IsNullOrWhiteSpace(layer.Source))
            errors.Add($"{scope} needs a source file.");
    }

    private static bool Unit(double value) => double.IsFinite(value) && value is >= 0 and <= 1;
    private static bool PositiveUnit(double value) => double.IsFinite(value) && value is > 0 and <= 1;
    private static bool ValidColor(string? value) => value != null &&
        ((value.Length == 7 || value.Length == 9) && value[0] == '#' &&
         uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out _));
    private static bool SafeThemeReference(string value) =>
        !Path.IsPathRooted(value) && !value.Split('/', '\\').Any(segment => segment is ".." or ".");
}

public sealed record ThemeOperationResult(bool Succeeded, string? Error = null, string? BackupPath = null, ThemeDefinition? Theme = null);

/// <summary>Reads and atomically writes versioned JSON theme files without deleting the prior document.</summary>
public sealed class ThemeDefinitionStore
{
    public ThemeOperationResult Load(string path)
    {
        if (!IsThemePath(path, allowBackup: true))
            return new ThemeOperationResult(false, "Themes must be JSON files.");
        try
        {
            var theme = JsonConvert.DeserializeObject<ThemeDefinition>(File.ReadAllText(path));
            var errors = ThemeDefinitionValidator.Validate(theme);
            return errors.Count == 0
                ? new ThemeOperationResult(true, Theme: theme)
                : new ThemeOperationResult(false, string.Join(" ", errors));
        }
        catch (Exception ex)
        {
            return new ThemeOperationResult(false, $"Theme could not be read: {ex.Message}");
        }
    }

    public ThemeOperationResult Save(string path, ThemeDefinition theme)
    {
        if (!IsThemePath(path, allowBackup: false))
            return new ThemeOperationResult(false, "Themes must be saved as .json files.");
        var errors = ThemeDefinitionValidator.Validate(theme);
        if (errors.Count > 0) return new ThemeOperationResult(false, string.Join(" ", errors));

        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        string temporaryPath = fullPath + ".tmp." + Guid.NewGuid().ToString("N");
        string? backupPath = null;
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(JsonConvert.SerializeObject(theme, Formatting.Indented));
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(fullPath))
            {
                backupPath = fullPath + ".bak." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
                File.Copy(fullPath, backupPath, overwrite: false);
            }
            File.Move(temporaryPath, fullPath, overwrite: true);
            return new ThemeOperationResult(true, BackupPath: backupPath, Theme: theme);
        }
        catch (Exception ex)
        {
            return new ThemeOperationResult(false, $"Theme could not be saved: {ex.Message}", backupPath);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static bool IsThemePath(string path, bool allowBackup)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string name = Path.GetFileName(path);
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return true;
        return allowBackup && name.Contains(".json.bak.", StringComparison.OrdinalIgnoreCase);
    }
}
