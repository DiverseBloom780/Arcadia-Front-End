using System;
using System.Collections.Generic;
using System.Linq;
using Arcadia.Core.Input;
using Arcadia.Core.Services;

namespace Arcadia.SmartWizard;

/// <summary>Checks the active input configuration and connected device inventory without changing either.</summary>
public sealed class InputDiagnosticProvider : IDiagnosticProvider
{
    private readonly Func<IReadOnlyList<InputDeviceDescriptor>> _devices;
    private readonly Func<InputSettings> _settings;

    public InputDiagnosticProvider(Func<IReadOnlyList<InputDeviceDescriptor>> devices, Func<InputSettings> settings)
    {
        _devices = devices;
        _settings = settings;
    }

    public string Id => "input";

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context)
    {
        InputSettings? settings = null;
        IReadOnlyList<InputDeviceDescriptor> devices = Array.Empty<InputDeviceDescriptor>();
        DiagnosticResult? inventoryError = null;
        try
        {
            settings = _settings();
            devices = _devices();
        }
        catch (Exception ex)
        {
            inventoryError = Result("input.inventory-failed", "Input devices", DiagnosticSeverity.Warning,
                $"Arcadia could not inspect input devices: {ex.Message}",
                "Reconnect the device and run the check again. Keyboard controls remain available.");
        }
        if (inventoryError != null)
        {
            yield return inventoryError;
            yield break;
        }
        settings ??= new InputSettings();

        if (!settings.KeyboardEnabled && !settings.GamepadEnabled)
            yield return Result("input.all-disabled", "Input settings", DiagnosticSeverity.Warning,
                "Keyboard and gamepad input are both disabled. Arcadia cannot navigate from a controller.",
                "Enable keyboard or gamepad input in Settings > Input.");

        foreach (string error in InputMappingProfile.CreateFromSettings(settings).Validate())
            yield return Result("input.binding-conflict", "Input bindings", DiagnosticSeverity.Warning,
                error, "Open Settings > Input and remove or change the duplicate binding.");

        if (settings.GamepadEnabled && !devices.Any(device => device.Kind == InputDeviceKind.XInput && device.IsConnected))
            yield return Result("input.no-xinput", "XInput controller", DiagnosticSeverity.Information,
                "Gamepad input is enabled, but Arcadia does not see a connected XInput controller.",
                "Connect an XInput controller, choose another controller slot, or use keyboard controls.");

        bool usesDirectInput = settings.Bindings?.Any(binding => binding.Enabled && binding.DeviceKind == InputDeviceKind.DirectInput) == true;
        if (usesDirectInput && !devices.Any(device => device.Kind == InputDeviceKind.DirectInput && device.IsConnected))
            yield return Result("input.no-directinput", "DirectInput device", DiagnosticSeverity.Information,
                "A DirectInput binding exists, but no DirectInput device is connected.",
                "Connect the arcade stick, wheel, pedals or lightgun, then run the check again.");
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
