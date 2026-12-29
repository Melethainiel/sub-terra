using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Game;
using SubTerra.Core.Tiles;

namespace SubTerra.Presentation;

/// <summary>
/// Draws a <see cref="TempleBoard"/> by instantiating one scene per printed tile from
/// <c>scenes/board/</c>. This is the only place that knows how a <see cref="Cell"/>
/// maps to world space — the rules engine never deals in metres.
/// </summary>
/// <remarks>
/// A tile is a piece of card: its passage is carved in, not assembled. Each scene
/// holds the exact geometry of one kind-and-shape pair, and the view only lays it
/// down and turns it — nothing here builds or hides walls.
/// </remarks>
public partial class BoardView : Node3D
{
    /// <summary>Edge length of one tile, in metres. Must match the tile scenes.</summary>
    public const float TileSize = 3f;

    /// <summary>
    /// One quarter turn of a tile. Negative because the model turns a tile clockwise
    /// on the table — north becomes east — while Godot's Y rotation is anticlockwise.
    /// Not private: the FPS camera turns to face a <see cref="Direction"/> by the same
    /// convention, so a carved passage and the way it looks down it agree.
    /// </summary>
    internal const float QuarterTurnDegrees = -90f;

    private const string TileScenePath = "res://scenes/board/Tile{0}_{1}.tscn";

    private const int RubblePieces = 4;

    /// <summary>The broken rock the scatter and the breaches are made of
    /// (tools/blender/props.py), about this wide before scaling.</summary>
    private static readonly Lazy<Mesh[]> RockChunks = new(() =>
        [.. Enumerable.Range(0, 3).Select(i => GD.Load<Mesh>($"res://resources/models/props/rock_chunk_{i}.obj"))]);

    private const float RockChunkSize = 0.55f;

    private const float RubbleMinSize = 0.09f;

    private const float RubbleMaxSize = 0.24f;

    private readonly Dictionary<(TileKind Kind, TileShape Shape), PackedScene?> _scenes = [];

    /// <summary>Whether the vaults are on, for someone walking inside, or lifted off for
    /// the view from above.</summary>
    private bool _roofed;

    /// <summary>The tiles drawn by the last <see cref="Render"/>, by cell. Names cannot
    /// be trusted for this: last render's nodes are still in the tree until the frame
    /// ends, and Godot renames a newcomer that would clash with one of them.</summary>
    private readonly Dictionary<Cell, Node3D> _tileNodes = [];

    /// <summary>What each tile on the table was drawn from. One that has not changed is
    /// left alone by the next <see cref="Render"/>: its fire goes on burning, and the
    /// light bouncing round it does not have to be worked out again.</summary>
    private readonly Dictionary<Cell, Look> _looks = [];

    private sealed record Look(PlacedTile Tile, bool Buried, int Keys, int Unopened, int Breached, bool Flooded);

    /// <summary>The lava standing in the tile on <paramref name="cell"/>, if it went under.</summary>
    public Node3D? FloodNode(Cell cell) => TileNode(cell)?.GetNodeOrNull<Node3D>("Flood");

    /// <summary>The node drawing the tile on <paramref name="cell"/>, if there is one.</summary>
    public Node3D? TileNode(Cell cell) => _tileNodes.GetValueOrDefault(cell);

    public static Vector3 ToWorld(Cell cell) => new(cell.Column * TileSize, 0f, cell.Row * TileSize);

    /// <summary>Lifts the vaults off, or puts them back.</summary>
    public void ShowVaults(bool roofed)
    {
        if (_roofed == roofed)
        {
            return;
        }

        _roofed = roofed;

        foreach (var tile in _tileNodes.Values)
        {
            Roof(tile);
        }
    }

    private void Roof(Node3D tile)
    {
        foreach (var part in tile.GetNode("Cave").FindChildren("Vault", owned: false).OfType<Node3D>())
        {
            part.Visible = _roofed;
        }

        foreach (var child in tile.GetChildren())
        {
            switch (child)
            {
                case Torch torch:
                    torch.Hang(_roofed);
                    break;

                case MeshInstance3D dark when dark.Name.ToString().StartsWith("Unknown"):
                    dark.Visible = _roofed;
                    break;
            }
        }
    }

