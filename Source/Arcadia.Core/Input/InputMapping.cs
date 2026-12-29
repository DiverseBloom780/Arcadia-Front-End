using System;
using System.Collections.Generic;
using System.Linq;
using Arcadia.Core.Services;

namespace Arcadia.Core.Input;

public enum FrontendAction
{
    None,
    NavigateUp,
    NavigateDown,
    NavigateLeft,
    NavigateRight,
    Launch,
    Back,
    Settings,
    Search,
    SmartWizard,
    ScanLibrary
}

public enum InputDeviceKind { Keyboard, XInput, DirectInput }

public enum InputDirection { None, Up, Down, Left, Right }

public sealed class InputBinding
{
    public InputDeviceKind DeviceKind { get; set; }
    public string DeviceId { get; set; } = "*";
    public string Control { get; set; } = string.Empty;
    public FrontendAction Action { get; set; }
    public bool Enabled { get; set; } = true;
    public double DeadZone { get; set; } = 0.25;

    public InputBinding Clone() => new()
    {
        DeviceKind = DeviceKind,
        DeviceId = DeviceId,
        Control = Control,
        Action = Action,
        Enabled = Enabled,
        DeadZone = DeadZone
    };
}

public sealed class InputMappingProfile
{
    public string Name { get; set; } = "Default";
    public List<InputBinding> Bindings { get; set; } = new();

    public static InputMappingProfile CreateDefault() => new()
    {
        Bindings = new List<InputBinding>
        {
            Key("Up", FrontendAction.NavigateUp), Key("W", FrontendAction.NavigateUp),
            Key("Down", FrontendAction.NavigateDown), Key("S", FrontendAction.NavigateDown),
            Key("Left", FrontendAction.NavigateLeft), Key("A", FrontendAction.NavigateLeft),
            Key("Right", FrontendAction.NavigateRight), Key("D", FrontendAction.NavigateRight),
            Key("Enter", FrontendAction.Launch), Key("Space", FrontendAction.Launch),
            Key("Escape", FrontendAction.Back),
            Key("F1", FrontendAction.Settings), Key("F2", FrontendAction.Search),
            Key("F3", FrontendAction.SmartWizard), Key("F5", FrontendAction.ScanLibrary),
            Pad("DPadUp", FrontendAction.NavigateUp), Pad("DPadDown", FrontendAction.NavigateDown),
            Pad("DPadLeft", FrontendAction.NavigateLeft), Pad("DPadRight", FrontendAction.NavigateRight),
            Pad("A", FrontendAction.Launch), Pad("B", FrontendAction.Back),
            Pad("Start", FrontendAction.Settings)
        }
    };

    public static InputMappingProfile CreateFromSettings(InputSettings? settings)
    {
        settings ??= new InputSettings();
        if (settings.Bindings is { Count: > 0 })
            return new InputMappingProfile { Name = "User", Bindings = settings.Bindings.Select(binding => binding.Clone()).ToList() };

        var profile = CreateDefault();
        ApplyKeyboardSetting(profile, settings.NavigateUpKey, FrontendAction.NavigateUp);
        ApplyKeyboardSetting(profile, settings.NavigateDownKey, FrontendAction.NavigateDown);
        ApplyKeyboardSetting(profile, settings.NavigateLeftKey, FrontendAction.NavigateLeft);
        ApplyKeyboardSetting(profile, settings.NavigateRightKey, FrontendAction.NavigateRight);
        ApplyKeyboardSetting(profile, settings.LaunchKey, FrontendAction.Launch);
        ApplyKeyboardSetting(profile, settings.BackKey, FrontendAction.Back);
        ApplyKeyboardSetting(profile, settings.SettingsKey, FrontendAction.Settings);
        ApplyKeyboardSetting(profile, settings.SearchKey, FrontendAction.Search);
        ApplyKeyboardSetting(profile, settings.SmartWizardKey, FrontendAction.SmartWizard);
        return profile;
    }

