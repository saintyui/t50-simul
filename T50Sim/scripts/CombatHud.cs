using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// 바깥 시점의 전투 표시: 표적 상자, 록온, 조준점, 레이더, 탄수, 알림
public partial class CombatHud : Control
{
    public FlightModel Model = null!;
    public Combat Combat = null!;
    public Course Course = null!;
    public Camera3D Camera = null!;
    public bool InCockpit;

    private static readonly Color Green = new("a6ffbf"), Amber = new("ffc14d"), Red = new("ff6b5e"),
        White = new("ffffff"), Shadow = new(0, 0.08f, 0.03f, 0.85f);
    private readonly Font _font = new SystemFont { FontNames = new[] { "Consolas", "Malgun Gothic", "monospace" }, FontWeight = 700 };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private void Text(string text, float x, float y, int size, Color color, bool centre = false)
    {
        var at = new Vector2(x, y);
        if (centre) at.X -= _font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X / 2;
        DrawStringOutline(_font, at, text, HorizontalAlignment.Left, -1, size, 4, Shadow);
        DrawString(_font, at, text, HorizontalAlignment.Left, -1, size, color);
    }

    private void Loop(Color color, params Vector2[] points)
    {
        var closed = new List<Vector2>(points) { points[0] };
        DrawPolyline(closed.ToArray(), color, 1.5f);
    }

    public override void _Draw()
    {
        if (Model == null) return;
        Vector2 size = GetViewportRect().Size;
        float cx = size.X / 2, cy = size.Y / 2;
        if (Combat.MessageTime > 0) Text(Combat.Message, cx, cy - size.Y * 0.17f, 24, Amber, true);
        MissionBanner(size);
        if (InCockpit) return;

        var time = TimeSpan.FromSeconds(Course.Elapsed);
        Text($"TIME {(int)time.TotalMinutes:00}:{time.Seconds:00}:{time.Milliseconds / 10:00}", 20, 32, 18, Green);
        Text($"SCORE {Score:000000} / {Course.Goal}", 20, 56, 18, Course.Complete ? Amber : Green);
        Text(Course.Done ? "COURSE CLEAR" : $"TARGET RING {Course.Next + 1}/{Course.Rings.Length}  {RingKm():0.0}km",
            20, 80, 18, Course.Done ? Amber : Green);
        Text($"AIR {Combat.Destroyed(false)}/{Combat.Count(false)}  GND {Combat.Destroyed(true)}/{Combat.Count(true)}  KILL {Combat.Kills}", 20, 104, 18, Green);
        Text($"GUN {Combat.GunAmmo}", 20, 152, 18, Combat.GunAmmo > 0 ? Green : Amber);
        if (Course.Best is float best) Text($"BEST {best:0.0}s", 20, 176, 18, Amber);
        Text(Combat.Ammo > 0 ? $"MSL {Combat.Ammo}/{Combat.MaxAmmo}" : $"MSL RELOAD {MathF.Ceiling(Combat.Rearm):0}",
            20, 128, 18, Combat.Ammo > 0 ? Green : Amber);

        RingMarks(size);
        if (!Model.OnGround) Sight();
        for (int i = 0; i < Combat.Drones.Length; i++)
            if (Combat.Drones[i].Alive) Mark(Combat.Drones[i], i == Combat.Selected, size);
        Radar(size);
    }

    private int Score => Course.Score(Combat.AirKills, Combat.GroundKills);

    private void MissionBanner(Vector2 size)
    {
        if (!Course.Complete) return;
        float cx = size.X / 2, y = size.Y * 0.3f;
        if (Course.BannerTime <= 0) { Text("MISSION COMPLETE", cx, 80, 20, Amber, true); return; }
        DrawRect(new Rect2(cx - 300, y - 62, 600, 150), new Color(0, 0.05f, 0.02f, 0.75f));
        DrawRect(new Rect2(cx - 300, y - 62, 600, 150), Amber, false, 2);
        Text("MISSION COMPLETE", cx, y, 52, Amber, true);
        var time = TimeSpan.FromSeconds(Course.MissionTime);
        Text($"SCORE {Course.FinalScore}   TIME {(int)time.TotalMinutes:00}:{time.Seconds:00}", cx, y + 38, 22, White, true);
        Text("계속 비행할 수 있습니다 · R 다시 시작", cx, y + 68, 16, Green, true);
    }

