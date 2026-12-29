using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Input;
using SharpDX.XInput;

namespace Arcadia.UI.Services
{
    public sealed class GamepadService : IDisposable
    {
        private Controller _controller;
        private bool _isRunning;
        private State _previousState;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Dictionary<InputDirection, InputRepeatState> _stickRepeat = new();
        private Task? _pollTask;
        private bool _wasConnected;
        private int _configuredIndex;

        public event Action<GamepadButtonFlags>? ButtonPressed;
        public event Action<Direction>? DPadPressed;
        public event Action<InputDirection>? StickDirectionPressed;
        public event Action<bool>? ConnectionChanged;
        public bool IsConnected => _controller.IsConnected;
        public int ControllerIndex { get; private set; }
        public double DeadZone { get; private set; } = 0.25;
        public int RepeatDelayMs { get; private set; } = 400;
        public int RepeatRateMs { get; private set; } = 90;

        public enum Direction { Up, Down, Left, Right }

        public GamepadService(int controllerIndex = 0, double deadZone = 0.25, int repeatDelayMs = 400, int repeatRateMs = 90)
        {
            ControllerIndex = Math.Clamp(controllerIndex, 0, 3);
            _configuredIndex = ControllerIndex;
            _controller = CreateController(ControllerIndex);
            Configure(controllerIndex, deadZone, repeatDelayMs, repeatRateMs);
        }

        public void Configure(int controllerIndex, double deadZone, int repeatDelayMs, int repeatRateMs)
        {
            ControllerIndex = Math.Clamp(controllerIndex, 0, 3);
            DeadZone = double.IsFinite(deadZone) ? Math.Clamp(deadZone, 0.0, 0.9) : 0.25;
            RepeatDelayMs = Math.Clamp(repeatDelayMs, 0, 5000);
            RepeatRateMs = Math.Clamp(repeatRateMs, 16, 5000);
            if (_configuredIndex != ControllerIndex)
            {
                _configuredIndex = ControllerIndex;
                _controller = CreateController(ControllerIndex);
                _previousState = default;
                _wasConnected = false;
            }
        }

        public void Start()
        {
            if (_isRunning) return;
            _isRunning = true;
            _pollTask = Task.Run(PollController, _cts.Token);
        }

        private async Task PollController()
        {
            try
            {
                while (_isRunning && !_cts.IsCancellationRequested)
                {
                    bool connected = _controller.IsConnected;
                    if (connected != _wasConnected)
                    {
                        _wasConnected = connected;
                        ConnectionChanged?.Invoke(connected);
                        if (!connected) _previousState = default;
                    }
                    if (connected)
                    {
                        var currentState = _controller.GetState();
                        if (currentState.PacketNumber != _previousState.PacketNumber)
                        {
                            ProcessInput(currentState.Gamepad, DateTimeOffset.UtcNow);
                        }
                        _previousState = currentState;
                    }

                    await Task.Delay(16);
                }
            }
            catch (OperationCanceledException) { }
        }

        private void ProcessInput(Gamepad gamepad, DateTimeOffset now)
        {
            var buttons = gamepad.Buttons;
            var prevButtons = _previousState.Gamepad.Buttons;
            var pressed = buttons & ~prevButtons;

            if (pressed.HasFlag(GamepadButtonFlags.DPadUp)) DPadPressed?.Invoke(Direction.Up);
            if (pressed.HasFlag(GamepadButtonFlags.DPadDown)) DPadPressed?.Invoke(Direction.Down);
            if (pressed.HasFlag(GamepadButtonFlags.DPadLeft)) DPadPressed?.Invoke(Direction.Left);
            if (pressed.HasFlag(GamepadButtonFlags.DPadRight)) DPadPressed?.Invoke(Direction.Right);

            double x = gamepad.LeftThumbX / 32768.0;
            double y = gamepad.LeftThumbY / 32768.0;
            var direction = InputAxisPolicy.ToDirection(x, y, DeadZone);
            foreach (InputDirection candidate in Enum.GetValues<InputDirection>())
            {
                if (candidate == InputDirection.None) continue;
                if (!_stickRepeat.TryGetValue(candidate, out var repeat))
                    _stickRepeat[candidate] = repeat = new InputRepeatState();
                if (repeat.Update(candidate == direction, now, RepeatDelayMs, RepeatRateMs))
                    StickDirectionPressed?.Invoke(candidate);
            }

            if (pressed != GamepadButtonFlags.None)
                ButtonPressed?.Invoke(pressed);
        }

        public void Vibrate(ushort leftMotor, ushort rightMotor, int durationMs = 100)
        {
            if (!_controller.IsConnected) return;

            Task.Run(async () =>
            {
                _controller.SetVibration(new Vibration { LeftMotorSpeed = leftMotor, RightMotorSpeed = rightMotor });
                await Task.Delay(durationMs);
                _controller.SetVibration(new Vibration { LeftMotorSpeed = 0, RightMotorSpeed = 0 });
            });
        }

        public void Dispose()
        {
            _isRunning = false;
            _cts.Cancel();
            try { _pollTask?.Wait(TimeSpan.FromSeconds(1)); } catch { }
            _cts.Dispose();
        }

        private static Controller CreateController(int index) =>
            new((UserIndex)Math.Clamp(index, 0, 3));
    }
}
