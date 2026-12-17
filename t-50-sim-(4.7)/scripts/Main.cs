using System;
using Godot;

namespace T50Sim;

// 장면 조립, 입력, 기체 표시, 카메라
public partial class Main : Node3D
{
    private readonly FlightModel _model = new();
    private Aircraft _aircraft = null!;
    private Camera3D _camera = null!;
    private Hud _hud = null!;
    private int _view;                 // 0 추격, 1 측면
    private bool _paused, _snapCamera = true;
    private Vector3 _cameraOffset, _cameraUp = Vector3.Up;
    private float _boost;

    public override void _Ready()
    {
        AddChild(WorldBuilder.Build());
        _aircraft = new Aircraft();
        AddChild(_aircraft);
        _camera = new Camera3D { Near = 0.5f, Far = 60000, Fov = 60, Current = true };
        AddChild(_camera);
        var layer = new CanvasLayer();
        _hud = new Hud { Model = _model };
        layer.AddChild(_hud);
        AddChild(layer);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.PhysicalKeycode)
        {
            case Key.G: _model.ToggleGear(); break;
            case Key.C: _view = (_view + 1) % 2; _snapCamera = true; break;
            case Key.P: _paused = !_paused; break;
            case Key.R: _model.Reset(false); _snapCamera = true; _paused = false; break;
            case Key.T: _model.Reset(true); _snapCamera = true; _paused = false; break;
        }
    }

    private static bool Down(Key k) => Input.IsPhysicalKeyPressed(k);
    private static float Axis(Key negative, Key positive) => (Down(positive) ? 1 : 0) - (Down(negative) ? 1 : 0);

    public override void _Process(double delta)
    {
        float dt = MathF.Min(0.05f, (float)delta);
        if (!_paused)
        {
            var input = new Controls
            {
                Pitch = Axis(Key.Up, Key.Down),
                Roll = Math.Clamp(Axis(Key.Left, Key.Right) + Axis(Key.A, Key.D), -1, 1),
                Yaw = Axis(Key.Q, Key.E),
                Throttle = Axis(Key.S, Key.W),
                Brake = Down(Key.B) || Down(Key.Space),
            };
            _model.Update(input, dt);
        }
        _aircraft.Apply(_model, dt);
        UpdateCamera(dt);
        _hud.Paused = _paused;
        _hud.QueueRedraw();
    }

    private void UpdateCamera(float dt)
    {
        Vector3 pos = _model.Position.ToGodot(), fwd = _model.Forward.ToGodot(), up = _model.Up.ToGodot();
        Vector3 eye, target, cameraUp;
        if (_view == 0)
        {
            Vector3 offset = -fwd * 14.5f + up * 2.3f + Vector3.Up * 1.1f;
            if (_snapCamera) { _cameraOffset = offset; _cameraUp = up; }
            _cameraOffset = _cameraOffset.Lerp(offset, 1 - MathF.Exp(-dt * 7));
            _cameraUp = _cameraUp.Lerp(up.Lerp(Vector3.Up, 0.25f).Normalized(), 1 - MathF.Exp(-dt * 5)).Normalized();
            eye = pos + _cameraOffset;
            target = pos + fwd * 30 + up * 3;
            cameraUp = _cameraUp;
        }
        else
        {
            var right = _model.Right.ToGodot();
            eye = pos + new Vector3(right.X, 0, right.Z).Normalized() * 19 + fwd * 7;
            eye.Y = pos.Y + 3;
            target = pos;
            cameraUp = Vector3.Up;
        }
        _snapCamera = false;
        eye.Y = MathF.Max(eye.Y, Land.Height(eye.X, eye.Z) + 1);
        _camera.LookAtFromPosition(eye, target, cameraUp);
        _boost = Mathf.Lerp(_boost, _view == 0 && _model.Throttle > 0.9f ? 5 : 0, MathF.Min(1, dt * 3));
        _camera.Fov = 60 + _boost;
    }
}

internal static class Conversions
{
    public static Vector3 ToGodot(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Quaternion ToGodot(this System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
}
