using Godot;
using SubTerra.Core.Game;
using SubTerra.Core.Setup;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Dev tool: goes from the accueil to the table and plays there with nothing but a
/// gamepad's buttons, checks that each does what it should, and shoots each step. Exits
/// with 1 if anything did not.
/// <code>
/// SUBTERRA_SAVES=/tmp/nowhere SUBTERRA_SHOT=/tmp/pad godot --path . res://scenes/_pad_shots.tscn
/// </code>
/// </summary>
public partial class PadShots : Node
{
    private int _failures;

    public override async void _Ready()
    {
        SaveGame.Enabled = false;
        AppRoot.OpensInside = false;

        // Out of the current scene, so that the screens can change under it.
        var tree = GetTree();
        await Settle(2);
        GetParent().RemoveChild(this);
        tree.Root.AddChild(this);
        tree.ChangeSceneToFile("res://scenes/app/Home.tscn");
        await Settle(10);

        await Menus();
        await Table();
        await Inside();

        // The mouse taken in hand again: the pointer and the keys come back.
        Move();
        await Settle(2);
        Check(Pad.InUse, "un seul mouvement de souris ne reprend pas la main");

        for (var i = 0; i < 4; i++)
        {
            Move();
            await Settle(2);
        }

        static void Move() => Input.ParseInputEvent(new InputEventMouseMotion { Relative = new Vector2(20f, 0f), Position = new Vector2(800f, 420f) });
        Check(!Pad.InUse && Input.MouseMode == Input.MouseModeEnum.Visible, "la souris reprend la main");
        await Shoot("souris");

        GD.Print(_failures == 0 ? "FINAL manette : tout répond" : $"FINAL manette : {_failures} échec(s)");
        tree.Quit(_failures == 0 ? 0 : 1);
    }

    private async System.Threading.Tasks.Task Menus()
    {
        var onDeck = OS.GetEnvironment("SteamDeck") == "1";
        Check(Pad.InUse == onDeck, onDeck ? "le Deck part à la manette" : "la souris a la main au départ");

        // From the mouse this only brings the focus out; a pad already in hand moves it.
        await Press(onDeck ? JoyButton.DpadUp : JoyButton.DpadDown);
        Check(Pad.InUse && Input.MouseMode == Input.MouseModeEnum.Hidden, "la manette prend la main et cache le pointeur");
        await Shoot("accueil");

        var doors = Focused();
        Check(doors is "Solo" or "Reprendre la partie", $"l'accueil commence sur la première porte ({doors})");

        if (!await Reach("Réglages", JoyButton.DpadDown))
        {
            return;
        }

        await Press(JoyButton.A);
        await Settle(10);
        await Shoot("reglages");
        Check(GetTree().CurrentScene is SettingsScreen, "A ouvre les Réglages");
        await Press(JoyButton.B);
        await Settle(10);
        Check(GetTree().CurrentScene is Home, "B revient à l'accueil");

        // Solo, and not Coopératif: that one opens a port on the router.
        if (!await Reach("Solo", JoyButton.DpadUp))
        {
            return;
        }

        await Press(JoyButton.A);
        await Settle(15);
        Check(GetTree().CurrentScene is Lobby, "A ouvre le salon");

        // Three Explorers taken along.
        for (var i = 0; i < 3; i++)
        {
            await Press(JoyButton.A, 6);
            await Press(JoyButton.DpadRight, 6);
        }

        await Shoot("salon");

        await Seek<LineEdit>();
        var field = GetViewport().GuiGetFocusOwner() as LineEdit;
        Check(field is not null, $"la graine se rejoint à la croix ({Focused()})");

        if (field is not null)
        {
            await Press(JoyButton.A);
            await Press(JoyButton.A);
            await Press(JoyButton.DpadRight);
            await Press(JoyButton.A);
            await Shoot("chiffres");
            Check(field.Text == "12", $"le pavé écrit la graine ({field.Text})");
            await Press(JoyButton.B);
            Check(GetViewport().GuiGetFocusOwner() == field, "B referme le pavé et rend le champ");
        }

        for (var i = 0; i < 12 && Focused() != "Entrer dans le Temple"; i++)
        {
            await Press(i % 2 == 0 ? JoyButton.DpadRight : JoyButton.DpadDown, 4);
        }

        Check(Focused() == "Entrer dans le Temple", $"l'entrée se rejoint à la croix ({Focused()})");
        await Press(JoyButton.A);
        await Settle(40);
        Check(GetTree().CurrentScene is AppRoot, "A entre dans le Temple");
    }

