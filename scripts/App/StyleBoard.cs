using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Tiles;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Dev tool for the art direction: sets pieces out in a small studio, dressed and lit by
/// the game's own code, shoots them and quits.
/// <code>
/// SUBTERRA_VIEW=cast|dice|pieces|portraits|tiles|quality SUBTERRA_SHOT=/tmp/x godot --path . res://scenes/_style_board.tscn
/// </code>
/// <c>cast</c> takes several shots, a few figures in each; <c>SUBTERRA_ONLY=guide</c> keeps to some.
/// <c>tiles</c> lays every tile out, from above, then stands inside each.
/// <c>quality</c> shows a table at each quality, from above and inside, and times it.
/// <c>home</c>, <c>lobby</c> and <c>settings</c> show the paper screens;
/// <c>portraits</c> writes the busts the HUD and the lobby show, into resources/ui/portraits.
/// </summary>
public partial class StyleBoard : Node3D
{
    private const string Figures = "res://resources/models/figures/";

    private static string Shot => OS.GetEnvironment("SUBTERRA_SHOT");

    private Camera3D _camera = null!;

    public override async void _Ready()
    {
        // Whatever goes wrong, not a window left open behind a script.
        try
        {
            await Shoot();
        }
        catch (Exception wrong)
        {
            GD.PushError(wrong.ToString());
        }

        GetTree().Quit();
    }

    private async Task Shoot()
    {
        Settings.ApplyQuality();

        if (OS.GetEnvironment("SUBTERRA_VIEW") is "home" or "lobby" or "settings")
        {
            await Screen(OS.GetEnvironment("SUBTERRA_VIEW"));
            return;
        }

        if (OS.GetEnvironment("SUBTERRA_VIEW") == "quality")
        {
            await Qualities();
            return;
        }

        _camera = new Camera3D { Fov = 26f, Current = true };
        AddChild(_camera);

        switch (OS.GetEnvironment("SUBTERRA_VIEW"))
        {
            case "dice":
                Studio();
                await DiceFaces();
                break;
            case "pieces":
                Studio();
                await Pieces();
                break;
            case "tiles":
                await Tiles();
                break;
            case "portraits":
                await Portraits();
                break;
            default:
                Studio();
                await Cast();
                break;
        }
    }