    /// <summary>Brings the table in line with the board, redrawing only what changed.</summary>
    /// <param name="pending">
    /// A tile that is not on the table yet — the orientation currently being weighed
    /// up for a tile just out of the bag. It is drawn like any other, because that is
    /// the whole point: the choice is made by looking at the temple, not at a label.
    /// </param>
    /// <param name="justHappened">
    /// What the command just settled did, if anything — passed on only to the tile
    /// whose cell an event names, so a spike trap can jab or a ruin can come down
    /// once, right when it happens, instead of on every redraw of the board.
    /// </param>
    /// <param name="rubble">
    /// Every cell currently buried, straight from <c>GameState.Rubble</c> — a Ruins
    /// tile checks itself against this on every redraw, not just the one where it
    /// changes, so it still matches the board after a redraw that is about someone
    /// else's turn entirely.
    /// </param>
    /// <param name="flooded">Every cell the lava has taken, straight from
    /// <c>GameState.Flooded</c>.</param>
    public void Render(
        TempleBoard board,
        (Cell Cell, PlacedTile Tile)? pending = null,
        IReadOnlyList<GameEvent>? justHappened = null,
        IReadOnlySet<Cell>? rubble = null,
        (Cell Hall, int Keys)? sanctuary = null,
        IReadOnlySet<Cell>? flooded = null)
    {
        foreach (var breach in GetChildren().Where(child => !_tileNodes.ContainsValue((Node3D)child)))
        {
            breach.QueueFree();
        }

        var laid = board.Tiles.ToDictionary(entry => entry.Key, entry => entry.Value);

        if (pending is { } weighed)
        {
            laid[weighed.Cell] = weighed.Tile;
        }

        foreach (var gone in _tileNodes.Keys.Where(cell => !laid.ContainsKey(cell)).ToList())
        {
            Remove(gone);
        }

        foreach (var (cell, tile) in laid)
        {
            var look = new Look(
                tile,
                rubble?.Contains(cell) ?? false,
                sanctuary is { } lit && lit.Hall == cell ? lit.Keys : 0,
                Unopened(cell, tile, laid, board.Demolished),
                Breached(cell, tile, board.Demolished),
                flooded?.Contains(cell) ?? false);

            // Something happening here starts from a fresh tile, whatever the last one was
            // in the middle of.
            if (_looks.GetValueOrDefault(cell) == look && justHappened?.Any(e => CellOf(e) == cell) != true)
            {
                continue;
            }

            Remove(cell);
            AddTile(cell, look, justHappened);
        }

        foreach (var edge in board.Demolished)
        {
            AddBreach(edge, board);
        }
    }

    /// <summary>Lays one tile down by itself, no board behind it — for the dev tools that
    /// look at the tiles one by one.</summary>
    internal Node3D Lay(Cell cell, PlacedTile tile, bool buried = false, int keys = 0, IReadOnlyCollection<CellEdge>? demolished = null)
    {
        AddTile(cell, new Look(tile, buried, keys, Unopened(cell, tile, [], demolished ?? []), Breached(cell, tile, demolished ?? []), Flooded: false), justHappened: null);
        return _tileNodes[cell];
    }

    private void Remove(Cell cell)
    {
        if (_tileNodes.Remove(cell, out var node))
        {
            node.QueueFree();
        }

        _looks.Remove(cell);
    }

    /// <summary>The open sides of a tile that lead nowhere yet, one bit each.</summary>
    private static int Unopened(Cell cell, PlacedTile tile, Dictionary<Cell, PlacedTile> laid, IReadOnlyCollection<CellEdge> demolished) =>
        DirectionExtensions.All
            .Where(side => (tile.IsOpen(side) || demolished.Contains(new CellEdge(cell, cell.Neighbour(side)))) && !laid.ContainsKey(cell.Neighbour(side)))
            .Sum(side => 1 << (int)side);

    /// <summary>The walls of a tile that a Demolition has brought down, one bit each.</summary>
    private static int Breached(Cell cell, PlacedTile tile, IReadOnlyCollection<CellEdge> demolished) =>
        DirectionExtensions.All
            .Where(side => !tile.IsOpen(side) && demolished.Contains(new CellEdge(cell, cell.Neighbour(side))))
            .Sum(side => 1 << (int)side);

    /// <summary>Which way a side lies, in the world.</summary>
    private static Vector3 Toward(Direction side) => ToWorld(new Cell(0, 0).Neighbour(side)).Normalized();

    /// <summary>The Keys laid in the Sanctuary, each standing on top of its lock pillar.</summary>
    private static void SetKeys(Node3D hall, int keys)
    {
        for (var slot = 0; slot < keys; slot++)
        {
            if (hall.GetNodeOrNull<Node3D>($"KeySlot_{slot}") is not { } pillar)
            {
                continue;
            }

            var key = Miniature.Piece(Miniature.Key);
            key.Scale = Vector3.One * 1.4f;
            key.Position = new Vector3(0f, 0.97f, 0f);
            pillar.AddChild(key);
        }
    }