    public InputBinding? Resolve(InputDeviceKind kind, string control, string? deviceId = null)
    {
        if (string.IsNullOrWhiteSpace(control)) return null;
        return Bindings.FirstOrDefault(binding =>
            binding.Enabled &&
            binding.DeviceKind == kind &&
            string.Equals(binding.Control?.Trim(), control.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(binding.DeviceId) || binding.DeviceId == "*" ||
             string.Equals(binding.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase)));
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Bindings == null) return new[] { "Input bindings must be a valid list." };
        foreach (var group in Bindings.Where(binding => binding.Enabled)
                     .GroupBy(binding => $"{binding.DeviceKind}|{(binding.DeviceId ?? "*").ToLowerInvariant()}|{(binding.Control ?? string.Empty).ToLowerInvariant()}")
                     .Where(group => group.Count() > 1))
            errors.Add($"More than one enabled binding uses {group.Key}.");
        foreach (var binding in Bindings)
        {
            if (string.IsNullOrWhiteSpace(binding.Control)) errors.Add("An input binding has no control name.");
            if (binding.Action == FrontendAction.None) errors.Add($"The binding for {binding.Control} has no action.");
            if (!double.IsFinite(binding.DeadZone) || binding.DeadZone is < 0 or > 0.9)
                errors.Add($"The dead zone for {binding.Control} must be between 0 and 0.9.");
        }
        return errors;
    }

    private static InputBinding Key(string key, FrontendAction action) => new()
        { DeviceKind = InputDeviceKind.Keyboard, Control = key, Action = action };

    private static InputBinding Pad(string button, FrontendAction action) => new()
        { DeviceKind = InputDeviceKind.XInput, Control = button, Action = action };

    private static void ApplyKeyboardSetting(InputMappingProfile profile, string? key, FrontendAction action)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        profile.Bindings.RemoveAll(binding => binding.DeviceKind == InputDeviceKind.Keyboard &&
                                              binding.Action == action &&
                                              !binding.Control.Equals("W", StringComparison.OrdinalIgnoreCase) &&
                                              !binding.Control.Equals("A", StringComparison.OrdinalIgnoreCase) &&
                                              !binding.Control.Equals("S", StringComparison.OrdinalIgnoreCase) &&
                                              !binding.Control.Equals("D", StringComparison.OrdinalIgnoreCase) &&
                                              !binding.Control.Equals("Space", StringComparison.OrdinalIgnoreCase));
        if (!profile.Bindings.Any(binding => binding.DeviceKind == InputDeviceKind.Keyboard &&
                                             binding.Action == action &&
                                             binding.Control.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase)))
            profile.Bindings.Add(Key(key.Trim(), action));
    }
}

public static class InputAxisPolicy
{
    public static double Normalize(double value, double deadZone)
    {
        double zone = double.IsFinite(deadZone) ? Math.Clamp(deadZone, 0.0, 0.9) : 0.25;
        if (!double.IsFinite(value)) return 0;
        double magnitude = Math.Abs(value);
        if (magnitude <= zone) return 0;
        return Math.Sign(value) * Math.Clamp((magnitude - zone) / (1.0 - zone), 0.0, 1.0);
    }

    public static InputDirection ToDirection(double x, double y, double deadZone)
    {
        double nx = Normalize(x, deadZone);
        double ny = Normalize(y, deadZone);
        if (Math.Abs(nx) < Math.Abs(ny))
            return ny > 0 ? InputDirection.Up : ny < 0 ? InputDirection.Down : InputDirection.None;
        return nx > 0 ? InputDirection.Right : nx < 0 ? InputDirection.Left : InputDirection.None;
    }
}

/// <summary>Pure press/repeat state. The caller supplies timestamps.</summary>
public sealed class InputRepeatState
{
    private bool _wasHeld;
    private DateTimeOffset _nextAt;

    public bool Update(bool isHeld, DateTimeOffset now, int delayMs = 400, int repeatMs = 90)
    {
        if (!isHeld)
        {
            _wasHeld = false;
            return false;
        }
        if (!_wasHeld)
        {
            _wasHeld = true;
            _nextAt = now.AddMilliseconds(Math.Clamp(delayMs, 0, 5000));
            return true;
        }
        if (now < _nextAt) return false;
        _nextAt = now.AddMilliseconds(Math.Clamp(repeatMs, 16, 5000));
        return true;
    }
}

public sealed record InputDeviceDescriptor(
    string Id,
    string DisplayName,
    InputDeviceKind Kind,
    bool IsConnected,
    int ButtonCount = 0,
    int AxisCount = 0,
    string? Notes = null);
