using System;
using System.IO;
using System.Linq;
using Arcadia.Core.Input;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.SmartWizard;

namespace Arcadia.Tests;

public sealed class InputAbstractionTests
{
    [Fact]
    public void DefaultProfileMapsKeyboardAndXInputWithoutConflicts()
    {
        var profile = InputMappingProfile.CreateDefault();

        Assert.Equal(FrontendAction.NavigateUp, profile.Resolve(InputDeviceKind.Keyboard, "Up")!.Action);
        Assert.Equal(FrontendAction.NavigateUp, profile.Resolve(InputDeviceKind.Keyboard, "w")!.Action);
        Assert.Equal(FrontendAction.Launch, profile.Resolve(InputDeviceKind.Keyboard, "Enter")!.Action);
        Assert.Equal(FrontendAction.Settings, profile.Resolve(InputDeviceKind.XInput, "Start")!.Action);
        Assert.Null(profile.Resolve(InputDeviceKind.DirectInput, "Button0"));
        Assert.Empty(profile.Validate());
    }

    [Fact]
    public void LegacyKeySettingsOverrideDefaultsAndKeepSecondaryDefaults()
    {
        var settings = new InputSettings
        {
            NavigateUpKey = "I",
            NavigateDownKey = "K",
            LaunchKey = "X",
            BackKey = "Q"
        };
        var profile = InputMappingProfile.CreateFromSettings(settings);

        Assert.Equal(FrontendAction.NavigateUp, profile.Resolve(InputDeviceKind.Keyboard, "I")!.Action);
        Assert.Equal(FrontendAction.NavigateUp, profile.Resolve(InputDeviceKind.Keyboard, "W")!.Action);
        Assert.Null(profile.Resolve(InputDeviceKind.Keyboard, "Up"));
        Assert.Equal(FrontendAction.Launch, profile.Resolve(InputDeviceKind.Keyboard, "X")!.Action);
        Assert.Equal(FrontendAction.Launch, profile.Resolve(InputDeviceKind.Keyboard, "Space")!.Action);
        Assert.Equal(FrontendAction.Back, profile.Resolve(InputDeviceKind.Keyboard, "Q")!.Action);
        Assert.Empty(profile.Validate());
    }

    [Fact]
    public void BindingValidationDetectsDuplicatesAndInvalidDeadZones()
    {
        var profile = new InputMappingProfile
        {
            Bindings =
            {
                new InputBinding { DeviceKind = InputDeviceKind.Keyboard, Control = "A", Action = FrontendAction.NavigateLeft },
                new InputBinding { DeviceKind = InputDeviceKind.Keyboard, Control = "a", Action = FrontendAction.NavigateRight },
                new InputBinding { DeviceKind = InputDeviceKind.DirectInput, Control = "Button0", Action = FrontendAction.Launch, DeadZone = 2 }
            }
        };

        var errors = profile.Validate();

        Assert.Contains(errors, error => error.Contains("More than one", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("dead zone", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DeadZoneAndDirectionSelectionAreDeterministic()
    {
        Assert.Equal(0, InputAxisPolicy.Normalize(0.2, 0.25));
        Assert.Equal(1, InputAxisPolicy.Normalize(1.0, 0.25));
        Assert.Equal(-1, InputAxisPolicy.Normalize(-1.0, 0.25));
        Assert.Equal(InputDirection.Right, InputAxisPolicy.ToDirection(0.9, 0.1, 0.25));
        Assert.Equal(InputDirection.Up, InputAxisPolicy.ToDirection(0.1, 0.9, 0.25));
        Assert.Equal(InputDirection.None, InputAxisPolicy.ToDirection(0.1, 0.1, 0.25));
    }

    [Fact]
    public void RepeatStateUsesDelayThenRateAndResetsOnRelease()
    {
        var state = new InputRepeatState();
        var start = DateTimeOffset.UtcNow;

        Assert.True(state.Update(true, start, 400, 100));
        Assert.False(state.Update(true, start.AddMilliseconds(399), 400, 100));
        Assert.True(state.Update(true, start.AddMilliseconds(400), 400, 100));
        Assert.False(state.Update(true, start.AddMilliseconds(450), 400, 100));
        Assert.True(state.Update(true, start.AddMilliseconds(500), 400, 100));
        Assert.False(state.Update(false, start.AddMilliseconds(501), 400, 100));
        Assert.True(state.Update(true, start.AddMilliseconds(600), 0, 100));
    }

    [Fact]
    public void SettingsNormalizeInputValuesAndRoundTripBindings()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """
        {
          "Input": {
            "GamepadIndex": 9,
            "DeadZone": 5,
            "RepeatDelayMs": -2,
            "RepeatRateMs": 2,
            "Bindings": [
              { "DeviceKind": "DirectInput", "Control": "Button0", "Action": "Launch", "DeadZone": 3 }
            ]
          }
        }
        """);

        var manager = new SettingsManager(path);
        Assert.Equal(3, manager.Settings.Input.GamepadIndex);
        Assert.Equal(0.9, manager.Settings.Input.DeadZone);
        Assert.Equal(0, manager.Settings.Input.RepeatDelayMs);
        Assert.Equal(16, manager.Settings.Input.RepeatRateMs);
        Assert.Equal(0.9, manager.Settings.Input.Bindings.Single().DeadZone);

        manager.SaveSettings();
        var reloaded = new SettingsManager(path);
        Assert.Equal(FrontendAction.Launch, reloaded.Settings.Input.Bindings.Single().Action);
    }

    [Fact]
    public void InputDiagnosticsReportMissingControllerAndMappingConflicts()
    {
        var settings = new InputSettings
        {
            GamepadEnabled = true,
            Bindings =
            {
                new InputBinding { DeviceKind = InputDeviceKind.Keyboard, Control = "A", Action = FrontendAction.NavigateLeft },
                new InputBinding { DeviceKind = InputDeviceKind.Keyboard, Control = "A", Action = FrontendAction.NavigateRight }
            }
        };
        var provider = new InputDiagnosticProvider(
            () => new[] { new InputDeviceDescriptor("xinput", "Controller", InputDeviceKind.XInput, false) },
            () => settings);

        var results = provider.Diagnose(new DiagnosticContext(null!, Array.Empty<Game>(), null)).ToList();

        Assert.Contains(results, result => result.Id == "input.binding-conflict");
        Assert.Contains(results, result => result.Id == "input.no-xinput");
        Assert.DoesNotContain(results, result => result.SupportsAutomaticRepair);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arcadia-input-tests-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