    private async System.Threading.Tasks.Task Table()
    {
        if (GetTree().CurrentScene is not AppRoot table)
        {
            return;
        }

        var view = table.GetNode<TableView>("TableView");
        await Shoot("table");

        await Press(JoyButton.RightShoulder);
        await Press(JoyButton.RightShoulder);
        await Press(JoyButton.LeftShoulder);
        await Press(JoyButton.LeftShoulder);
        Check(view.Aim is null, "sans carte en main, rien n'est visé");

        // The first card is Se déplacer: taken, aimed about, put back.
        await Press(JoyButton.A);
        var first = view.Aim;
        Check(first is not null && first != TempleSetup.EntranceExit, "la carte prise vise une case, et pas la sortie");
        await Shoot("viser");

        await Press(JoyButton.DpadRight);
        Check(view.Aim is not null && view.Aim != first, "la croix change de case");
        await Press(JoyButton.B);
        Check(view.Aim is null, "B repose la carte");

        // The way out is there for who looks for it, and only them.
        await Press(JoyButton.A);
        await Press(JoyButton.DpadUp);
        Check(view.Aim == TempleSetup.EntranceExit, "la sortie se vise à la croix");
        await Press(JoyButton.B);

        // A step, for real.
        var from = table.Game.CurrentExplorer.Cell;
        await Press(JoyButton.A);
        await Press(JoyButton.A, 40);
        Check(table.Game.CurrentExplorer.Cell != from && !table.Game.CurrentExplorer.HasEscaped, "A joue sur la case visée");

        // An ability at the end of the hand, read there.
        await Press(JoyButton.LeftShoulder);
        await Shoot("capacite");

        // Y: only a tap does nothing, held it ends the turn.
        var actor = table.Game.CurrentExplorer.Id;
        await Press(JoyButton.Y);
        Check(table.Game.CurrentExplorer.Id == actor, "un appui bref sur Y ne finit pas le tour");
        await EndTurn();
        Check(table.Game.CurrentExplorer.Id != actor || table.Game.Pending is not null, "Y maintenu finit le tour");
        await Shoot("tour_suivant");

        // Answer whatever comes up, then run and reveal from a fresh turn.
        await Answer(table);
        await Take(table, "Courir");
        await Press(JoyButton.A);
        var began = table.Game.CurrentExplorer.Cell;
        await Press(JoyButton.A);
        await Shoot("courir");
        await Press(JoyButton.A);
        await Press(JoyButton.Y, 60);
        Check(table.Game.ActionPoints < 2 || table.Game.Pending is not null, $"Y envoie la course ({began} → {table.Game.CurrentExplorer.Cell})");
        await Answer(table);

        // A tile revealed, turned, laid.
        for (var turn = 0; turn < 12 && table.Game.Pending?.Kind != DecisionKind.TileOrientation && !table.Game.IsOver; turn++)
        {
            await Answer(table);

            if (await Take(table, "Révéler"))
            {
                await Press(JoyButton.A);
                await Press(JoyButton.A, 20);
            }
            else
            {
                await EndTurn();
            }
        }

        Check(table.Game.Pending?.Kind == DecisionKind.TileOrientation, "une tuile révélée attend d'être tournée");
        await Press(JoyButton.DpadRight, 10);
        await Shoot("orientation");
        var tiles = table.Game.Board.Tiles.Count;
        await Press(JoyButton.A, 40);
        Check(table.Game.Pending?.Kind != DecisionKind.TileOrientation && table.Game.Board.Tiles.Count >= tiles, "A la pose");

        await Press(JoyButton.Back);
        await Shoot("aide");
        await Press(JoyButton.B);
        await Press(JoyButton.Start);
        await Shoot("menu");
        Check(Focused() == "Reprendre la partie", $"le menu commence sur Reprendre ({Focused()})");
        await Press(JoyButton.Start);
        Check(!table.GetNode<Hud>("Hud").MenuOpen, "Start referme le menu");
    }

