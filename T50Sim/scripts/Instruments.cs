using System;
using System.Collections.Generic;
using Godot;

namespace T50Sim;

// 다기능 화면(자세계, 항법), 예비 자세계, 엔진, UFC 그림
public sealed class Instruments
{
    private readonly FlightModel _m;
    private readonly Combat _combat;
    private readonly Course _course;

    private static readonly Font Bold = new SystemFont { FontNames = new[] { "Consolas", "Malgun Gothic", "monospace" }, FontWeight = 700 };
    private static readonly Color Green = new("7dffa8"), White = new("ffffff"), Pale = new("cfe8dc"), Amber = new("ffd23f"),
        Red = new("ff5a4a"), Dark = new("03100c"), Dim = new("6fbf94");

    public Instruments(FlightModel model, Combat combat, Course course) => (_m, _combat, _course) = (model, combat, course);

    private float RingKm => System.Numerics.Vector3.Distance(_course.Target, _m.Position) / 1000;

    private float Pitch => MathF.Asin(Math.Clamp(_m.Forward.Y, -1f, 1f)) * 180 / MathF.PI;
    private float Bank => MathF.Atan2(-_m.Right.Y, _m.Up.Y);

    private static void Text(Control c, string text, float x, float y, int size, Color color, int align = 0)
    {
        if (size < 17) size = Mathf.RoundToInt(size * 1.2f);
        float width = Bold.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        if (align == 0) x -= width / 2; else if (align > 0) x -= width;
        c.DrawString(Bold, new Vector2(x, y), text, HorizontalAlignment.Left, -1, size, color);
    }

    private static void Box(Control c, float x, float y, float w, float h, Color stroke)
    {
        c.DrawRect(new Rect2(x, y, w, h), new Color(0, 0.03f, 0.02f, 0.82f));
        c.DrawRect(new Rect2(x, y, w, h), stroke, false, 2);
    }

