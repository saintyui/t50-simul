using System;
using Godot;

namespace T50Sim;

// 전방 HUD 유리에 맺히는 표시. 유리 영역 밖은 잘라낸다.
public partial class CockpitHud : Control
{
    public FlightModel Model = null!;
    public Combat Combat = null!;
    public Course Course = null!;
    private Vector2? _ring, _pipper;
    private bool _onTarget;
    private Vector2? _target;
    private Vector2 _centre;
    private float _pixelsPerDegree;
    private static readonly Color Green = new("7dff9c"), Red = new("ff6b5e");
    private readonly Font _font = new SystemFont { FontNames = new[] { "Consolas", "monospace" }, FontWeight = 700 };

    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Follow(Camera3D camera)
    {
        var centre = new Vector3(0, 0, -5);
        Visible = !camera.IsPositionBehind(centre) && !camera.IsPositionBehind(new Vector3(0, 0, -0.66f));
        if (!Visible) return;
        Vector2 min = camera.UnprojectPosition(new Vector3(-0.146f, 0.124f, -0.66f)), max = min;
        foreach (var (x, y) in new[] { (0.146f, 0.124f), (0.146f, -0.108f), (-0.146f, -0.108f) })
        {
            var p = camera.UnprojectPosition(new Vector3(x, y, -0.66f));
            min = new Vector2(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y));
            max = new Vector2(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y));
        }
        Position = min;
        Size = max - min;
        _centre = camera.UnprojectPosition(centre) - min;
        _pixelsPerDegree = GetViewportRect().Size.Y / 2 / MathF.Tan(Mathf.DegToRad(camera.Fov) / 2) * MathF.PI / 180;
        // 선택한 표적의 방향을 조종석 좌표로 바꿔 유리에 비춘다
        _target = null;
        var eye = Model.Position + Model.Forward * 3.55f + Model.Up * 1.02f;
        var local = System.Numerics.Vector3.Transform(Combat.Target.Position - eye, System.Numerics.Quaternion.Conjugate(Model.Attitude));
        var direction = local.ToGodot().Normalized() * 5;
        if (Combat.Target.Alive && !camera.IsPositionBehind(direction)) _target = camera.UnprojectPosition(direction) - min;
        _ring = null;
        if (!Course.Done)
        {
            var to = System.Numerics.Vector3.Transform(Course.Target - eye, System.Numerics.Quaternion.Conjugate(Model.Attitude)).ToGodot().Normalized() * 5;
            bool behind = camera.IsPositionBehind(to);
            var at = camera.UnprojectPosition(to) - min;
            if (behind) at = new Vector2(Size.X - at.X, Size.Y);      // 뒤에 있으면 아래 가장자리에
            _ring = at.Clamp(Vector2.One * 10, Size - Vector2.One * 10);
        }
        _pipper = null;
        if (!Model.OnGround)
        {
            var aim = System.Numerics.Vector3.Transform(Combat.Pipper(out _onTarget) - eye, System.Numerics.Quaternion.Conjugate(Model.Attitude)).ToGodot().Normalized() * 5;
            if (!camera.IsPositionBehind(aim)) _pipper = camera.UnprojectPosition(aim) - min;
        }
        QueueRedraw();
    }

    private void Text(string text, float x, float y, int size, Color color, int align = 0)
    {
        float width = _font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        if (align == 0) x -= width / 2; else if (align > 0) x -= width;
        DrawString(_font, new Vector2(x, y), text, HorizontalAlignment.Left, -1, size, color);
    }

    public override void _Draw()
    {
        if (Model == null) return;
        float w = Size.X, h = Size.Y;
        int f = Math.Clamp(Mathf.RoundToInt(w * 0.062f), 9, 17);
        float pitch = MathF.Asin(Math.Clamp(Model.Forward.Y, -1f, 1f)) * 180 / MathF.PI;
        float bank = MathF.Atan2(-Model.Right.Y, Model.Up.Y);

        DrawSetTransform(_centre, -bank, Vector2.One);
        for (int a = -80; a <= 80; a += 5)
        {
            float y = (pitch - a) * _pixelsPerDegree;
            if (MathF.Abs(y) > w) continue;
            float half = a == 0 ? w * 0.36f : w * (a % 10 != 0 ? 0.1f : 0.17f), gap = w * 0.06f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector2 from = new(side * gap, y), to = new(side * half, y);
                if (a < 0) DrawDashedLine(from, to, Green, 1.5f, 5);
                else DrawLine(from, to, Green, 1.5f);
            }
            if (a != 0 && a % 10 == 0) Text(a.ToString(), -half - 3, y + f * 0.35f, f, Green, 1);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        var c = _centre;
        DrawPolyline(new[]
        {
            c + new Vector2(-w * 0.06f, 0), c + new Vector2(-w * 0.025f, 0), c + new Vector2(0, w * 0.025f),
            c + new Vector2(w * 0.025f, 0), c + new Vector2(w * 0.06f, 0),
        }, Green, 1.5f);
        Text($"{Model.Knots:0}", 7, h / 2, f, Green, -1);
        Text($"G {Model.GLoad:0.0}", 7, h - 7, f, Green, -1);
        Text($"α {Mathf.RadToDeg(Model.Alpha):0}", 7, h - 9 - f, f, Green, -1);
        Text($"{Model.Feet:0}", w - 7, h / 2, f, Green, 1);
        if (Model.Gear) Text("GEAR", w - 7, h - 7, f, Green, 1);
        Text($"{Mathf.RoundToInt(Model.Heading) % 360:000}", w / 2, f + 5, f, Green);
        Text($"MSL {Combat.Ammo}", w - 7, h - 9 - f, f, Green, 1);
        Text($"GUN {Combat.GunAmmo}", w - 7, h - 11 - 2 * f, f, Green, 1);
        if (_pipper is Vector2 aim)
        {
            var tint = _onTarget ? Red : Green;
            DrawArc(aim, w * 0.04f, 0, Mathf.Tau, 20, tint, 1.5f);
            DrawCircle(aim, 1.5f, tint);
        }
        if (_target is Vector2 t)
        {
            var mark = Combat.Locked ? Red : Green;
            DrawRect(new Rect2(t.X - 8, t.Y - 8, 16, 16), mark, false, 1.5f);
            if (Combat.Locked)
            {
                DrawPolyline(new[] { t + new Vector2(0, -15), t + new Vector2(15, 0), t + new Vector2(0, 15), t + new Vector2(-15, 0), t + new Vector2(0, -15) }, mark, 1.5f);
                Text("SHOOT", c.X, c.Y + w * 0.14f, f, Red);
            }
        }
        if (_ring is Vector2 r)
            DrawPolyline(new[] { r + new Vector2(0, -7), r + new Vector2(7, 0), r + new Vector2(0, 7), r + new Vector2(-7, 0), r + new Vector2(0, -7) }, Green, 1.5f);
        if (Model.Stalled) Text("STALL", c.X, c.Y - w * 0.14f, f, Red);
    }
}
