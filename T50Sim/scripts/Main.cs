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
    private Cockpit _cockpit = null!;
    private Node3D _world = null!;
    private Combat _combat = null!;
    private CombatView _combatView = null!;
    private CombatHud _combatHud = null!;
    private readonly Course _course = new();
    private CourseView _courseView = null!;
    private Vapor _vapor = null!;
    private SoundSystem _sound = null!;
    private QuitMenu _menu = null!;
    private int _view;                 // 0 추격, 1 조종석, 2 측면
    private bool _drag;
    private bool _paused, _snapCamera = true;
    private Vector3 _cameraOffset, _cameraUp = Vector3.Up;
    private float _boost;

    public override void _Ready()
    {
        _world = WorldBuilder.Build();
        AddChild(_world);
        _aircraft = new Aircraft();
        AddChild(_aircraft);
        _combat = new Combat(_model);
        _combatView = new CombatView { Combat = _combat };
        AddChild(_combatView);
        _courseView = new CourseView { Course = _course };
        AddChild(_courseView);
        _vapor = new Vapor();
        AddChild(_vapor);
        _sound = new SoundSystem { Model = _model, Combat = _combat, Course = _course };
        AddChild(_sound);
        _camera = new Camera3D { Near = 0.5f, Far = 60000, Fov = 60, Current = true };
        AddChild(_camera);
        var layer = new CanvasLayer();
        _cockpit = new Cockpit { Model = _model, Combat = _combat, Course = _course, Visible = false };
        layer.AddChild(_cockpit);
        _hud = new Hud { Model = _model };
        layer.AddChild(_hud);
        _combatHud = new CombatHud { Model = _model, Combat = _combat, Course = _course, Camera = _camera };
        layer.AddChild(_combatHud);
        _menu = new QuitMenu();
        layer.AddChild(_menu);
        AddChild(layer);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // 종료 확인 창이 떠 있으면 Y/Enter 종료, Esc/N 취소만 받는다
        if (_menu.IsOpen)
        {
            _drag = false;
            if (e is InputEventKey { Pressed: true, Echo: false } answer)
            {
                if (answer.PhysicalKeycode is Key.Y or Key.Enter) _menu.Quit();
                else if (answer.PhysicalKeycode is Key.Escape or Key.N) _menu.Close();
            }
            return;
        }
        if (_view == 1 && e is InputEventMouseButton button)
        {
            if (button.ButtonIndex == MouseButton.Left) { _drag = button.Pressed; if (button.DoubleClick) _cockpit.ResetLook(); }
            if (button.Pressed && button.ButtonIndex == MouseButton.WheelDown) _cockpit.ZoomBy(1.08f);
            if (button.Pressed && button.ButtonIndex == MouseButton.WheelUp) _cockpit.ZoomBy(0.92f);
        }
        if (_view == 1 && _drag && e is InputEventMouseMotion motion) _cockpit.Turn(motion.Relative);
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.PhysicalKeycode)
        {
            case Key.Escape: _menu.Open(); break;
            case Key.G: _model.ToggleGear(); break;
            case Key.C: _view = (_view + 1) % 3; _snapCamera = true; _drag = false; _cockpit.ResetLook(); break;
            case Key.V: _cockpit.ResetLook(); break;
            case Key.F or Key.Enter: if (!_paused) _combat.Fire(); break;
            case Key.X: _combat.NextTarget(); break;
            case Key.M: _sound.Muted = !_sound.Muted; break;
            case Key.P: _paused = !_paused; break;
            case Key.R: _model.Reset(false); ResetCombat(); _snapCamera = true; _paused = false; break;
            case Key.T: _model.Reset(true); ResetCombat(); _snapCamera = true; _paused = false; break;
        }
    }

    private void ResetCombat()
    {
        _combat.Reset();
        _combatView.Clear();
        _course.Reset();
        _vapor.Clear();
        _sound.Reset();
    }

    private static bool Down(Key k) => Input.IsPhysicalKeyPressed(k);
    private static float Axis(Key negative, Key positive) => (Down(positive) ? 1 : 0) - (Down(negative) ? 1 : 0);

    public override void _Process(double delta)
    {
        float dt = MathF.Min(0.05f, (float)delta);
        bool stopped = _paused || _menu.IsOpen;
        _combat.Trigger = !stopped && Down(Key.Z);
        if (!stopped)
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
            if (!_model.Crashed)
            {
                _combat.Update(dt);
                _course.Update(_model.Position, dt);
                _course.Track(_course.Score(_combat.AirKills, _combat.GroundKills), dt);
            }
        }
        _aircraft.Apply(_model, dt);
        _aircraft.SetMissiles(_combat.Ammo > 0 && _combat.RailWait[0] == 0, _combat.Ammo > 0 && _combat.RailWait[1] == 0);
        _aircraft.SetGunFlash(!stopped && !_model.Crashed && _combat.Firing);
        UpdateCamera(dt);
        _sound.Sync(stopped, _view == 1);
        _combatView.Sync(stopped ? 0 : dt, _camera.Position);
        _courseView.Sync();
        if (!stopped) _vapor.Sync(_model, dt, _camera.Position);
        bool inside = _view == 1;
        _aircraft.SetCockpitView(inside);
        _cockpit.Visible = inside;
        if (inside)
        {
            var attitude = new Basis(_model.Attitude.ToGodot().Normalized());
            _cockpit.Tick(attitude, WorldBuilder.SunBasis, dt);
        }
        _hud.InCockpit = inside;
        _hud.Paused = _paused;
        _hud.QueueRedraw();
        _combatHud.InCockpit = inside;
        _combatHud.QueueRedraw();
    }

    private void UpdateCamera(float dt)
    {
        Vector3 pos = _model.Position.ToGodot(), fwd = _model.Forward.ToGodot(), up = _model.Up.ToGodot();
        if (_view == 1)
        {
            // 조종사의 눈 위치에서 조종석과 같은 방향을 본다
            var basis = new Basis(_model.Attitude.ToGodot().Normalized()) * _cockpit.Look;
            _camera.Transform = new Transform3D(basis, pos + fwd * 3.55f + up * 1.02f);
            _camera.Fov = 74 * _cockpit.Zoom;
            _snapCamera = false;
            return;
        }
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
