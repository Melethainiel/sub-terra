using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Game;
using SubTerra.Core.Setup;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Dev tool: sits a few parties down at a solo table and plays their abilities
/// through the real interface — keys pressed, cells clicked, nothing called on the
/// engine directly — printing the HUD's log and the state that matters after each
/// step, and shooting the moments worth looking at. The engine's tests say the
/// rules are right; this says the cards, the clicks and the highlights reach them.
/// <code>
/// SUBTERRA_SHOT=/tmp/abilities godot --path . res://scenes/_ability_shots.tscn
/// </code>
/// With <c>SUBTERRA_ONLY=animations</c> and Godot's <c>--write-movie</c>, it records a
/// playback, sound included, to check what is heard lands when it is seen.
/// </summary>
public partial class AbilityShots : Node
{
    private static readonly Cell Start = TempleSetup.EntranceCrossing;

    private AppRoot _table = null!;

    public override async void _Ready()
    {
        SaveGame.Enabled = false;
        AppRoot.OpensInside = false;

        // Off the HUD: a tooltip up under the pointer swallows the first Échap.
        GetViewport().PushInput(new InputEventMouseMotion { Position = new Vector2(800f, 450f), GlobalPosition = new Vector2(800f, 450f) }, inLocalCoords: true);

        await Scenario("soins", ["guerisseuse", "pretre", "guide"], async () =>
        {
            Press(Key.Space);
            await Settle(3);
            Press(Key.O);
            await Settle(2);
            Press(Key.Space);
            await Settle(3);
            Press(Key.Space);
            await Settle(3);
            Report("Guérisseuse de retour, Prêtre blessé");

            Press(Key.Key1);
            await Settle(3);
            await Shoot("guerir_arme");
            Click(Explorer(1).Cell);
            await Settle(8);
            await Shoot("guerir_coeurs");
            Report("après Guérir sur le Prêtre");
        });

        await Scenario("illuminer", ["guide", "gredin", "contremaitre"], async () =>
        {
            Press(Key.Key2);
            await Settle(3);
            Report("Illuminer joué");
            Click(Start.Neighbour(Direction.South));
            await Settle(4);
            SettleDecisions();
            await Settle(4);
            Report("premier Révéler offert");
            await Shoot("illuminer");
        });

        await Scenario("sprinter", ["gredin", "guide", "contremaitre"], async () =>
        {
            Press(Key.Key1);
            await Settle(3);
            Report("Sprinter joué");
            Click(Start.Neighbour(Direction.West));
            await Settle(3);
            Report("premier pas offert — Se déplacer doit être de nouveau en main");
            Click(Start);
            await Settle(3);
            Report("second pas offert");
        });

        await Scenario("ordonner", ["aristocrate", "gredin", "guide"], async () =>
        {
            Press(Key.Key1);
            await Settle(3);
            Click(Start);
            await Settle(3);
            await Shoot("ordonner_qui");
            Click(Start.Neighbour(Direction.West));
            await Settle(4);
            Report("Gredin envoyé à l'ouest");
        });

        await Scenario("rechercher", ["aristocrate", "gredin", "guide"], async () =>
        {
            Press(Key.Key2);
            await Settle(3);
            await Shoot("rechercher_arme");
            Click(new Cell(1, 1));
            await Settle(4);
            SettleDecisions();
            await Settle(6);
            Report("Journal posé en (1,1)");
            await Shoot("rechercher");
        });

        await Scenario("bouclier", ["combattante", "gredin", "guide"], async () =>
        {
            Press(Key.Key2);
            await Settle(6);
            Report("Se préparer");
            await Shoot("bouclier");
        });

        await Scenario("demolir", ["sapeur", "gredin", "guide"], async () =>
        {
            Press(Key.M);
            await Settle(2);
            Click(Start.Neighbour(Direction.West));
            await Settle(3);
            Press(Key.M);
            await Settle(2);
            Click(new Cell(1, 0));
            await Settle(3);

            for (var turn = 0; turn < 3; turn++)
            {
                SettleDecisions();
                Press(Key.Space);
                await Settle(3);
            }

            SettleDecisions();
            Report("Sapeur sur le bras ouest, son tour revenu");

            // One more step, into the Guardian pocket at the arm's end: rock on its south side.
            Press(Key.M);
            await Settle(2);
            Click(new Cell(0, 0));
            await Settle(3);
            Report("Sapeur dans la poche du Gardien");
            Press(Key.Key2);
            await Settle(3);
            await Shoot("demolir_arme");
            Click(new Cell(0, 1));
            await Settle(4);
            Report("après Démolir vers le sud");
            await Shoot("demolir");
        });

        await Scenario("animations", ["guide", "gredin", "contremaitre"], async () =>
        {
            Press(Key.R);
            await Settle(2);
            Click(Start.Neighbour(Direction.South));
            await Settle(3);
            await Shoot("anim_tuile_1");
            await Settle(6);
            await Shoot("anim_tuile_2");
            SettleDecisions();
            await Settle(30);

            Press(Key.M);
            await Settle(2);
            Click(Start.Neighbour(Direction.South));
            await Settle(4);
            await Shoot("anim_pas");
            await Settle(30);

            // The Peril die, thrown onto the table: in the air, bouncing, at rest.
            Press(Key.Space);
            await Wait(0.3f);
            await Shoot("anim_de_1");
            await Wait(0.45f);
            await Shoot("anim_de_2");
            await Wait(0.8f);
            await Shoot("anim_de_3");

            // The same throw through an Explorer's eyes: the die lands at their feet.
            Press(Key.V);
            await Settle(6);
            Look(new Vector2(0f, 260f));
            await Settle(4);
            SettleDecisions();
            Press(Key.Space);
            await Wait(0.55f);
            await Shoot("anim_de_fps_1");
            await Wait(0.9f);
            await Shoot("anim_de_fps_2");
            Press(Key.V);
            await Settle(4);
            Report("après la fin du tour");

            // Two more turns end the round: the Guardian that rose takes its two steps.
            for (var turn = 0; turn < 2; turn++)
            {
                SettleDecisions();
                Press(Key.Space);
                await Settle(3);
            }

            await Shoot("anim_gardien_1");
            await Settle(10);
            await Shoot("anim_gardien_2");
            Report("fin de la manche");
        });

        // The view from above, zoomed in on the Explorer due, then moved along.
        await Scenario("zoom", ["guide", "gredin", "contremaitre"], async () =>
        {
            await Shoot("zoom_0");
            for (var i = 0; i < 5; i++)
            {
                Press(Key.Equal);
            }

            await Wait(1f);
            await Shoot("zoom_1");
            Press(Key.Right);
            Press(Key.Right);
            await Wait(1f);
            await Shoot("zoom_pan");
        });

        // A recorded game picked up just before a trap brings the Guide down: they walk
        // onto the tile, and only then fall.
        await Recorded("chute", 89, async () =>
        {
            Next();
            await Wait(0.45f);
            await Shoot("chute_marche");
            await Wait(2.4f);
            await Shoot("chute_a_terre");
        });

        // The same one at the eruption: the Sanctuary goes under, then the lava follows the
        // galleries and takes the Guérisseuse.
        await Recorded("lave", 252, async () =>
        {
            Next();
            await Wait(5f);
            await Shoot("lave_eruption");
            Report("éruption");

            for (var i = 0; i < 3; i++)
            {
                Next();
                await Settle(2);
            }

            await Wait(1f);
            Next();
            await Wait(3.6f);
            await Shoot("lave_guerisseuse");
            await Wait(4f);
            await Shoot("lave_coulee");
            Report("coulée de lave");
            Press(Key.V);
            await Wait(1f);
            await Shoot("lave_fps");
        });

        // No game is played to its end here: the HUD is simply shown the ending.
        await Scenario("fin", ["guide", "gredin", "contremaitre"], async () =>
        {
            Press(Key.F1);
            await Settle(4);
            await Shoot("aide");
            Press(Key.F1);
            await Settle(2);
            _table.GetNode<Hud>("Hud").Cue(new GameEnded(Outcome.Gold));
            await Settle(50);
            await Shoot("fin_or");
            _table.GetNode<Hud>("Hud").Cue(new GameEnded(Outcome.ForgottenForever));
            await Settle(50);
            await Shoot("fin_oubli");
        });

        // A turn handed over in first person, the one ending it standing a tile away:
        // the die must land in front of whoever's eyes the camera moves to.
        await Scenario("relais", ["guide", "gredin", "contremaitre"], async () =>
        {
            // A tile to the south first: the next one looks that way, and a die thrown
            // into an unexplored mouth would be lost in the dark.
            Press(Key.R);
            await Settle(2);
            Click(Start.Neighbour(Direction.South));
            await Settle(4);
            SettleDecisions();
            await Settle(30);
            Press(Key.M);
            await Settle(2);
            Click(Start.Neighbour(Direction.West));
            await Settle(30);
            Press(Key.V);
            await Settle(6);
            Press(Key.Space);
            await Wait(1.5f);

            // Tip the camera down to where the die lies, whatever the size of the window.
            var camera = _table.GetNode<Camera3D>("Camera3D");
            camera.RotationDegrees = camera.RotationDegrees with { X = -32f };
            await Settle(2);

            // Said in figures too, whatever the mouse has done since.
            var eyes = camera.Position with { Y = 0f };
            foreach (var die in _table.GetNode("Choreographer").GetChildren().OfType<Node3D>())
            {
                GD.Print($"    dé à {(die.Position with { Y = 0f }).DistanceTo(eyes):0.0} m des yeux");
            }

            await Shoot("relais_de_fps");
            Report("tour passé au Gredin");
        });

        GetTree().Quit();
    }

