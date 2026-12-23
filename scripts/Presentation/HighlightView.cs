using Godot;
using SubTerra.Core.Board;

namespace SubTerra.Presentation;

/// <summary>
/// The thin layer of light over the board that says what a click would do. It knows
/// nothing about the rules — <see cref="SubTerra.Core.Game.GameState"/> is asked what
/// is legal, and this only paints the answer.
/// </summary>
public partial class HighlightView : Node3D
{
    /// <summary>What clicking a cell would mean.</summary>
    public enum Hint
    {
        /// <summary>Walk onto a tile that is already there.</summary>
        Step,

        /// <summary>Lay a tile where there is nothing yet.</summary>
        Unknown,

        /// <summary>Dig the rock out.</summary>
        Rubble,

        /// <summary>An answer the game is waiting for.</summary>
        Choice,

        /// <summary>Someone a heal would reach.</summary>
        Ally,

        /// <summary>Enemies an ability would strike.</summary>
        Enemy,
    }

    /// <summary>Just above the floor, when standing on it.</summary>
    private const float OnTheFloor = 0.05f;

    /// <summary>From above, over the broken walls: a frame round the whole cell, which
    /// nothing on the tile can hide.</summary>
    private const float OverTheWalls = Temple.WallTop + 0.1f;

    private readonly Dictionary<(Hint, bool), Material> _lights = [];

    private static readonly QuadMesh Patch = new()
    {
        Size = new Vector2(BoardView.TileSize, BoardView.TileSize),
        Orientation = PlaneMesh.OrientationEnum.Y,
    };

    public void Render(IReadOnlyDictionary<Cell, Hint> hints, Cell? hovered, bool inside)
    {
        foreach (var child in GetChildren())
        {
            child.QueueFree();
        }

        foreach (var (cell, hint) in hints)
        {
            AddPatch(cell, hint, lit: cell == hovered, inside);
        }
    }

    private void AddPatch(Cell cell, Hint hint, bool lit, bool inside)
    {
        var colour = hint switch
        {
            Hint.Unknown => Palette.Unknown,
            Hint.Rubble => Palette.Rubble,
            Hint.Choice => Palette.Choice,
            Hint.Ally => Palette.Support,
            Hint.Enemy => Palette.Combat,
            _ => Palette.Step,
        };

        AddChild(new MeshInstance3D
        {
            Name = $"Hint_{cell.Column}_{cell.Row}",
            Mesh = Patch,
            Position = BoardView.ToWorld(cell) + new Vector3(0f, inside ? OnTheFloor : OverTheWalls, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = LightFor(hint, colour, lit),
        });
    }

    private Material LightFor(Hint hint, Color colour, bool lit)
    {
        if (!_lights.TryGetValue((hint, lit), out var light))
        {
            var made = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/hint.gdshader") };
            made.SetShaderParameter("tint", colour);
            made.SetShaderParameter("lit", lit ? 1f : 0f);
            _lights[(hint, lit)] = light = made;
        }

        return light;
    }
}
