using Godot;

namespace T50Sim;

// 초록색 계기 표시
public partial class Hud : Control
{
    public FlightModel Model = null!;
    public bool Paused, InCockpit;

    private static readonly Color Green = new("a6ffbf"), Amber = new("ffc14d"), Red = new("ff6b5e"), Shadow = new(0, 0.08f, 0.03f, 0.85f);
    private readonly Font _font = new SystemFont { FontNames = new[] { "Consolas", "Malgun Gothic", "monospace" }, FontWeight = 700 };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private void Text(string text, float x, float y, int size = 18, Color? color = null, bool centre = false)
    {
        var at = new Vector2(x, y);
        if (centre) at.X -= _font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X / 2;
        DrawStringOutline(_font, at, text, HorizontalAlignment.Left, -1, size, 4, Shadow);
        DrawString(_font, at, text, HorizontalAlignment.Left, -1, size, color ?? Green);
    }

    public override void _Draw()
    {
        if (Model == null) return;
        Vector2 size = GetViewportRect().Size;
        float cx = size.X / 2, cy = size.Y / 2;

        if (InCockpit) { Messages(cx, cy); return; }
        Text($"{Mathf.RoundToInt(Model.Heading) % 360:000}", cx, 44, 22, centre: true);
        Box(cx - 340, cy - 40, "SPD kt", $"{Model.Knots:0}");
        Box(cx + 250, cy - 40, "ALT ft", $"{Model.Feet:0}");

        float x = size.X - 180, y = size.Y - 140;
        Text($"THR  {Model.Throttle * 100:0}%{(Model.Throttle > 0.9f ? " AB" : "")}", x, y, color: Model.Throttle > 0.9f ? Amber : Green);
        Text($"G    {Model.GLoad:0.0}", x, y + 24);
        Text($"AOA  {Mathf.RadToDeg(Model.Alpha):0}°", x, y + 48);
        Text($"GEAR {(Model.Gear ? "DOWN" : "UP")}", x, y + 72);
        Text($"BRK  {(Model.Brake ? "ON" : "--")}", x, y + 96, color: Model.Brake ? Amber : Green);

        Text("W/S 추력  ↑↓ 기수  ←→ 선회  Q/E 러더  G 기어  B 브레이크", 20, size.Y - 38, 14);
        Text("F/Enter 미사일  Z 기총  X 표적  C 시점  V 정면  R 활주로  T 공중  P 정지  M 소리  Esc 종료", 20, size.Y - 20, 14);

        Messages(cx, cy);
    }

    private void Messages(float cx, float cy)
    {
        if (Model.Crashed)
        {
            Text("추락", cx, cy - 60, 40, Red, true);
            Text(Model.CrashReason, cx, cy - 22, 20, centre: true);
            Text("R 활주로에서 다시 · T 공중에서 다시", cx, cy + 10, 18, centre: true);
        }
        else if (Paused) Text("일시정지 (P)", cx, cy - 60, 28, Amber, true);
        else if (Model.Stalled) Text("실속 경고 STALL", cx, cy - 140, 24, Red, true);
    }

    private void Box(float x, float y, string label, string value)
    {
        DrawRect(new Rect2(x, y, 90, 30), Green, false, 1.5f);
        Text(label, x, y - 6, 13);
        Text(value, x + 45, y + 22, 20, centre: true);
    }
}
