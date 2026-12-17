using System;
using Godot;

namespace T50Sim;

// 비행 상태를 보고 효과음을 낸다
public partial class SoundSystem : Node
{
    public FlightModel Model = null!;
    public Combat Combat = null!;
    public Course Course = null!;
    public bool Muted;

    private AudioStreamPlayer _engine = null!, _burner = null!, _wind = null!, _seek = null!, _lock = null!, _stall = null!, _gun = null!,
        _launch = null!, _boom = null!, _chime = null!, _fanfare = null!;
    private int _missiles, _ring;
    private bool _crashed, _complete;

    private static AudioStreamWav Stream(float[] samples, bool loop)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)(Math.Clamp(samples[i], -1, 1) * 32767);
            bytes[i * 2] = (byte)v;
            bytes[i * 2 + 1] = (byte)(v >> 8);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Synth.Rate, Data = bytes,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = samples.Length,
        };
    }

    private AudioStreamPlayer Add(float[] samples, bool loop, int voices = 1)
    {
        var player = new AudioStreamPlayer { Stream = Stream(samples, loop), MaxPolyphony = voices };
        AddChild(player);
        return player;
    }

    public override void _Ready()
    {
        _engine = Add(Synth.Engine(), true);
        _burner = Add(Synth.Afterburner(), true);
        _wind = Add(Synth.Wind(), true);
        _seek = Add(Synth.Seek(), true);
        _lock = Add(Synth.Locked(), true);
        _stall = Add(Synth.Stall(), true);
        _gun = Add(Synth.Gun(), true);
        _launch = Add(Synth.Launch(), false, 4);
        _boom = Add(Synth.Explosion(), false, 4);
        _chime = Add(Synth.Chime(), false);
        _fanfare = Add(Synth.Fanfare(), false);
    }

    private static void Hold(AudioStreamPlayer player, float volume, float pitch = 1)
    {
        if (volume < 0.005f) { if (player.Playing) player.Stop(); return; }
        player.VolumeDb = Mathf.LinearToDb(volume);
        player.PitchScale = pitch;
        if (!player.Playing) player.Play();
    }

    private static void Once(AudioStreamPlayer player, float volume)
    {
        player.VolumeDb = Mathf.LinearToDb(volume);
        player.Play();
    }

    public void Reset()
    {
        _missiles = _ring = 0;
        _crashed = _complete = false;
        foreach (var p in new[] { _launch, _boom, _chime, _fanfare }) p.Stop();
    }

    // CombatView가 폭발 목록을 비우기 전에 불러야 한다
    public void Sync(bool paused, bool inCockpit)
    {
        bool silent = paused || Muted;
        foreach (var p in new[] { _launch, _boom, _chime, _fanfare }) p.StreamPaused = silent;
        float inside = inCockpit ? 0.55f : 1;
        bool flying = !silent && !Model.Crashed;
        float speed = Model.Velocity.Length();

        Hold(_engine, flying ? (0.18f + 0.3f * Model.Throttle) * inside : 0, 0.65f + 0.6f * Model.Throttle);
        Hold(_burner, flying && Model.Throttle > 0.9f ? 0.6f * inside : 0);
        Hold(_wind, flying ? Math.Clamp((speed - 40) / 300, 0, 1) * 0.45f * inside : 0, 0.8f + speed / 600);
        bool locking = flying && Combat.LockTimer > 0 && Combat.Target.Alive;
        Hold(_seek, locking && !Combat.Locked ? 0.3f : 0);
        Hold(_lock, locking && Combat.Locked ? 0.25f : 0);
        Hold(_stall, flying && Model.Stalled ? 0.3f : 0);

        Hold(_gun, flying && Combat.Firing ? 0.6f : 0);

        if (Combat.Missiles.Count > _missiles && !Muted) Once(_launch, 0.7f);
        _missiles = Combat.Missiles.Count;
        foreach (var boom in Combat.Booms)
        {
            float distance = System.Numerics.Vector3.Distance(boom.Position, Model.Position);
            if (!Muted) Once(_boom, Math.Clamp(boom.Size * 250 / (250 + distance), 0.08f, 1));
        }
        if (Course.Next > _ring && !Muted) Once(_chime, 0.6f);
        _ring = Course.Next;
        if (Course.Complete && !_complete && !Muted) Once(_fanfare, 0.7f);
        _complete = Course.Complete;
        if (Model.Crashed && !_crashed && !Muted) Once(_boom, 1);
        _crashed = Model.Crashed;
    }
}