    private float RingKm() => System.Numerics.Vector3.Distance(Course.Target, Model.Position) / 1000;

    private void RingMarks(Vector2 size)
    {
        for (int i = Course.Next; i < Course.Rings.Length; i++)
        {
            var world = Course.Rings[i].ToGodot();
            bool behind = Camera.IsPositionBehind(world);
            var p = Camera.UnprojectPosition(world);
            var margin = new Vector2(size.X * 0.05f, size.Y * 0.1f);
            bool outside = behind || p.X < margin.X || p.X > size.X - margin.X || p.Y < margin.Y || p.Y > size.Y - margin.Y;
            if (i != Course.Next)
            {
                if (outside) continue;
                DrawArc(p, 8, 0, Mathf.Tau, 20, new Color(Amber, 0.6f), 1.5f);
                Text($"{i + 1}", p.X, p.Y + 4, 11, new Color(Amber, 0.6f), true);
                continue;
            }
            if (outside)
            {
                var local = Camera.GlobalTransform.AffineInverse() * world;
                var dir = new Vector2(local.X, -local.Y);
                dir = dir.LengthSquared() < 1e-4f ? Vector2.Down : dir.Normalized();
                p = size / 2 + new Vector2(dir.X * size.X * 0.43f, dir.Y * size.Y * 0.39f);
            }
            const float z = 13;
            foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                DrawPolyline(new[] { p + new Vector2(a * z, b * (z - 7)), p + new Vector2(a * z, b * z), p + new Vector2(a * (z - 7), b * z) }, Amber, 2);
            Text($"{i + 1}", p.X, p.Y + 5, 14, Amber, true);
            Text($"{RingKm():0.0}km", p.X, p.Y + z + 17, 14, Amber, true);
        }
    }

    private void Sight()
    {
        var aim = Combat.Pipper(out bool onTarget).ToGodot();
        if (Camera.IsPositionBehind(aim)) return;
        var p = Camera.UnprojectPosition(aim);
        var color = onTarget ? Red : Green;
        DrawArc(p, 11, 0, Mathf.Tau, 24, color, onTarget ? 2.5f : 1.5f);
        DrawCircle(p, 1.8f, color);
        foreach (var d in new[] { Vector2.Right, Vector2.Left, Vector2.Up }) DrawLine(p + d * 11, p + d * 19, color, 1.5f);
    }

    private void Mark(Drone d, bool selected, Vector2 size)
    {
        var world = d.Position.ToGodot();
        float far = System.Numerics.Vector3.Distance(d.Position, Model.Position) / 1000;
        bool locked = selected && Combat.Locked, behind = Camera.IsPositionBehind(world);
        var color = locked ? Red : selected ? White : Green;
        var p = Camera.UnprojectPosition(world);
        bool outside = behind || p.X < 30 || p.X > size.X - 30 || p.Y < 30 || p.Y > size.Y - 30;

        if (outside)
        {
            if (!selected) return;
            // 카메라 기준 방향으로 화면 가장자리에 화살표를 둔다
            var local = Camera.GlobalTransform.AffineInverse() * world;
            var dir = new Vector2(local.X, -local.Y);
            dir = dir.LengthSquared() < 1e-4f ? Vector2.Down : dir.Normalized();
            var at = size / 2 + new Vector2(dir.X * size.X * 0.4f, dir.Y * size.Y * 0.36f);
            float a = dir.Angle();
            DrawColoredPolygon(new[]
            {
                at + Vector2.FromAngle(a) * 14, at + Vector2.FromAngle(a + 2.4f) * 9, at + Vector2.FromAngle(a - 2.4f) * 9,
            }, Red);
            Text($"{(d.Ground ? "지상 표적" : "표적")} {far:0.0}km", at.X, at.Y + 28, 14, Red, true);
            return;
        }

        float z = selected ? 15 : 8;
        Loop(color, p + new Vector2(-z, -z), p + new Vector2(z, -z), p + new Vector2(z, z), p + new Vector2(-z, z));
        Text($"{(d.Ground ? "GND " : "")}{far:0.0}km", p.X + z + 4, p.Y - z + 9, 13, color);
        if (!selected || Combat.LockTimer <= 0) return;
        float k = MathF.Min(1, Combat.LockTimer / Combat.LockTime), q = 24 + (1 - k) * 46;
        float turn = locked ? MathF.PI / 4 : (1 - k) * 3;
        var diamond = new Vector2[4];
        for (int n = 0; n < 4; n++) diamond[n] = p + Vector2.FromAngle(turn + n * MathF.PI / 2 - MathF.PI / 4) * q;
        Loop(locked ? Red : Amber, diamond);
        if (locked) Text("LOCK · 발사", p.X, p.Y + 44, 18, Red, true);
    }

