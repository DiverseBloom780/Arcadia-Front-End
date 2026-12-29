using System.Collections.Generic;
using System.IO;
using Arcadia.Core;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.UI.Rendering;

namespace Arcadia.Tests;

public sealed class GraphicsInfrastructureTests
{
    [Fact]
    public void GraphicsPolicyUsesMeasuredMemoryAndHonorsManualOverride()
    {
        Assert.Equal(512L * 1024 * 1024, GraphicsPolicy.SelectTextureBudgetBytes(16L * 1024 * 1024 * 1024, 256, adaptive: true));
        Assert.Equal(64L * 1024 * 1024, GraphicsPolicy.SelectTextureBudgetBytes(256L * 1024 * 1024, 256, adaptive: true));
        Assert.Equal(128L * 1024 * 1024, GraphicsPolicy.SelectTextureBudgetBytes(8L * 1024 * 1024 * 1024, 128, adaptive: false));
        Assert.Equal(256L * 1024 * 1024, GraphicsPolicy.SelectTextureBudgetBytes(0, 1024, adaptive: true));
    }

    [Fact]
    public void RenderingQualityMapsToBoundedDecodeSizes()
    {
        Assert.Equal(512, GraphicsPolicy.SelectDecodeMaximumDimension(RenderingQuality.Low));
        Assert.Equal(1024, GraphicsPolicy.SelectDecodeMaximumDimension(RenderingQuality.Balanced));
        Assert.Equal(2048, GraphicsPolicy.SelectDecodeMaximumDimension(RenderingQuality.High));
    }

    [Fact]
    public void TextureResourceBudgetEvictsLeastRecentlyUsedAndDisposesResources()
    {
        using var cache = new ResourceCacheBudget<string, TestResource>(capacityBytes: 10, StringComparer.OrdinalIgnoreCase);
        var first = new TestResource();
        var second = new TestResource();
        var third = new TestResource();
        Assert.True(cache.TryAdd("first", first, 4));
        Assert.True(cache.TryAdd("second", second, 4));
        Assert.True(cache.TryGet("first", out _));
        Assert.True(cache.TryAdd("third", third, 4));

        Assert.True(second.Disposed);
        Assert.False(first.Disposed);
        Assert.Equal(8, cache.UsedBytes);
        Assert.Equal(2, cache.Count);

        var tooLarge = new TestResource();
        Assert.False(cache.TryAdd("oversized", tooLarge, 11));
        Assert.False(tooLarge.Disposed);
        cache.Clear();
        Assert.True(first.Disposed);
        Assert.True(third.Disposed);
        Assert.Equal(0, cache.UsedBytes);
    }