    private System.Threading.Tasks.Task Scenario(string name, string[] sheets, Func<System.Threading.Tasks.Task> play) =>
        Scenario(name, () => Session.Solo(sheets, 7), play);

    private async System.Threading.Tasks.Task Scenario(string name, Action sit, Func<System.Threading.Tasks.Task> play)
    {
        // SUBTERRA_ONLY=animations plays that scenario alone — for a recording, say.
        if (OS.GetEnvironment("SUBTERRA_ONLY") is { Length: > 0 } only && only != name)
        {
            return;
        }

        GD.Print($"── {name} ──");
        sit();

        _table = GD.Load<PackedScene>("res://scenes/app/Main.tscn").Instantiate<AppRoot>();
        AddChild(_table);
        await Settle(12);

        await play();

        _table.QueueFree();
        await Settle(2);
    }

    /// <summary>A scenario that picks up the trailer's game, that many commands in.</summary>
    private async System.Threading.Tasks.Task Recorded(string name, int commands, Func<System.Threading.Tasks.Task> play)
    {
        var record = GameRecord.Decode(Godot.FileAccess.GetFileAsString("res://tools/trailer/partie.txt"))!;
        _script = new Queue<string>(record.Commands.Skip(commands));
        await Scenario(name, () => Session.PickUp(record with { Commands = [.. record.Commands.Take(commands)] }), play);
    }