    private static void Quad(Control c, float x0, float y0, float x1, float y1, Color top, Color bottom) =>
        c.DrawPolygon(new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) },
            new[] { top, top, bottom, bottom });

    // 하늘/땅과 피치 눈금. 바깥 부분은 부른 쪽에서 덮어 가린다.
    private void Horizon(Control c, float cx, float cy, float half, float ppd)
    {
        float pitch = Pitch, y = Math.Clamp(pitch * ppd, -half * 1.4f, half * 1.4f);
        Color skyTop = new("0a2b63"), skyLow = new("4aa3e8"), groundTop = new("9a6a35"), groundLow = new("2e1c0c");
        c.DrawSetTransform(new Vector2(cx, cy), -Bank, Vector2.One);
        Quad(c, -half * 3, y - half * 5, half * 3, y - half * 1.6f, skyTop, skyTop);
        Quad(c, -half * 3, y - half * 1.6f, half * 3, y, skyTop, skyLow);
        Quad(c, -half * 3, y, half * 3, y + half * 1.6f, groundTop, groundLow);
        Quad(c, -half * 3, y + half * 1.6f, half * 3, y + half * 5, groundLow, groundLow);
        c.DrawLine(new Vector2(-half * 3, y), new Vector2(half * 3, y), White, 2);
        for (int a = -90; a <= 90; a += 5)
        {
            float yy = (pitch - a) * ppd;
            if (a == 0 || MathF.Abs(yy) > half * 0.78f) continue;
            float w = half * (a % 10 != 0 ? 0.14f : 0.3f);
            c.DrawLine(new Vector2(-w, yy), new Vector2(w, yy), White, 2);
            if (a % 10 != 0) continue;
            Text(c, a.ToString(), -w - 14, yy + 4, 13, White);
            Text(c, a.ToString(), w + 14, yy + 4, 13, White);
        }
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private static void Bird(Control c, float cx, float cy, float w)
    {
        var points = new[]
        {
            new Vector2(cx - w, cy), new Vector2(cx - w * 0.34f, cy), new Vector2(cx, cy + w * 0.22f),
            new Vector2(cx + w * 0.34f, cy), new Vector2(cx + w, cy),
        };
        c.DrawPolyline(points, new Color(0, 0, 0), 8);
        c.DrawPolyline(points, Amber, 4);
    }

    private void BankScale(Control c, float cx, float cy, float r)
    {
        foreach (int a in new[] { -60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60 })
        {
            float t = Mathf.DegToRad(a) - MathF.PI / 2, length = a % 30 != 0 ? 6 : 11;
            var dir = new Vector2(MathF.Cos(t), MathF.Sin(t));
            var centre = new Vector2(cx, cy);
            c.DrawLine(centre + dir * r, centre + dir * (r + length), White, 2);
        }
        c.DrawSetTransform(new Vector2(cx, cy), -Bank, Vector2.One);
        c.DrawColoredPolygon(new[] { new Vector2(0, -r + 1), new Vector2(-7, -r + 14), new Vector2(7, -r + 14) }, Amber);
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private static void Tape(Control c, float x, float value, int step, float pxPerUnit, int side)
    {
        const float w = 62, top = 74, h = 236, mid = top + h / 2;
        c.DrawRect(new Rect2(x, top, w, h), new Color(0, 0.04f, 0.06f, 0.55f));
        float first = MathF.Floor(value / step - 8) * step;
        for (float v = first; v < value + step * 8; v += step)
        {
            float y = mid + (value - v) * pxPerUnit, edge = side < 0 ? x + w : x;
            if (y < top + 6 || y > top + h - 6) continue;
            c.DrawLine(new Vector2(edge, y), new Vector2(edge + side * 10, y), Pale, 2);
            if (v >= 0 && Mathf.RoundToInt(v / step) % 2 == 0) Text(c, v.ToString("0"), x + w / 2 - side * 4, y + 5, 14, Pale);
        }
        Box(c, x - 3, mid - 17, w + 6, 34, White);
        Text(c, value.ToString("0"), x + w / 2, mid + 10, 28, White);
    }

    private static void SoftKeys(Control c, float y, params string[] labels)
    {
        for (int i = 0; i < labels.Length; i++) Text(c, labels[i], 52 + i * 70, y, 13, i == 0 ? White : Dim);
    }

    private static void Gloss(Control c, float w, float h) =>
        c.DrawPolygon(new[] { new Vector2(0, 0), new Vector2(w * 0.72f, 0), new Vector2(0, h * 0.72f) },
            new[] { new Color(0.75f, 0.86f, 1, 0.13f), new Color(0.75f, 0.86f, 1, 0.02f), new Color(0.75f, 0.86f, 1, 0.02f) });

    public void Attitude(InstrumentScreen c)
    {
        c.DrawRect(new Rect2(0, 0, 384, 384), Dark);
        Horizon(c, 192, 192, 184, 4.6f);
        foreach (var r in new[] { new Rect2(0, 0, 384, 30), new Rect2(0, 354, 384, 30), new Rect2(0, 0, 8, 384), new Rect2(376, 0, 8, 384) })
            c.DrawRect(r, Dark);
        BankScale(c, 192, 192, 112);
        Bird(c, 192, 192, 56);
        Tape(c, 14, _m.Knots, 20, 1.9f, -1);
        Tape(c, 308, _m.Feet, 200, 0.19f, 1);
        Box(c, 156, 34, 72, 28, White);
        Text(c, $"{Mathf.RoundToInt(_m.Heading) % 360:000}", 192, 55, 21, White);
        Text(c, "KT", 45, 66, 14, Green);
        Text(c, "FT", 339, 66, 14, Green);
        Box(c, 14, 318, 104, 30, Dim);
        Text(c, $"G {_m.GLoad:0.0}", 66, 340, 19, Green);
        Box(c, 266, 318, 104, 30, Dim);
        Text(c, $"α {Mathf.RadToDeg(_m.Alpha):0}°", 318, 340, 19, Green);
        if (_m.Stalled) { Box(c, 130, 250, 124, 34, Red); Text(c, "STALL", 192, 275, 24, Red); }
        SoftKeys(c, 21, "PFD", "HSD", "SMS", "TEST", "MENU");
        SoftKeys(c, 374, "DECL", "BARO", "RALT", "SWAP", "CNI");
        Gloss(c, 384, 384);
    }

    public void Navigation(InstrumentScreen c)
    {
        const float cx = 192, cy = 210, radius = 142, scale = radius / 4500;
        var centre = new Vector2(cx, cy);
        float heading = Mathf.DegToRad(_m.Heading), cos = MathF.Cos(heading), sin = MathF.Sin(heading);
        Vector2 Map(float x, float z)
        {
            float dx = x - _m.Position.X, dz = z - _m.Position.Z;
            return new Vector2(cx + (dx * cos + dz * sin) * scale, cy + (-dx * sin + dz * cos) * scale);
        }
        void Path(IEnumerable<Vector2> points, Color color, float width)
        {
            Vector2? last = null;
            foreach (var p in points)
            {
                bool inside = p.DistanceTo(centre) <= radius;
                if (inside && last is Vector2 from) c.DrawLine(from, p, color, width);
                last = inside ? p : null;
            }
        }

        c.DrawRect(new Rect2(0, 0, 384, 384), Dark);
        var ringColor = new Color("1d5c46");
        c.DrawArc(centre, radius / 3, 0, Mathf.Tau, 64, ringColor, 1.5f);
        c.DrawArc(centre, radius * 2 / 3, 0, Mathf.Tau, 64, ringColor, 1.5f);
        c.DrawArc(centre, radius, 0, Mathf.Tau, 96, new Color("9fd8c0"), 2);
        for (int a = 0; a < 360; a += 10)
        {
            float t = Mathf.DegToRad(a - _m.Heading) - MathF.PI / 2;
            var dir = new Vector2(MathF.Cos(t), MathF.Sin(t));
            c.DrawLine(centre + dir * radius, centre + dir * (radius - (a % 30 != 0 ? 5 : 10)), new Color("9fd8c0"), 2);
            if (a % 30 != 0) continue;
            string label = a switch { 0 => "N", 90 => "E", 180 => "S", 270 => "W", _ => (a / 10).ToString() };
            var at = centre + dir * (radius - 23);
            Text(c, label, at.X, at.Y + 6, a % 90 != 0 ? 14 : 18, a % 90 != 0 ? new Color("7fb8a0") : White);
        }

        var coast = new List<Vector2>();
        for (float z = _m.Position.Z - 7000; z <= _m.Position.Z + 7000; z += 200) coast.Add(Map(Land.Coast(z), z));
        Path(coast, new Color("6fd6ff"), 2);
        var runway = new List<Vector2>();
        for (int i = 0; i <= 24; i++) runway.Add(Map(0, -Land.RunwayLength / 2 + Land.RunwayLength * i / 24));
        Path(runway, White, 6);

        var yellow = new Color("c9a44e");
        for (int i = 0; i < Course.Rings.Length; i++)
        {
            var p = Map(Course.Rings[i].X, Course.Rings[i].Z);
            var q = Map(Course.Rings[(i + 1) % Course.Rings.Length].X, Course.Rings[(i + 1) % Course.Rings.Length].Z);
            if (p.DistanceTo(centre) <= radius && q.DistanceTo(centre) <= radius) c.DrawDashedLine(p, q, yellow, 1.5f, 7);
        }
        for (int i = 0; i < Course.Rings.Length; i++)
        {
            var p = Map(Course.Rings[i].X, Course.Rings[i].Z);
            bool current = i == _course.Next;
            if (p.DistanceTo(centre) > radius)
            {
                if (!current) continue;
                p = centre + (p - centre).Normalized() * radius;
            }
            var colour = current ? Amber : i < _course.Next ? new Color("35d07f") : new Color("b89a58");
            c.DrawCircle(p, 11, current ? Amber : Dark);
            c.DrawArc(p, 11, 0, Mathf.Tau, 24, colour, 2.5f);
            Text(c, $"{i + 1}", p.X, p.Y + 5, 14, current ? new Color("201400") : colour);
        }
        for (int i = 0; i < _combat.Drones.Length; i++)
        {
            var d = _combat.Drones[i];
            var p = Map(d.Position.X, d.Position.Z);
            if (!d.Alive || p.DistanceTo(centre) > radius) continue;
            if (d.Ground) c.DrawRect(new Rect2(p.X - 7, p.Y - 7, 14, 14), Amber);
            else c.DrawColoredPolygon(new[] { p + new Vector2(0, -9), p + new Vector2(9, 7), p + new Vector2(-9, 7) }, Red);
            if (i == _combat.Selected) c.DrawRect(new Rect2(p.X - 13, p.Y - 13, 26, 24), White, false, 2);
        }
        c.DrawColoredPolygon(new[] { new Vector2(cx, cy - 17), new Vector2(cx + 11, cy + 13), new Vector2(cx, cy + 7), new Vector2(cx - 11, cy + 13) }, White);
        Box(c, 156, 36, 72, 26, White);
        Text(c, $"{Mathf.RoundToInt(_m.Heading) % 360:000}", 192, 56, 20, White);
        Text(c, "RNG 4.5", 16, 52, 14, Green, -1);
        Text(c, _course.Done ? "--" : $"{RingKm:0.0} KM", 368, 52, 16, Amber, 1);
        SoftKeys(c, 21, "HSD", "PFD", "NAV", "ZOOM", "MENU");
        SoftKeys(c, 374, "DEP", "MSG", "STPT", "SWAP", "DCLT");
        Gloss(c, 384, 384);
    }

    public void Standby(InstrumentScreen c)
    {
        c.DrawRect(new Rect2(0, 0, 192, 192), new Color(0, 0, 0));
        Horizon(c, 96, 96, 100, 2.8f);
        c.DrawArc(new Vector2(96, 96), 120, 0, Mathf.Tau, 96, new Color(0, 0, 0), 48);   // 원 바깥 가리기
        BankScale(c, 96, 96, 76);
        Bird(c, 96, 96, 40);
        Gloss(c, 192, 192);
    }

    public void Engine(InstrumentScreen c)
    {
        c.DrawRect(new Rect2(0, 0, 256, 196), new Color("040d16"));
        const float start = MathF.PI * 0.8f, span = MathF.PI * 1.4f;
        bool afterburner = _m.Throttle > 0.9f;
        var centre = new Vector2(84, 90);
        void Arc(float from, float to, Color color) => c.DrawArc(centre, 62, start + span * from, start + span * to, 64, color, 12);
        Arc(0, 1, new Color("14304a"));
        Arc(0.9f, 1, new Color("5a2a10"));
        var bar = afterburner ? new Color("ff8a2a") : new Color("39d98a");
        if (_m.Throttle > 0.005f) Arc(0, _m.Throttle, bar);
        Text(c, $"{_m.Throttle * 100:0}", 84, 98, 34, White);
        Text(c, "ENG %", 84, 124, 14, new Color("7fc4f0"));
        var rows = new (string Label, bool On, Color Color)[]
        {
            ("AB", afterburner, new Color("ff8a2a")),
            ("GEAR", _m.Gear, new Color("39d98a")),
            (_m.OnGround ? "BRAKE" : "SPDBRK", _m.Brake, Amber),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            float y = 22 + i * 52;
            c.DrawRect(new Rect2(160, y, 84, 36), rows[i].On ? rows[i].Color : new Color("0c1c2a"));
            Text(c, rows[i].Label, 202, y + 25, 18, rows[i].On ? new Color("06140e") : new Color("3d5a72"));
        }
        Text(c, "THROTTLE", 12, 182, 13, new Color("7fc4f0"), -1);
        c.DrawRect(new Rect2(100, 171, 144, 12), new Color("14304a"));
        c.DrawRect(new Rect2(100, 171, 144 * _m.Throttle, 12), bar);
        Gloss(c, 256, 196);
    }

    public void UpFront(InstrumentScreen c)
    {
        var light = new Color("9dffb4");
        c.DrawRect(new Rect2(0, 0, 400, 120), new Color("061a0a"));
        Text(c, _course.Done ? "COURSE CLEAR" : $"STPT {_course.Next + 1}/{Course.Rings.Length}   {RingKm:0.0}KM", 200, 48, 34, light);
        Text(c, $"MSL {_combat.Ammo}   SCORE {_course.Score(_combat.AirKills, _combat.GroundKills)}", 200, 98, 30, light);
        Gloss(c, 400, 120);
    }
}
