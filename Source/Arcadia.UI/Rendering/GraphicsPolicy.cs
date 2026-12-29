using System;

namespace Arcadia.UI.Rendering;

public enum RenderingQuality
{
    Low,
    Balanced,
    High
}

/// <summary>Hardware-independent rendering policy; callers pass measured adapter memory, not a GPU model guess.</summary>
public static class GraphicsPolicy
{
    public static long SelectTextureBudgetBytes(long dedicatedVideoMemoryBytes, int configuredMegabytes, bool adaptive)
    {
        if (!adaptive)
            return Megabytes(Math.Clamp(configuredMegabytes, 64, 2048));

        if (dedicatedVideoMemoryBytes <= 0)
            return Megabytes(Math.Clamp(configuredMegabytes, 64, 256));

        // Reserve most reported dedicated memory for the desktop and other applications.
        return Math.Clamp(dedicatedVideoMemoryBytes / 8, Megabytes(64), Megabytes(512));
    }

    public static int SelectDecodeMaximumDimension(RenderingQuality quality) => quality switch
    {
        RenderingQuality.Low => 512,
        RenderingQuality.Balanced => 1024,
        RenderingQuality.High => 2048,
        _ => 1024
    };

    private static long Megabytes(long value) => checked(value * 1024 * 1024);
}
