using Godot;

namespace SubTerra.Presentation;

/// <summary>A light that burns rather than shines: its strength wanders round
/// <see cref="Steady"/>, each one to its own rhythm.</summary>
public partial class Flicker : OmniLight3D
{
    public float Steady { get; set; } = 1f;

    /// <summary>Turned up or down as a whole, by whoever hangs it.</summary>
    public float Strength { get; set; } = 1f;

    private readonly float _phase = GD.Randf() * 100f;

    public override void _Process(double delta)
    {
        var t = Time.GetTicksMsec() / 1000f + _phase;
        LightEnergy = Steady * Strength * (1f + 0.07f * Mathf.Sin(t * 7.3f) + 0.05f * Mathf.Sin(t * 12.7f + 1.3f) + 0.04f * Mathf.Sin(t * 3.1f));
    }
}