    /// <summary>
    /// Where the Sapeur knocked a wall down. The rock is carved in one piece and cannot
    /// be opened after the fact, so the breach is marked instead: broken stone and a
    /// line of light across the join, the Démolition marker lying beside it.
    /// </summary>
    private void AddBreach(CellEdge edge, TempleBoard board)
    {
        var middle = (ToWorld(edge.Low) + ToWorld(edge.High)) / 2f;
        var along = (ToWorld(edge.High) - ToWorld(edge.Low)).Normalized();
        var across = along.Cross(Vector3.Up);
        // Towards the side that has a floor.
        var inside = board.IsOccupied(edge.Low) ? -along : along;
        var breach = new Node3D { Name = $"Breach_{edge}", Position = middle };

        // What is left of the wall: the big pieces against the sides of the hole, the small
        // ones where people walk.
        for (var i = 0; i < 14; i++)
        {
            var beside = i % 2 == 0 ? 1f : -1f;
            var lying = i < 8;
            var size = lying ? 0.42f + 0.07f * (i % 4) : 0.13f + 0.03f * (i % 3);
            breach.AddChild(new MeshInstance3D
            {
                Mesh = RockChunks.Value[i % RockChunks.Value.Length],
                MaterialOverride = Temple.Rubble,
                Scale = Vector3.One * (size / RockChunkSize),
                Position = lying
                    ? across * beside * (0.64f + 0.06f * (i % 3)) + inside * (0.12f + 0.17f * (i / 2))
                    : across * beside * (0.12f + 0.07f * (i - 8)) + inside * (0.1f + 0.2f * (i - 8)),
                RotationDegrees = new Vector3(0f, i * 73f, 0f),
            });
        }

        // The Démolition marker lies on the floor just inside the tile it was laid from.
        var marker = Miniature.Piece(Miniature.DemolitionMarker);
        marker.Scale = Vector3.One * 1.3f;
        marker.Position = inside * 0.45f + across * 0.35f;
        breach.AddChild(marker);

        breach.AddChild(new OmniLight3D
        {
            Position = new Vector3(0f, 0.9f, 0f),
            LightColor = Palette.Key,
            LightEnergy = 1.6f,
            OmniRange = 2.5f,
        });

        AddChild(breach);
    }

    /// <summary>The Contremaître's Consolidation marker, laid in the middle of the floor.</summary>
    private static void AddConsolidationMarker(Node3D tileNode)
    {
        var marker = Miniature.Piece(Miniature.ConsolidationMarker);
        marker.Name = "Consolidation";
        marker.Scale = Vector3.One * 1.3f;
        tileNode.AddChild(marker);
    }

    private void AddTile(Cell cell, Look look, IReadOnlyList<GameEvent>? justHappened)
    {
        var tile = look.Tile;

        if (SceneFor(tile.Definition) is not { } scene)
        {
            return;
        }

        var node = scene.Instantiate<Node3D>();
        node.Name = $"Tile_{cell.Column}_{cell.Row}";
        node.Position = ToWorld(cell);
        node.RotationDegrees = new Vector3(0f, QuarterTurnDegrees * tile.Rotation, 0f);
        _tileNodes[cell] = node;
        _looks[cell] = look;
        AddChild(node);

        VerifyGeometry(node, tile, cell);

        var kind = tile.Definition.Kind;
        var shut = DirectionExtensions.All.Where(side => node.HasNode($"Rock/Wall_{side}"))
            .Where(side => (look.Breached & (1 << (int)side.Rotate(tile.Rotation))) == 0)
            .Select(Toward).ToList();
        ScatterRubble(node, cell);
        Temple.Dress(node, kind);
        Temple.KnockThrough(node.GetNode("Cave"), DirectionExtensions.All.Select(side => (look.Breached & (1 << (int)side)) != 0).ToArray());
        Temple.Light(node, kind, shut);

        foreach (var side in DirectionExtensions.All.Where(side => (look.Unopened & (1 << (int)side)) != 0))
        {
            var dark = Temple.Unknown(Toward(side).Rotated(Vector3.Up, -node.Rotation.Y));
            dark.Name = $"Unknown_{side}";
            node.AddChild(dark);
        }

        if (tile.Consolidated)
        {
            AddConsolidationMarker(node);
        }

        SetKeys(node, look.Keys);

        if (look.Flooded)
        {
            node.AddChild(Temple.Flood(shut));
        }

        Roof(node);

        // Snapped to the board's truth first, so the animation an event triggers
        // right below always starts from — and lands back on — the right look.
        if (node is IRubbleAwareTile rubbleAware)
        {
            rubbleAware.SetBuried(look.Buried);
        }

        Announce(node, cell, justHappened);
    }

