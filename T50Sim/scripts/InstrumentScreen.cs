using System;
using Godot;

namespace T50Sim;

// 계기판 화면 하나를 그리는 2D 캔버스. 그림 함수는 Instruments에 있다.
public partial class InstrumentScreen : Control
{
    public Action<InstrumentScreen>? Painter;
    public override void _Draw() => Painter?.Invoke(this);
}