    private async System.Threading.Tasks.Task Inside()
    {
        if (GetTree().CurrentScene is not AppRoot table)
        {
            return;
        }

        var view = table.GetNode<TableView>("TableView");
        await Answer(table);

        while (!await Take(table, "Se déplacer") && !table.Game.IsOver)
        {
            await EndTurn();
            await Answer(table);
        }

        await Press(JoyButton.X, 20);
        Check(view.Inside, "X passe en vue FPS");
        await Press(JoyButton.A, 40);
        await Shoot("fps_viser");
        Check(view.CellAt(default) == view.Aim, "le regard se tourne vers la case visée");
        await Press(JoyButton.DpadRight, 40);
        Check(view.CellAt(default) == view.Aim, "et la suit à la croix");

        var camera = table.GetNode<Camera3D>("Camera3D");
        var yaw = camera.RotationDegrees.Y;
        Push(JoyAxis.RightX, 1f);
        await Settle(20);
        Push(JoyAxis.RightX, 0f);
        await Settle(4);
        Check(Mathf.Abs(Mathf.Wrap(camera.RotationDegrees.Y - yaw, -180f, 180f)) > 2f, "le stick droit fait tourner la tête");
        await Shoot("fps_stick");

        await Press(JoyButton.B);
        await Press(JoyButton.B, 20);
        Check(!view.Inside, "B repose la carte, puis remonte");

        var height = camera.Position.Y;
        Push(JoyAxis.TriggerRight, 1f);
        await Settle(80);
        Push(JoyAxis.TriggerRight, 0f);
        await Settle(10);
        Check(camera.Position.Y < height - 1f, "la gâchette droite rapproche la vue");
        await Shoot("zoom");
    }

    /// <summary>Goes through the hand until the card of that name is forward, if it can be
    /// played.</summary>
    private async System.Threading.Tasks.Task<bool> Take(AppRoot table, string name)
    {
        var wanted = ActionCards.All.First(card => card.Name == name).Card;

        for (var i = 0; i < 14; i++)
        {
            if (table.Chosen == wanted)
            {
                return true;
            }

            await Press(JoyButton.RightShoulder, 2);
        }

        return false;
    }

    /// <summary>Takes the answer on show to everything the game asks.</summary>
    private async System.Threading.Tasks.Task Answer(AppRoot table)
    {
        for (var i = 0; i < 20 && table.Game.Pending is not null; i++)
        {
            await Press(JoyButton.A, 12);
        }
    }

    private async System.Threading.Tasks.Task EndTurn()
    {
        Send(JoyButton.Y, true);
        await ToSignal(GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
        Send(JoyButton.Y, false);
        await Settle(10);
    }

    /// <summary>That way until the button that says this.</summary>
    private async System.Threading.Tasks.Task<bool> Reach(string text, JoyButton way)
    {
        for (var i = 0; i < 5 && Focused() != text; i++)
        {
            await Press(way);
        }

        Check(Focused() == text, $"« {text} » se rejoint à la croix ({Focused()})");
        return Focused() == text;
    }

    /// <summary>To the right until off the roster, then down to the first of those.</summary>
    private async System.Threading.Tasks.Task Seek<T>()
    {
        for (var i = 0; i < 12 && GetViewport().GuiGetFocusOwner() is not T; i++)
        {
            await Press(i < 5 ? JoyButton.DpadRight : JoyButton.DpadDown);
        }
    }

    private string Focused() => GetViewport().GuiGetFocusOwner() switch
    {
        Button button => button.Text,
        { } other => other.GetType().Name,
        _ => "rien",
    };

    private void Check(bool holds, string what)
    {
        GD.Print($"{(holds ? "ok   " : "ÉCHEC")} {what}");
        _failures += holds ? 0 : 1;
    }

    private async System.Threading.Tasks.Task Press(JoyButton button, int frames = 4)
    {
        Send(button, true);
        await Settle(2);
        Send(button, false);
        await Settle(frames);
    }

    private static void Send(JoyButton button, bool pressed) =>
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = pressed });

    private static void Push(JoyAxis axis, float value) =>
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });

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