    /// <summary>The cell an event happened at, for the events a tile might care about.</summary>
    private static Cell? CellOf(GameEvent @event) => @event switch
    {
        TrapSprung sprung => sprung.Cell,
        RuinsCollapsed collapsed => collapsed.Cell,
        RubbleCleared cleared => cleared.Cell,
        GuardianClearedRubble guardian => guardian.Cleared,
        TileRevealed revealed => revealed.Cell,
        _ => null,
    };

    private static void Announce(Node3D node, Cell cell, IReadOnlyList<GameEvent>? justHappened)
    {
        if (node is not ITileEventListener listener || justHappened is null)
        {
            return;
        }

        var here = justHappened.Where(e => CellOf(e) == cell).ToList();

        if (here.Count > 0)
        {
            listener.Announce(here);
        }
    }

    /// <summary>
    /// A few loose chunks against the walls — the detail a carved box on its own
    /// can't give: broken silhouette at floor level, not just a painted surface.
    /// </summary>
    private static void ScatterRubble(Node3D tileNode, Cell cell)
    {
        // The same stones every time this tile is drawn, whatever the machine.
        var rng = new Random((cell.Column * 7919) ^ (cell.Row * 104729));

        for (var i = 0; i < RubblePieces; i++)
        {
            var size = RubbleMinSize + (float)rng.NextDouble() * (RubbleMaxSize - RubbleMinSize);
            // Gathered in the corners of the passages, where feet push them.
            var angle = Mathf.Pi / 4f + rng.Next(4) * Mathf.Pi / 2f + ((float)rng.NextDouble() - 0.5f) * 0.35f;
            var radius = 0.88f + (float)rng.NextDouble() * 0.2f;

            tileNode.AddChild(new MeshInstance3D
            {
                Name = $"Rubble_{i}",
                Mesh = RockChunks.Value[i % RockChunks.Value.Length],
                MaterialOverride = Temple.Rock,
                Scale = Vector3.One * (size / RockChunkSize),
                Position = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius),
                RotationDegrees = new Vector3(0f, (float)rng.NextDouble() * 360f, 0f),
            });
        }
    }

    /// <summary>
    /// Checks that the carved scene agrees with the tile the rules engine placed. The
    /// geometry is authored by hand, so a wall in the wrong place would otherwise show
    /// up as a temple that silently disagrees with itself.
    /// A scene says which sides it walls off with a <c>Rock/Wall_{side}</c> node —
    /// the box that does the walling on the older tiles, a bare marker on the ones
    /// whose rock is a single carved mesh.
    /// </summary>
    private static void VerifyGeometry(Node3D node, PlacedTile tile, Cell cell)
    {
        foreach (var side in DirectionExtensions.All)
        {
            var carvedShut = node.GetNodeOrNull($"Rock/Wall_{side}") is not null;
            var shutOnTable = !tile.IsOpen(side.Rotate(tile.Rotation));

            if (carvedShut != shutOnTable)
            {
                GD.PushWarning(
                    $"{tile.Definition.Id} en {cell} : la face {side} de la scène est " +
                    $"{(carvedShut ? "murée" : "ouverte")}, le plateau la veut " +
                    $"{(shutOnTable ? "murée" : "ouverte")}.");
            }
        }
    }

    private PackedScene? SceneFor(TileDefinition definition)
    {
        var key = (definition.Kind, definition.Shape);

        if (_scenes.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var path = string.Format(TileScenePath, definition.Kind, definition.Shape);
        var scene = ResourceLoader.Load<PackedScene>(path);

        if (scene is null)
        {
            // A missing tile is a mistake worth hearing about, not a silent hole in
            // the temple: fall back to a plain tile of the same shape.
            GD.PushWarning($"Aucune scène pour {definition.Kind}/{definition.Shape} ({path}).");
            scene = ResourceLoader.Load<PackedScene>(
                string.Format(TileScenePath, TileKind.Normal, definition.Shape));
        }

        _scenes[key] = scene;
        return scene;
    }
}