    private void Radar(Vector2 size)
    {
        const float side = 170;
        float left = 20, top = size.Y - side - 44, ox = left + side / 2, oy = top + side * 0.6f, scale = side * 0.55f / 4000;
        float heading = Mathf.DegToRad(Model.Heading), cos = MathF.Cos(heading), sin = MathF.Sin(heading);
        var rect = new Rect2(left, top, side, side);
        Vector2 Map(float x, float z)
        {
            float dx = x - Model.Position.X, dz = z - Model.Position.Z;
            return new Vector2(ox + (dx * cos + dz * sin) * scale, oy + (-dx * sin + dz * cos) * scale);
        }

        DrawRect(rect, new Color(0.02f, 0.13f, 0.08f, 0.55f));
        var origin = new Vector2(ox, oy);
        var ring = new Color(Green, 0.4f);
        DrawArc(origin, side * 0.25f, 0, Mathf.Tau, 48, ring, 1);
        DrawLine(new Vector2(ox, top), new Vector2(ox, top + side), ring, 1);
        DrawLine(new Vector2(left, oy), new Vector2(left + side, oy), ring, 1);

        Vector2? last = null;
        for (float z = Model.Position.Z - 7000; z <= Model.Position.Z + 7000; z += 250)
        {
            var p = Map(Land.Coast(z), z);
            if (last is Vector2 from && rect.HasPoint(from) && rect.HasPoint(p)) DrawLine(from, p, new Color("6fd6ff"), 1.5f);
            last = p;
        }
        last = null;
        for (int i = 0; i <= 24; i++)
        {
            var p = Map(0, -Land.RunwayLength / 2 + Land.RunwayLength * i / 24);
            if (last is Vector2 from && rect.HasPoint(from) && rect.HasPoint(p)) DrawLine(from, p, White, 4);
            last = p;
        }

        for (int i = 0; i < Course.Rings.Length; i++)
        {
            var p = Map(Course.Rings[i].X, Course.Rings[i].Z);
            bool current = i == Course.Next;
            if (current) p = p.Clamp(rect.Position + Vector2.One * 7, rect.End - Vector2.One * 7);
            if (!rect.HasPoint(p)) continue;
            DrawCircle(p, current ? 5 : 3, current ? Amber : i < Course.Next ? new Color("35d07f") : new Color(Amber, 0.55f));
        }

        for (int i = 0; i < Combat.Drones.Length; i++)
        {
            var d = Combat.Drones[i];
            if (!d.Alive) continue;
            var p = Map(d.Position.X, d.Position.Z);
            bool selected = i == Combat.Selected;
            if (selected) p = p.Clamp(rect.Position + Vector2.One * 6, rect.End - Vector2.One * 6);
            if (!rect.HasPoint(p)) continue;
            if (d.Ground) DrawRect(new Rect2(p.X - 4, p.Y - 4, 8, 8), Amber);
            else DrawColoredPolygon(new[] { p + new Vector2(0, -5), p + new Vector2(5, 4), p + new Vector2(-5, 4) }, new Color("ff5a4a"));
            if (selected) DrawRect(new Rect2(p.X - 7, p.Y - 7, 14, 13), White, false, 1.5f);
        }
        DrawColoredPolygon(new[] { origin + new Vector2(0, -8), origin + new Vector2(5, 6), origin + new Vector2(-5, 6) }, White);
        DrawRect(rect, Green, false, 1.5f);
    }
}