    [Fact]
    public void VersionedThemeDefaultsValidateAndInvalidThemeIsExplained()
    {
        Assert.Empty(ThemeDefinitionValidator.Validate(new ThemeDefinition()));

        var invalid = new ThemeDefinition
        {
            SchemaVersion = 7,
            WheelLayout = "Unknown",
            AccentColor = "cyan",
            AnimationSpeed = double.NaN,
            DisplayOrientation = "PortraitUpsideDown",
            Artwork = new ThemeArtworkPlacement { X = 2, Width = 0 }
        };

        var errors = ThemeDefinitionValidator.Validate(invalid);
        Assert.Contains(errors, message => message.Contains("schema", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("Wheel layout", StringComparison.Ordinal));
        Assert.Contains(errors, message => message.Contains("color", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("Animation speed", StringComparison.Ordinal));
        Assert.Contains(errors, message => message.Contains("orientation", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("normalized", StringComparison.Ordinal));
    }

    [Fact]
    public void ThemeStorePreservesPreviousVersionAndRejectsUnsupportedSchemas()
    {
        using var temp = new TestDirectory();
        var store = new ThemeDefinitionStore();
        var path = Path.Combine(temp.Path, "theme.json");
        var first = store.Save(path, new ThemeDefinition { Name = "Owner theme" });
        Assert.True(first.Succeeded);
        var second = store.Save(path, new ThemeDefinition { Name = "Updated owner theme" });
        Assert.True(second.Succeeded);
        Assert.NotNull(second.BackupPath);
        Assert.Equal("Owner theme", store.Load(second.BackupPath!).Theme!.Name);
        Assert.Equal("Updated owner theme", store.Load(path).Theme!.Name);

        var invalid = store.Save(path, new ThemeDefinition { SchemaVersion = 2 });
        Assert.False(invalid.Succeeded);
        Assert.Equal("Updated owner theme", store.Load(path).Theme!.Name);
    }

    [Fact]
    public void LegacySettingsDefaultExperimentalRendererOffAndNormalizeGraphicsOptions()
    {
        using var temp = new TestDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(settingsPath, "{\"UI\":{\"WheelOrientation\":\"Vertical\"}}");
        var manager = new SettingsManager(settingsPath);

        Assert.False(manager.Settings.UI.UseExperimentalDirect3D11);
        Assert.Equal("Balanced", manager.Settings.UI.RenderingQuality);
        Assert.Equal(256, manager.Settings.UI.TextureCacheBudgetMb);
        Assert.Equal(60, manager.Settings.UI.TargetFrameRate);

        manager.Settings.UI.RenderingQuality = "untrusted-value";
        manager.Settings.UI.TextureCacheBudgetMb = 1;
        manager.Settings.UI.TargetFrameRate = 500;
        manager.SaveSettings();
        var reloaded = new SettingsManager(settingsPath);
        Assert.Equal("Balanced", reloaded.Settings.UI.RenderingQuality);
        Assert.Equal(64, reloaded.Settings.UI.TextureCacheBudgetMb);
        Assert.Equal(144, reloaded.Settings.UI.TargetFrameRate);
        Assert.False(reloaded.Settings.UI.UseExperimentalDirect3D11);
    }

    [Fact]
    public void ThemeRuntimeInheritsBaseThemeAndResolvesPlatformAndGameOverrides()
    {
        using var temp = new TestDirectory();
        var store = new ThemeDefinitionStore();
        var basePath = Path.Combine(temp.Path, "base.json");
        var derivedPath = Path.Combine(temp.Path, "derived.json");
        var baseTheme = new ThemeDefinition
        {
            Name = "Owner base",
            BackgroundColor = "#112233",
            WheelLayout = "Curved",
            Platforms = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PS2"] = new ThemePlatformOverride { AccentColor = "#AA0000" }
            },
            Games = new(StringComparer.OrdinalIgnoreCase)
            {
                ["halo"] = new ThemeGameOverride { FontFamily = "Consolas" }
            }
        };
        Assert.True(store.Save(basePath, baseTheme).Succeeded);
        Assert.True(store.Save(derivedPath, new ThemeDefinition
        {
            Name = "Owner derived", BasedOn = "base.json", AccentColor = "#00FF00"
        }).Succeeded);

        var runtime = new ThemeRuntimeService();
        var loaded = runtime.Load(derivedPath);

        Assert.True(loaded.Succeeded, loaded.Error);
        Assert.Equal("#112233", loaded.Theme!.BackgroundColor);
        Assert.Equal("#00FF00", loaded.Theme.AccentColor);
        Assert.Equal("Curved", loaded.Theme.WheelLayout);

        var resolved = runtime.Resolve(loaded.Theme, new Game { Id = "halo", Title = "Halo", Platform = "PS2" });
        Assert.Equal("#AA0000", resolved.AccentColor);
        Assert.Equal("Consolas", resolved.FontFamily);
    }

    [Fact]
    public void ThemeRuntimeFallsBackSafelyAndRejectsCyclesAndNonJsonFiles()
    {
        using var temp = new TestDirectory();
        var runtime = new ThemeRuntimeService();
        var invalidPath = Path.Combine(temp.Path, "invalid.json");
        File.WriteAllText(invalidPath, "{ not valid json");

        var fallback = runtime.LoadOrDefault(invalidPath, out string? error);

        Assert.NotNull(error);
        Assert.Equal("Arcadia Dark", fallback.Name);
        Assert.False(new ThemeDefinitionStore().Load(Path.Combine(temp.Path, "theme.ps1")).Succeeded);

        var basePath = Path.Combine(temp.Path, "base.json");
        var derivedPath = Path.Combine(temp.Path, "derived.json");
        var store = new ThemeDefinitionStore();
        Assert.True(store.Save(basePath, new ThemeDefinition { Name = "Base", BasedOn = "derived.json" }).Succeeded);
        Assert.True(store.Save(derivedPath, new ThemeDefinition { Name = "Derived", BasedOn = "base.json" }).Succeeded);
        Assert.False(runtime.Load(derivedPath).Succeeded);
        Assert.Contains("cycle", runtime.Load(derivedPath).Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThemeValidatorRejectsInvalidWheelAndLayerSettings()
    {
        var invalid = new ThemeDefinition
        {
            Wheel = new ThemeWheelSettings { Spacing = 0, Scale = 4, X = 2 },
            Layers = new List<ThemeLayer>
            {
                new() { Type = "Script", X = 2, Width = 0 }
            }
        };

        var errors = ThemeDefinitionValidator.Validate(invalid);

        Assert.Contains(errors, message => message.Contains("spacing", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("scale", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("type", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, message => message.Contains("normalized", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WheelLayoutOptionsApplySpacingScaleOffsetAndOpacityWithoutChangingDefaultLayout()
    {
        var baseline = Arcadia.Core.WheelRenderer.CalculateItemLayout(1, 0, 10, WheelMode.Vertical, 1000, 1000);
        var themed = Arcadia.Core.WheelRenderer.CalculateItemLayout(1, 0, 10, WheelMode.Vertical, 1000, 1000,
            new Arcadia.Core.WheelRenderer.LayoutOptions
            {
                Spacing = 2, Scale = 1.5, OffsetX = 0.1, OffsetY = 0.2, Opacity = 0.5
            });

        Assert.Equal(baseline.X * 2 + 100, themed.X, 3);
        Assert.Equal(baseline.Y * 2 + 200, themed.Y, 3);
        Assert.Equal(baseline.Scale * 1.5, themed.Scale, 3);
        Assert.Equal(baseline.Opacity * 0.5, themed.Opacity, 3);
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaGraphicsTests", Guid.NewGuid().ToString("N"));
        public TestDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed class TestResource : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
