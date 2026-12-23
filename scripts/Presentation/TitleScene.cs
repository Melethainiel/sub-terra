using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// What stands behind the accueil: the temple itself as a game finds it, a few of the
/// Explorers round their fire, and the Guardian coming up out of the lava behind them. The
/// very pieces and the very light of the table — nothing here is a picture of the game.
/// </summary>
public partial class TitleScene : Node3D
{
    private Camera3D _camera = null!;

    private Node3D _guardian = null!;

    private float _time;

    private const float GuardianSize = 4.4f;

    /// <summary>Waist-deep in the lake, behind the temple.</summary>
    private static readonly Vector3 GuardianAt = new(1.2f, -5.2f, -10.5f);

    /// <summary>Who has come tonight, where they stand and which way they face.</summary>
    private static readonly (string Figure, Vector3 At, float Turn)[] Party =
    [
        ("archeologue", new Vector3(0.05f, 0f, 0.55f), 12f),
        ("combattante", new Vector3(0.95f, 0f, 0.25f), -14f),
        ("contremaitre", new Vector3(-0.95f, 0f, -0.1f), 26f),
        ("guerisseuse", new Vector3(-0.3f, 0f, -0.45f), 18f),
        ("guide", new Vector3(0.5f, 0f, -0.55f), -6f),
    ];

    public override void _Ready()
    {
        Atmosphere.In(this);
        AddChild(Temple.Lake());

        var game = GameState.NewGame(ExplorerRoster.All.Take(3), seed: 7);
        var board = new BoardView { Name = "BoardView" };
        AddChild(board);
        board.Render(game.Board);

        var middle = BoardView.ToWorld(game.Explorers[0].Cell);

        foreach (var (at, (figure, offset, turn)) in Party.Select((who, seat) => (seat, who)))
        {
            var stand = Miniature.Stand($"res://resources/models/figures/{figure}.glb", Miniature.ExplorerBase, Palette.SeatColor(at), Palette.SeatColor(at));
            stand.Position = middle + offset;
            stand.RotationDegrees = new Vector3(0f, turn, 0f);
            AddChild(stand);
        }

        _guardian = Miniature.Piece(TokenView.GuardianFigure);
        _guardian.Scale = Vector3.One * GuardianSize;
        _guardian.Position = middle + GuardianAt;
        _guardian.RotationDegrees = new Vector3(0f, -14f, 0f);
        AddChild(_guardian);

        // The lake lights it from below, the way one lights a monster.
        AddChild(new OmniLight3D
        {
            Position = _guardian.Position + new Vector3(-1.5f, 1.6f, 4.2f),
            LightColor = Palette.LavaGlow,
            LightEnergy = 7f,
            OmniRange = 11f,
        });
        AddChild(new OmniLight3D
        {
            Position = _guardian.Position + new Vector3(4f, 9f, -2.5f),
            LightColor = Palette.Guardian,
            LightEnergy = 9f,
            OmniRange = 9f,
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-48f, 24f, 0f),
            LightColor = new Color(1f, 0.88f, 0.78f),
            LightEnergy = 0.75f,
            ShadowEnabled = true,
        });

        _camera = new Camera3D { Fov = 38f, Current = true };
        AddChild(_camera);
        _middle = middle;
        Sway();
    }

    private Vector3 _middle;

    public override void _Process(double delta)
    {
        _time += (float)delta;
        Sway();
    }

    /// <summary>The camera breathes, and so does what waits behind.</summary>
    private void Sway()
    {
        var drift = new Vector3(Mathf.Sin(_time * 0.21f) * 0.35f, Mathf.Sin(_time * 0.17f + 1f) * 0.12f, 0f);
        _camera.LookAtFromPosition(_middle + new Vector3(-0.9f, 2.9f, 8.2f) + drift, _middle + new Vector3(-1.75f, 1.35f, -0.6f), Vector3.Up);
        _guardian.Position = _guardian.Position with { Y = GuardianAt.Y + Mathf.Sin(_time * 0.6f) * 0.12f };
    }
}
