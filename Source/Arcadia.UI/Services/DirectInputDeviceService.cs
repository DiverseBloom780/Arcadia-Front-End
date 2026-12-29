using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Input;
using SharpDX.DirectInput;
using DInput = SharpDX.DirectInput.DirectInput;

namespace Arcadia.UI.Services;

/// <summary>
/// Read-only DirectInput polling for joysticks, wheels, pedals and lightgun-style
/// game controllers. It does not configure or modify any device.
/// </summary>
public sealed class DirectInputDeviceService : IDisposable
{
    private readonly List<Joystick> _devices = new();
    private readonly Dictionary<string, DeviceState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _cts = new();
    private Task? _pollTask;
    private IntPtr _windowHandle;
    private bool _running;
    private bool _disposed;

    public event Action<string, int>? ButtonPressed;
    public event Action<string, InputDirection>? DirectionPressed;
    public event Action? DevicesChanged;

    public IReadOnlyList<InputDeviceDescriptor> Devices { get; private set; } = Array.Empty<InputDeviceDescriptor>();
    public string? LastError { get; private set; }

    public void Start(IntPtr windowHandle)
    {
        if (_disposed || _running) return;
        _windowHandle = windowHandle;
        _running = true;
        _pollTask = Task.Run(PollAsync);
    }

    private async Task PollAsync()
    {
        RefreshDevices();
        int ticks = 0;
        while (_running && !_cts.IsCancellationRequested)
        {
            if (++ticks % 120 == 0) RefreshDevices();
            PollDevices();
            try { await Task.Delay(16, _cts.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void RefreshDevices()
    {
        if (_disposed) return;
        try
        {
            var directInput = new DInput();
            var instances = directInput.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly)
                .GroupBy(instance => instance.InstanceGuid)
                .Select(group => group.First())
                .ToArray();

            var active = new List<Joystick>();
            var descriptors = new List<InputDeviceDescriptor>();
            foreach (var instance in instances)
            {
                try
                {
                    var joystick = new Joystick(directInput, instance.InstanceGuid);
                    joystick.SetCooperativeLevel(_windowHandle, CooperativeLevel.NonExclusive | CooperativeLevel.Background);
                    joystick.Properties.BufferSize = 128;
                    joystick.Acquire();
                    active.Add(joystick);
                    descriptors.Add(new InputDeviceDescriptor(
                        instance.InstanceGuid.ToString(),
                        string.IsNullOrWhiteSpace(instance.InstanceName) ? instance.ProductName : instance.InstanceName,
                        InputDeviceKind.DirectInput,
                        true));
                    if (!_states.ContainsKey(instance.InstanceGuid.ToString()))
                        _states[instance.InstanceGuid.ToString()] = new DeviceState();
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            }

            foreach (var old in _devices) old.Dispose();
            _devices.Clear();
            _devices.AddRange(active);
            Devices = descriptors;
            LastError = active.Count == 0 ? LastError : null;
            DevicesChanged?.Invoke();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Devices = Array.Empty<InputDeviceDescriptor>();
            DevicesChanged?.Invoke();
        }
    }

    private void PollDevices()
    {
        foreach (var joystick in _devices.ToArray())
        {
            try
            {
                joystick.Poll();
                var state = joystick.GetCurrentState();
                string id = joystick.Information.InstanceGuid.ToString();
                if (!_states.TryGetValue(id, out var previous))
                {
                    previous = new DeviceState();
                    _states[id] = previous;
                }

                bool[]? buttons = state.Buttons;
                if (buttons != null)
                {
                    if (previous.Buttons.Length != buttons.Length)
                        previous.Buttons = new bool[buttons.Length];
                    for (int index = 0; index < buttons.Length; index++)
                        if (buttons[index] && !previous.Buttons[index])
                            ButtonPressed?.Invoke(id, index);
                    previous.Buttons = (bool[])buttons.Clone();
                }

                var direction = InputAxisPolicy.ToDirection(Axis(state.X), Axis(state.Y), 0.25);
                if (direction != previous.Direction && direction != InputDirection.None)
                    DirectionPressed?.Invoke(id, direction);
                previous.Direction = direction;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                joystick.Dispose();
                _devices.Remove(joystick);
                _states.Remove(joystick.Information.InstanceGuid.ToString());
                DevicesChanged?.Invoke();
                Devices = _devices.Select(device => new InputDeviceDescriptor(
                    device.Information.InstanceGuid.ToString(),
                    string.IsNullOrWhiteSpace(device.Information.InstanceName) ? device.Information.ProductName : device.Information.InstanceName,
                    InputDeviceKind.DirectInput,
                    true)).ToArray();
            }
        }
    }

    private static double Axis(int value) => Math.Clamp((value - 32767.5) / 32767.5, -1.0, 1.0);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _running = false;
        _cts.Cancel();
        try { _pollTask?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        foreach (var device in _devices) device.Dispose();
        _devices.Clear();
        _cts.Dispose();
    }

    private sealed class DeviceState
    {
        public bool[] Buttons { get; set; } = Array.Empty<bool>();
        public InputDirection Direction { get; set; }
    }
}