    private Queue<string> _script = [];

    /// <summary>Plays the recorded game's next command.</summary>
    private void Next() => _table.Submit(CommandCodec.Decode(_script.Dequeue())!);

    private Explorer Explorer(int index) => _table.Game.Explorers[index];

    /// <summary>Prints the HUD's log and what the engine now holds.</summary>
    private void Report(string step)
    {
        var game = _table.Game;
        var log = _table.FindChild("Log", recursive: true, owned: false) is Label label ? label.Text.Replace('\n', '|') : "?";

        GD.Print($"[{step}] tour de {game.CurrentExplorer.Name} · PA {game.ActionPoints}"
            + (game.Granted is { } granted ? $" · offert {granted.Action}×{granted.Remaining}" : "")
            + (game.Pending is { } pending ? $" · attend : {pending.Prompt}" : ""));
        GD.Print($"    équipe : {string.Join(", ", game.Explorers.Select(e => $"{e.Name} {e.Cell} {e.Health}♥{(e.IsShielded ? " 🛡" : "")}"))}");
        GD.Print($"    tuiles {game.Board.Tiles.Count} · brèches {game.Board.Demolished.Count} · journal : {log}");
    }

    /// <summary>Takes the first answer to anything the table is asked, the way a
    /// hurried player would.</summary>
    private void SettleDecisions()
    {
        for (var guard = 0; guard < 10 && _table.Game.Pending is not null; guard++)
        {
            _table.GetNode("Hud/Centre/Decision/Box/Options").GetChildren().OfType<Button>().FirstOrDefault()
                ?.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    private void Click(Cell cell)
    {
        var at = _table.GetNode<Camera3D>("Camera3D").UnprojectPosition(BoardView.ToWorld(cell));

        foreach (var pressed in new[] { true, false })
        {
            _table.GetViewport().PushInput(
                new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at },
                inLocalCoords: true);
        }
    }

    private static void Look(Vector2 relative) =>
        Input.ParseInputEvent(new InputEventMouseMotion { Relative = relative });

    private static void Press(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = false });
    }

    private async System.Threading.Tasks.Task Wait(float seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async System.Threading.Tasks.Task Settle(int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }

    private async System.Threading.Tasks.Task Shoot(string name)
    {
        var path = $"{OS.GetEnvironment("SUBTERRA_SHOT")}_{name}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        await Settle(1);
    }
}
