using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;

namespace Arcadia.SmartWizard;

/// <summary>Reports conservative hardware findings without changing the machine.</summary>
public sealed class HardwareDiagnosticProvider : IDiagnosticProvider
{
    private readonly Func<bool>? _gamepadConnected;

    public HardwareDiagnosticProvider(Func<bool>? gamepadConnected = null) => _gamepadConnected = gamepadConnected;

    public string Id => "hardware";

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context)
    {
        long memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        if (memory > 0 && memory < 8L * 1024 * 1024 * 1024)
            yield return Result("hardware.low-memory", "System memory", DiagnosticSeverity.Warning,
                $"Arcadia sees about {memory / (1024L * 1024 * 1024)} GB of memory. Some emulators may need more.",
                "Close other applications or add memory before using demanding emulators.");

        if (Environment.ProcessorCount < 4)
            yield return Result("hardware.low-cpu", "Processor", DiagnosticSeverity.Warning,
                $"Arcadia sees {Environment.ProcessorCount} logical processor(s). Some emulators may run slowly.",
                "Use a lower emulator resolution or close background applications.");

        DiagnosticResult? storageFinding = null;
        try
        {
            string? root = Path.GetPathRoot(Environment.SystemDirectory);
            if (!string.IsNullOrWhiteSpace(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady && drive.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                    storageFinding = Result("hardware.low-storage", "System storage", DiagnosticSeverity.Warning,
                        $"The system drive has about {drive.AvailableFreeSpace / (1024L * 1024 * 1024)} GB free.",
                        "Free space before downloading media, updates or emulator files.");
            }
        }
        catch (Exception) { }
        if (storageFinding != null) yield return storageFinding;

        if (_gamepadConnected != null && context.Games.Any(game => game.PlayerCount > 1) && !_gamepadConnected())
            yield return Result("hardware.no-gamepad", "Controller", DiagnosticSeverity.Information,
                "The library contains multiplayer games, but Arcadia does not see an XInput controller.",
                "Connect and test a controller, or ignore this if you use keyboard controls.");
    }

    private DiagnosticResult Result(string id, string item, DiagnosticSeverity severity, string explanation, string repair) =>
        new()
        {
            Id = id,
            ProviderId = Id,
            Severity = severity,
            AffectedItem = item,
            Explanation = explanation,
            ProposedRepair = repair,
            SupportsAutomaticRepair = false
        };
}
