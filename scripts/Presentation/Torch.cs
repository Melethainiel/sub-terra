using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// A torch on a wall. It hangs at the height of a hand when one walks the galleries, and
/// lower when the vaults are lifted off, so that it still shows above the broken walls.
/// </summary>
public partial class Torch : Node3D
{
    public Vector3 FromAbove { get; set; }

    public Vector3 FromInside { get; set; }

    /// <summary>Burns lower once it is a step away instead of a table's length.</summary>
    private const float InsideStrength = 0.5f;

    public void Hang(bool inside)
    {
        Position = inside ? FromInside : FromAbove;

        foreach (var light in GetChildren().OfType<Flicker>())
        {
            light.Strength = inside ? InsideStrength : 1f;
        }
    }
}