    private void Studio()
    {
        Atmosphere.In(this);
        Light(this);

        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(40f, 40f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.27f, 0.3f), Roughness = 1f },
        });
    }

    /// <summary>A warm key from the front, a cold one from behind to cut the silhouettes out.</summary>
    private static void Light(Node parent)
    {
        parent.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-42f, 38f, 0f),
            LightColor = new Color(1f, 0.88f, 0.74f),
            LightEnergy = 1.7f,
            ShadowEnabled = true,
        });
        parent.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-25f, 205f, 0f),
            LightColor = new Color(0.5f, 0.6f, 1f),
            LightEnergy = 0.9f,
        });
    }

    private async Task Qualities()
    {
        SaveGame.Enabled = false;
        Session.IsOnline = false;
        Session.Seed = 7;
        Session.Party = [.. new[] { "guerisseuse", "pretre", "guide", "combattante" }.Select(sheet => new Session.Seat(sheet, Session.HostPeer))];
        AddChild(GD.Load<PackedScene>("res://scenes/app/Main.tscn").Instantiate());
        var viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        await Settle(30);

        foreach (var view in new[] { "dessus", "dedans" })
        {
            foreach (var quality in Enum.GetValues<Settings.QualityLevel>())
            {
                Settings.TryQuality(quality);
                await Settle(90);
                var gpu = 0.0;
                var cpu = 0.0;

                for (var frame = 0; frame < 60; frame++)
                {
                    await Settle(1);
                    gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport) / 60;
                    cpu += (RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu()) / 60;
                }

                GD.Print($"TIME {view} {quality} gpu {gpu:0.00} ms cpu {cpu:0.00} ms");
                Save($"{Shot}_{view}_{quality}.png");
            }

            Input.ParseInputEvent(new InputEventKey { Keycode = Key.V, Pressed = true });
            await Settle(5);
            Input.ParseInputEvent(new InputEventMouseMotion { Relative = new Vector2(600f, 0f) });
        }
    }

    /// <summary>Every tile of the box laid out from above, then each from the inside — the
    /// Ruins also once they have come down, the Sanctuary with its three Keys, and a dead end
    /// with a wall knocked through.</summary>
    private async Task Tiles()
    {
        var atmosphere = Atmosphere.In(this);
        AddChild(Temple.Lake());
        // The table's own sun, scenes/app/Main.tscn.
        var sun = GD.Load<PackedScene>("res://scenes/app/Main.tscn").Instantiate().GetNode<DirectionalLight3D>("Sun");
        sun.GetParent().RemoveChild(sun);
        AddChild(sun);
        var board = new BoardView();
        AddChild(board);

        var tiles = TileCatalog.CreateBag().Concat(TileCatalog.CreateJournalTiles())
            .Append(new TileDefinition("Hall", TileKind.Sanctuary, TileShape.Corridor))
            .Append(new TileDefinition("Fond", TileKind.Sanctuary, TileShape.DeadEnd))
            .DistinctBy(tile => (tile.Kind, tile.Shape))
            .Select(tile => (Tile: tile, Buried: false, Breached: false))
            .ToList();
        tiles.Add((tiles.First(entry => entry.Tile.Kind == TileKind.Ruins).Tile, true, false));
        tiles.Add((tiles.First(entry => entry.Tile.Kind == TileKind.Key).Tile, false, true));

        var cells = tiles.Select((_, index) => new Cell((index % 5 - 2) * 2, (index / 5 - 1) * 2)).ToList();

        foreach (var ((tile, buried, breached), cell) in tiles.Zip(cells))
        {
            CellEdge[] demolished = breached ? [new CellEdge(cell, cell.Neighbour(Direction.South)), new CellEdge(cell, cell.Neighbour(Direction.East))] : [];
            board.Lay(cell, new PlacedTile(tile), buried, tile.Kind == TileKind.Sanctuary ? GameState.KeysToUnlock : 0, demolished);
        }

        _camera.Fov = 38f;
        _camera.LookAtFromPosition(new Vector3(0f, 26f, 19f), new Vector3(0f, 0f, 0.8f), Vector3.Up);
        await Settle(50);
        Save($"{Shot}.png");

        sun.Visible = false;
        board.ShowVaults(true);
        atmosphere.Enter(true);
        _camera.Fov = 80f;

        for (var i = 0; i < tiles.Count; i++)
        {
            var at = BoardView.ToWorld(cells[i]);
            _camera.LookAtFromPosition(at + new Vector3(0.35f, 1.35f, -1.35f), at + new Vector3(0f, 0.45f, 0.4f), Vector3.Up);
            await Settle(12);
            Save($"{Shot}_{i:00}_{tiles[i].Tile.Kind}.png");
        }
    }

    /// <summary>The figures, four to a shot, each in a seat's colour.</summary>
    private async Task Cast()
    {
        var only = OS.GetEnvironment("SUBTERRA_ONLY").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var names = ExplorerRoster.All.Select(sheet => sheet.Id).Append("guardian")
            .Where(name => only.Length == 0 || only.Contains(name)).ToList();

        foreach (var (group, page) in names.Chunk(4).Select((group, page) => (group, page)))
        {
            var stage = new Node3D();
            AddChild(stage);

            for (var i = 0; i < group.Length; i++)
            {
                var guardian = group[i] == "guardian";
                var seat = guardian ? Palette.Guardian : Palette.SeatColor(page * 4 + i);
                var figure = Miniature.Stand($"{Figures}{group[i]}.glb", guardian ? Miniature.GuardianBase : Miniature.ExplorerBase, guardian ? null : seat, seat);
                figure.Position = new Vector3((i - (group.Length - 1) / 2f) * 1.02f, 0f, guardian ? -0.4f : 0f);
                stage.AddChild(figure);
            }

            _camera.LookAtFromPosition(new Vector3(0f, 1.9f, 4.6f), new Vector3(0f, 0.92f, 0f), Vector3.Up);
            await Settle(12);
            Save($"{Shot}_{page}.png");
            stage.QueueFree();
        }
    }

    /// <summary>
    /// Every face of both dice, each thrown and landed: the label under a die says what
    /// the engine rolled, the top of the die must say the same — the contract between
    /// the models and <see cref="Dice"/>.
    /// </summary>
    private async Task DiceFaces()
    {
        List<(string Model, Vector3 Up, string Label)> faces =
        [
            .. Enumerable.Range(1, 6).Select(face => (Dice.D6, Dice.FaceOf(face), face.ToString())),
            .. Enum.GetValues<PerilFace>().Select(face => (Dice.Peril, Dice.FaceOf(face), face.Name())),
        ];

        for (var index = 0; index < faces.Count; index++)
        {
            var (model, up, label) = faces[index];
            var spot = new Vector3((index % 6 - 2.5f) * 1.4f, 0f, (index / 6) * 1.8f - 0.9f);
            Dice.Throw(this, model, up, spot, Vector3.Back, at: 0f, seed: index * 31);
            AddChild(new Label3D
            {
                Text = label,
                FontSize = 36,
                PixelSize = 0.004f,
                OutlineSize = 8,
                Position = spot + new Vector3(0f, 0.02f, 0.72f),
                RotationDegrees = new Vector3(-90f, 0f, 0f),
            });
        }

        _camera.Fov = 40f;
        _camera.LookAtFromPosition(new Vector3(0f, 8.2f, 3.2f), new Vector3(0f, 0f, 0.3f), Vector3.Up);

        // Past the throw, before the dice are picked back up.
        await ToSignal(GetTree().CreateTimer(Dice.ThrowTime + 0.3f), SceneTreeTimer.SignalName.Timeout);
        await Settle(2);
        Save($"{Shot}.png");
    }

    /// <summary>The pieces that are not figures: the Key, the Artefact, a Key laid on its
    /// pillar, and the three markers.</summary>
    private async Task Pieces()
    {
        var pillar = Miniature.Piece("res://resources/models/props/key_pillar.glb");
        pillar.Position = new Vector3(1.0f, 0f, 0f);
        AddChild(pillar);

        foreach (var (model, scale, at) in new[]
        {
            (Miniature.Key, 1.6f, new Vector3(-1f, 0.15f, 0f)),
            (Miniature.Artefact, 1.3f, new Vector3(0f, 0.05f, 0f)),
            (Miniature.Key, 1.4f, new Vector3(1.0f, 0.97f, 0f)),
        })
        {
            var piece = Miniature.Piece(model);
            piece.Scale = Vector3.One * scale;
            piece.Position = at;
            AddChild(piece);
        }

        // The rulebook's markers, as counters propped up on the table.
        foreach (var (marker, x) in new[] { (Miniature.ConsolidationMarker, -0.8f), (Miniature.DemolitionMarker, 0f), (Miniature.ShieldMarker, 0.8f) })
        {
            var counter = Miniature.Piece(marker);
            counter.Scale = Vector3.One * 1.3f;
            counter.Position = new Vector3(x, 0.2f, 1.0f);
            counter.RotationDegrees = new Vector3(45f, 0f, 0f);
            AddChild(counter);
        }

        _camera.LookAtFromPosition(new Vector3(0f, 2.1f, 5.2f), new Vector3(0f, 0.65f, 0.4f), Vector3.Up);
        await Settle(12);
        Save($"{Shot}.png");
    }

    /// <summary>
    /// A bust of every figure on nothing at all, for the cards that name them. Taken in the
    /// paint of no seat in particular: the card behind them carries the colour.
    /// </summary>
    private async Task Portraits()
    {
        const int Size = 384;
        var view = new SubViewport
        {
            Size = new Vector2I(Size, Size),
            TransparentBg = true,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa8X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(view);
        Miniature.Studio(view);
        var camera = new Camera3D { Fov = 24f, Current = true };
        view.AddChild(camera);

        DirAccess.MakeDirRecursiveAbsolute("res://resources/ui/portraits");

        foreach (var name in ExplorerRoster.All.Select(sheet => sheet.Id).Append("guardian"))
        {
            var figure = GD.Load<PackedScene>($"{Figures}{name}.glb").Instantiate<Node3D>();
            Miniature.Dress(figure);
            view.AddChild(figure);

            var (eye, reach) = name switch
            {
                "guardian" => (1.72f, 3.4f),
                "gredin" => (1.2f, 1.95f),
                "combattante" => (1.36f, 2f),
                "aristocrate" => (1.48f, 2.1f),
                _ => (1.42f, 1.95f),
            };
            camera.LookAtFromPosition(new Vector3(0.35f, eye + 0.08f, reach), new Vector3(0f, eye, 0.05f), Vector3.Up);
            await Settle(4);
            view.GetTexture().GetImage().SavePng($"res://resources/ui/portraits/{name}.png");
            figure.Free();
        }
    }

    /// <summary>One of the paper screens, as a player finds it — the lobby with three seats
    /// already taken.</summary>
    private async Task Screen(string view)
    {
        Session.RequestedMode = Session.LobbyMode.Solo;
        var scene = view switch { "home" => "Home", "settings" => "SettingsScreen", _ => "Lobby" };
        var layer = new CanvasLayer();
        AddChild(layer);
        var screen = GD.Load<PackedScene>($"res://scenes/app/{scene}.tscn").Instantiate<Control>();
        layer.AddChild(screen);

        if (screen is Lobby lobby)
        {
            foreach (var sheet in new[] { "guide", "combattante", "pretre" })
            {
                lobby.Take(sheet);
            }
        }

        await Settle(60);
        Save($"{Shot}.png");
    }

    private void Save(string path)
    {
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"shot {path}");
    }

    private async Task Settle(int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }
}
