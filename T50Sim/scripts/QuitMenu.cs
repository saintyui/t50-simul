using Godot;

namespace T50Sim;

// 오른쪽 위 종료 버튼과 확인 창. 버튼은 키보드 초점을 받지 않아 조작키와 겹치지 않는다.
public partial class QuitMenu : Control
{
    private Control _dialog = null!;

    public bool IsOpen => _dialog.Visible;
    public void Open() => _dialog.Visible = true;
    public void Close() => _dialog.Visible = false;
    public void Quit() => GetTree().Quit();

    private static Button MakeButton(string text, System.Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(100, 34) };
        button.Pressed += pressed;
        return button;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var corner = MakeButton("종료 (Esc)", Open);
        corner.AnchorLeft = corner.AnchorRight = 1;
        corner.OffsetLeft = -126; corner.OffsetRight = -16;
        corner.OffsetTop = 16; corner.OffsetBottom = 50;
        AddChild(corner);

        // 화면을 어둡게 덮고 가운데에 확인 창을 둔다
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.55f), Visible = false };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _dialog = shade;

        var centre = new CenterContainer();
        shade.AddChild(centre);
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer();
        centre.AddChild(panel);
        var margin = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 24);
        panel.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 18);
        margin.AddChild(column);
        column.AddChild(new Label { Text = "게임을 종료할까요?", HorizontalAlignment = HorizontalAlignment.Center });
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        column.AddChild(row);
        row.AddChild(MakeButton("종료 (Y)", Quit));
        row.AddChild(MakeButton("계속 (Esc)", Close));
    }
}
