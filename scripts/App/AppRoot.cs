using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Seating;
using SubTerra.Core.Tiles;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Drives a game from the keyboard and mouse, or a gamepad: the screen around this machine's
/// <see cref="SharedTable"/>. It redraws the board after each command, handing the
/// board whatever events the command produced so a tile can show what just
/// happened to it.
/// </summary>
/// <remarks>
/// The table keeps every machine on the same game. What is left here is what only
/// Godot can do: carry its messages as RPCs, save, change scenes, and show.
/// </remarks>
public partial class AppRoot : Node3D
{
    /// <summary>Same seed, same temple. Change it in the inspector to deal another one.</summary>
    [Export]
    public int Seed { get; set; } = 42;

    [Export(PropertyHint.Range, "1,6,1")]
    public int PartySize { get; set; } = 3;

    [Export]
    public Difficulty Difficulty { get; set; } = Difficulty.Normal;

    /// <summary>How many lines of the story stay on screen.</summary>
    private const int LogDepth = 3;

    /// <summary>How often a client says "I am at the table" until the host answers.</summary>
    private const double SeatingCall = 1.0;

    /// <summary>For the dev tools: the view a table opens in, instead of the player's
    /// own setting.</summary>
    internal static bool? OpensInside { get; set; }

    private readonly Queue<string> _log = [];

    /// <summary>This machine's end of the table: the game, the seats and the protocol.</summary>
    private SharedTable _table = null!;

    /// <summary>The card in hand, for this game.</summary>
    private Hand _hand = null!;

    /// <summary>The table, for <see cref="Net"/> to hand it what arrives there.</summary>
    internal SharedTable Table => _table;

    /// <summary>The game so far, as a record — empty for a throwaway game.</summary>
    public GameRecord Record => _table.Record ?? GameRecord.Start(Session.Seed, Session.Difficulty, []);

    /// <summary>This machine's game, to read — for the dev tools that drive a table.</summary>
    internal GameState Game => _table.Game;

    /// <summary>Plays a command as this machine's player would — for the dev tools that
    /// drive a table without a mouse.</summary>
    internal void Submit(GameCommand command) => _table.Submit(command);

    /// <summary>Whether this machine may act now — for the same dev tools.</summary>
    internal bool IsDueHere => Mine && _table.Begun;

    private ExplorerId Due => _table.Due;

    /// <summary>Whether the seat due to act is this machine's.</summary>
    private bool Mine => _table.Owns(Due);

    private BoardView _board = null!;
    private TokenView _tokens = null!;
    private Choreographer _choreographer = null!;
    private Soundscape _soundscape = null!;
    private HighlightView _highlights = null!;
    private Hud _hud = null!;
    private TableView _view = null!;
    /// <summary>Which answer to the pending arbitration is currently laid out on the
    /// board — the tile just drawn, turned the way that option would turn it.</summary>
    private int _option;

    public override void _Ready()
    {
        _hud = GetNode<Hud>("Hud");

        _hud.ActionRequested += PressCard;
        _hud.OptionChosen += option => _table.Submit(new Decide(option));
        _hud.OptionPreviewed += ShowOption;
        _hud.CanReplay = !Session.IsOnline;
        _hud.MenuChosen += OnMenu;
        _hud.EndChosen += again =>
        {
            if (again && !Session.IsOnline)
            {
                // Same party, a temple they have not seen.
                Session.Redeal((ulong)System.Random.Shared.NextInt64());
                GetTree().ReloadCurrentScene();
                return;
            }

            Multiplayer.MultiplayerPeer?.Close();
            GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
        };

        var atmosphere = Atmosphere.In(this);
        AddChild(Temple.Lake());
        _board = new BoardView { Name = "BoardView" };
        _tokens = new TokenView { Name = "TokenView" };
        _highlights = new HighlightView { Name = "HighlightView" };
        _choreographer = new Choreographer { Name = "Choreographer" };
        _soundscape = new Soundscape { Name = "Soundscape" };
        AddChild(_soundscape);
        AddChild(_board);
        AddChild(_highlights);
        AddChild(_tokens);
        AddChild(_choreographer);
        _view = new TableView(
            GetNode<Camera3D>("Camera3D"),
            GetNode<DirectionalLight3D>("Sun"),
            atmosphere,
            _board,
            OpensInside ?? Settings.DefaultViewIsFps);
        _view.Aimed += Light;
        AddChild(_view);

        var resumed = Session.Resume is not null;
        _table = SitAtTable();
        _hand = new Hand(Game);
        RecallFacing();
        ListenToPad();

        Refresh();
        Say(resumed ? "La partie reprend où elle s'était arrêtée." : "L'expédition entre dans le temple.");

        if (Net.Instance is { } net)
        {
            net.Table = this;
        }

        _table.Settled += OnSettled;
        _table.Said += Say;
        _table.Logged += Log;
        _table.Changed += () => Refresh();

        if (_table.IsOnline)
        {
            _listening = true;
            Multiplayer.ServerDisconnected += HostGone;
            Multiplayer.PeerDisconnected += Abandoned;
        }

        _table.Open();

        if (!_table.IsHost)
        {
            KnockUntilSeated();
        }
    }

    /// <summary>Whether this table listens to the network coming and going.</summary>
    private bool _listening;

    public override void _ExitTree()
    {
        LeavePad();

        if (Net.Instance is { } net && net.Table == this)
        {
            net.Table = null;
        }

        // Only an online table listened: a solo one has nothing to let go of.
        if (_listening)
        {
            Multiplayer.PeerDisconnected -= Abandoned;
            Multiplayer.ServerDisconnected -= HostGone;
        }
    }

    /// <summary>
    /// The table for what the lobby agreed on — or, when this scene is run on its own
    /// from the editor, for the throwaway party the exported properties describe.
    /// </summary>
    private SharedTable SitAtTable()
    {
        ITableLink? link = Session.IsOnline ? new Link(this) : null;

        // A game picked up — a save, or the game a latecomer is handed — is replayed
        // from its record, command by command, into the very same state.
        if (Session.TakeResume() is { } record
            && SharedTable.Replay(record, Session.Party, link, Session.LocalPeer) is { } resumed)
        {
            return resumed;
        }

        if (Session.Sheets.Count() >= ExplorerRoster.SmallestParty)
        {
            return SharedTable.Start(Session.Seed, Session.Difficulty, Session.Party, link, Session.LocalPeer);
        }

        var roster = Enumerable.Range(1, PartySize).Select(number => ($"Explorateur {number}", 5));
        var game = GameState.NewGame(roster, (ulong)Seed, Difficulty);
        return new SharedTable(game, null, Session.Party, link, Session.LocalPeer);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventJoypadButton button)
        {
            OnPad(button);
            GetViewport().SetInputAsHandled();
            return;
        }

        // The menu open, the table waits: Échap closes it, and nothing else gets through.
        if (_hud.MenuOpen)
        {
            if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            {
                ToggleMenu();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        // Looking around is never a move: it stays live even mid-arbitration, once
        // the game is over, or while waiting for the rest of the table.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V })
        {
            ToggleView();
            GetViewport().SetInputAsHandled();
            return;
        }

        // The rules at a glance, whenever — nothing about it touches the game.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F1 })
        {
            _hud.ToggleHelp();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Escape is the way anyone tries first to back out of something. A card
        // waiting on a cell comes off the table before anything else does — only a
        // second Escape, with nothing armed, surfaces out of the FPS view.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _hand.Armed is not null)
        {
            Disarm();
            GetViewport().SetInputAsHandled();
            return;
        }

        // With the pointer captured and invisible this is the only way out that
        // doesn't need the pointer back to work. It surfaces rather than toggles:
        // from underground you always come up, never the other way round.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
            && _view.Inside)
        {
            ToggleView();
            GetViewport().SetInputAsHandled();
            return;
        }

        // Nothing left to back out of: Échap opens the menu — the help first, if open.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (_hud.HelpOpen)
            {
                _hud.ToggleHelp();
            }
            else
            {
                ToggleMenu();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (Game.IsOver || !_table.Begun)
        {
            return;
        }

        // The view first: zoom, pan, look and hover.
        if (_view.Handle(@event, wheelTaken: Weighing))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        switch (@event)
        {
            // What is being weighed up stands on the board, and the wheel goes through
            // it: a tile out of the bag turns, a stirring Guardian moves pocket. R for
            // the hand that isn't on the mouse.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } when Weighing:
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.R } when Weighing:
                Turn(1);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } when Weighing:
                Turn(-1);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventKey { Pressed: true, Echo: false } key when Bind(key.Keycode) is { } card:
                PressCard(card);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click
                when _view.CellAt(click.Position) is { } cell:
                ClickOn(cell);
                GetViewport().SetInputAsHandled();
                break;

            // The other way to put a card back down without reaching for the keyboard.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } when _hand.Armed is not null:
                Disarm();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>The keyboard's way to a card.</summary>
    private static Card? Bind(Key key) => key switch
    {
        Key.Space => Card.EndTurn,
        Key.A => Card.Attack,
        Key.H => Card.Heal,
        Key.O => Card.Overexert,
        Key.D => Card.Drop,
        Key.P => Card.PickUp,
        Key.M => Card.Move,
        Key.E => Card.Explore,
        Key.R => Card.Reveal,
        Key.C => Card.Dig,
        Key.U => Card.Run,
        Key.Key1 => Card.FirstAbility,
        Key.Key2 => Card.SecondAbility,
        _ => null,
    };

    /// <summary>A card, whether it came from a key or from a button.</summary>
    private void PressCard(Card card)
    {
        if (_table.NotYourTurn is { } refusal)
        {
            Say(refusal);
            return;
        }

        var held = _hand.Armed;
        var result = _hand.Press(card);
        Deliver(result, changed: _hand.Armed != held);
    }

    /// <summary>Puts whatever card is in hand back down, unplayed.</summary>
    private void Disarm()
    {
        _hand.PutDown();
        Refresh();
    }

    /// <summary>
    /// One click: settle the tie the game is waiting on if there is one, otherwise
    /// play the card in hand against this cell.
    /// </summary>
    private void ClickOn(Cell cell)
    {
        if (Game.Pending is { } decision)
        {
            // Every way of turning a drawn tile answers on the same cell, so a click
            // on the board takes the one it is showing rather than the first in the
            // list: what you see laid out is what you lay down.
            var option = decision.Options[_option].Cell == cell
                ? _option
                : decision.Options.ToList().FindIndex(candidate => candidate.Cell == cell);

            if (option >= 0)
            {
                _table.Submit(new Decide(option));
                return;
            }

            Say($"{Game.Chooser(decision).Name} doit d'abord trancher.");
            return;
        }

        if (_table.NotYourTurn is { } refusal)
        {
            Say(refusal);
            return;
        }

        var held = _hand.Armed;
        var lit = _hand.Targets;
        var result = _hand.Click(cell);

        // Courir's next step changes the route and says nothing; Ordonner's first pick
        // moves what is lit.
        Deliver(result, changed: held is not null
            && (_hand.Armed != held || result.Line is null || !lit.SequenceEqual(_hand.Targets)));
    }

    /// <summary>
    /// Carries out what the hand answered. The redraw for a change of hand comes first:
    /// after the command it would cut its playback short, and it would put down the
    /// card the command may just have handed over.
    /// </summary>
    private void Deliver(HandResult result, bool changed)
    {
        if (changed)
        {
            Refresh();
        }

        if (result.Line is { } line)
        {
            Say(line);
        }

        if (result.Command is { } command)
        {
            _table.Submit(command);
        }
    }

    /// <summary>Where the Keys go, and how many are there, once the Sanctuary is found.</summary>
    private (Cell Hall, int Keys)? Sanctuary() =>
        Game.SanctuaryHall is { } hall ? (hall, Game.KeysDeposited) : null;

    /// <summary>
    /// The way a command leaves its player facing, if it turns them — so the first
    /// person view has somewhere to look besides straight into the wall they arrived
    /// from. Purely presentational, and found the same way by every peer as it replays
    /// the same commands, so nothing needs to travel for it.
    /// </summary>
    private static Direction? Heading(GameCommand command) => command switch
    {
        Move move => move.Direction,
        Explore explore => explore.Direction,
        Reveal reveal => reveal.Direction,
        Run { Steps: [.., var last] } => last,
        _ => null,
    };

    /// <summary>
    /// Finds again which way everyone faces in a game picked up. The record holds the
    /// commands but not who played them, so they are played once more on a game of its
    /// own, noting whose turn each one fell in.
    /// </summary>
    private void RecallFacing()
    {
        if (_table.Record is not { Commands.Count: > 0 } record)
        {
            return;
        }

        var sheets = record.Party.Select(ExplorerRoster.Find).OfType<ExplorerSheet>();
        var past = GameState.NewGame(sheets, record.Seed, record.Difficulty);

        foreach (var command in record.Commands.Select(CommandCodec.Decode).OfType<GameCommand>())
        {
            // A command that turns someone is only ever the current explorer's.
            if (Heading(command) is { } direction)
            {
                _view.Faced(past.CurrentExplorer.Id, direction);
            }

            past.Execute(command);
        }
    }

    /// <summary>A command was played on this machine's game: keep it, then show it.</summary>
    private void OnSettled(ExplorerId actor, GameCommand command, IReadOnlyList<GameEvent> events)
    {
        Save();
        if (Heading(command) is { } direction)
        {
            _view.Faced(actor, direction);
        }

        Refresh(events);
        Chronicle(actor, command, events);
    }

    /// <summary>Saves the game on the machine that keeps it; a finished game leaves no
    /// save behind.</summary>
    private void Save()
    {
        if (_table.KeepsTheGame && Game.IsOver)
        {
            SaveGame.Delete();
            return;
        }

        SaveNow();
    }

    /// <summary>Only a host is told of an unreadable request, and only a client can
    /// drift: the second is the serious one.</summary>
    private void Log(string line)
    {
        if (_table.IsHost)
        {
            GD.PushWarning(line);
        }
        else
        {
            GD.PushError(line);
        }
    }

    // -------------------------------------------------------------- the table

    /// <summary>The host may still be leaving the lobby, so keep saying we are here
    /// until it answers.</summary>
    private void KnockUntilSeated()
    {
        var knock = new Godot.Timer { Name = "Knock", WaitTime = SeatingCall, Autostart = true };
        knock.Timeout += () =>
        {
            if (_table.Begun)
            {
                knock.QueueFree();
                return;
            }

            _table.Knock();
        };

        AddChild(knock);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Request(string line) => _table.OnRequest(Multiplayer.GetRemoteSenderId(), line);

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Play(string line, long fingerprint) => _table.OnPlay(line, fingerprint);

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Refused(string reason) => _table.OnRefused(reason);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AtTheTable(int commands) => _table.OnKnock(Multiplayer.GetRemoteSenderId(), commands);

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Begin() => _table.OnBegin();

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Seats(string party) => _table.OnSeats(party);

    /// <summary>The table's messages, sent as RPCs: the table's own from this node, the
    /// ones that must find a player anywhere from <see cref="Net"/>.</summary>
    private sealed class Link(AppRoot table) : ITableLink
    {
        public int PeerCount => table.Multiplayer.GetPeers().Length;

        public void Request(string line) => table.RpcId(Seat.HostPeer, nameof(AppRoot.Request), line);

        public void Refuse(long peer, string reason) => table.RpcId(peer, nameof(AppRoot.Refused), reason);

        public void Play(string line, long fingerprint) => table.Rpc(nameof(AppRoot.Play), line, fingerprint);

        public void Knock(int commands) => table.RpcId(Seat.HostPeer, nameof(AppRoot.AtTheTable), commands);

        public void Begin(long? peer)
        {
            if (peer is { } one)
            {
                table.RpcId(one, nameof(AppRoot.Begin));
            }
            else
            {
                table.Rpc(nameof(AppRoot.Begin));
            }
        }

        public void Seats(string party) => table.Rpc(nameof(AppRoot.Seats), party);

        public void HandGame(long peer, string record, string party) => Net.Instance?.HandGame(peer, record, party);

        public void AskForResync() => Net.Instance?.AskForResync();
    }

    /// <summary>A player dropped out.</summary>
    private void Abandoned(long peer) => _table.PeerLeft(peer);

    /// <summary>When the game was last written to disk, if it has been this session.</summary>
    private DateTime? _savedAt;

    private void ToggleMenu()
    {
        var note = !_table.KeepsTheGame
            ? "C'est l'hôte qui sauvegarde la partie."
            : Game.IsOver
                ? "La partie est terminée : il n'y a plus rien à reprendre."
                : _savedAt is { } at
                    ? $"Sauvegarde automatique après chaque action — dernière à {at:HH:mm:ss}. Tu la retrouveras sous « Reprendre la partie » à l'accueil."
                    : "Sauvegarde automatique après chaque action. Tu la retrouveras sous « Reprendre la partie » à l'accueil.";

        _hud.ToggleMenu(note, _table.KeepsTheGame && !Game.IsOver);
        SyncLook();
    }

    /// <summary>Writes the game now, if this machine keeps it and it is not over.</summary>
    private bool SaveNow()
    {
        if (!_table.KeepsTheGame || Game.IsOver)
        {
            return false;
        }

        SaveGame.Write(_table.Record!);
        _savedAt = DateTime.Now;
        return true;
    }

    private void OnMenu(string choice)
    {
        switch (choice)
        {
            case "open" or "resume":
                ToggleMenu();
                break;

            case "save":
                _hud.Toast(SaveNow() ? "Partie sauvegardée." : "Rien à sauvegarder.");
                ToggleMenu();
                break;

            case "help":
                ToggleMenu();
                _hud.ToggleHelp();
                break;

            case "home":
                SaveNow();
                Multiplayer.MultiplayerPeer?.Close();
                GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
                break;

            case "quit":
                SaveNow();
                GetTree().Quit();
                break;
        }
    }

    /// <summary>The host left: the table closes, and everyone goes home.</summary>
    private void HostGone()
    {
        _table.HostGone();
        GetTree().CreateTimer(3.0).Timeout += () => GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
    }

    /// <summary>Lights the board, the cell aimed at standing out.</summary>
    private void Light(Cell? aimed) => _highlights.Render(Hints(), aimed, _view.Inside);

    /// <summary>
    /// Whether the question on the table is one the board itself shows — a tile
    /// waiting to be turned, a Guardian about to stir in one pocket or another — and
    /// this machine is the one being asked.
    /// </summary>
    private bool Weighing =>
        Game.Pending is { Kind: DecisionKind.TileOrientation or DecisionKind.GuardianAwakening }
        && Mine
        && _table.Begun;

    /// <summary>Goes a notch through the answers, either way round.</summary>
    private void Turn(int notches)
    {
        if (Game.Pending is not { } decision)
        {
            return;
        }

        var count = decision.Options.Count;
        ShowOption((((_option + notches) % count) + count) % count);
    }

    /// <summary>
    /// Lays another of the pending arbitration's answers out on the board. Only the
    /// picture changes: nothing is played until the option is taken — and only for
    /// the player being asked, so a spectator never sees a tile that is not there.
    /// </summary>
    private void ShowOption(int option)
    {
        if (Game.Pending is not { } decision || option < 0 || option >= decision.Options.Count
            || !Mine)
        {
            return;
        }

        _option = option;
        _board.Render(Game.Board, Previewed(), rubble: Game.Rubble, sanctuary: Sanctuary(), flooded: Game.Flooded);
        _tokens.Render(Game, _view.Inside ? Due : null, Stirring());
        _hud.Highlight(_option);
        AimAtAnswer();
    }

    /// <summary>
    /// The tile the temple is being asked about, turned the way the option under
    /// consideration would turn it — there is nothing to show for the other questions,
    /// whose answers are already on the table.
    /// </summary>
    private (Cell Cell, PlacedTile Tile)? Previewed() =>
        Game.Pending is { } decision
        && Mine
        && decision.Options[_option] is { Cell: { } cell, Tile: { } tile }
            ? (cell, tile)
            : null;

    /// <summary>
    /// The Guardian pocket being weighed up, where the meeple stands while the player
    /// makes up their mind. The other questions about Guardians are about ones already
    /// on the table, and have nothing to put there.
    /// </summary>
    private Cell? Stirring() =>
        Game.Pending is { Kind: DecisionKind.GuardianAwakening } decision && Mine
            ? decision.Options[_option].Cell
            : null;

    /// <param name="justHappened">
    /// The events the command just settled produced, if this call follows one — a
    /// trap that sprang, a ruin that came down — passed straight to the board so the
    /// tile in question can show it happening instead of just landing in its new
    /// state. Left out for a redraw that answers no command of its own: a fresh seat
    /// at the table, a camera toggle, a decision preview.
    /// </param>
    private void Refresh(IReadOnlyList<GameEvent>? justHappened = null)
    {
        // A fresh question is shown with its first answer laid out; an answered one
        // leaves nothing hanging over the board.
        _option = 0;

        _hand.CatchUp(Mine);

        _board.Render(Game.Board, Previewed(), justHappened, Game.Rubble, Sanctuary(), Game.Flooded);
        _soundscape.Mood(Game);
        _tokens.Render(Game, _view.Inside ? Due : null, Stirring());

        // The camera first: the dice are thrown where it can see them, and in first
        // person it decides what the crosshair rests on.
        var aimed = _view.Frame(Due, Game.Explorers[Due.Value].Cell, Game.Board.Tiles.Keys);

        if (justHappened is not null)
        {
            _choreographer.Play(
                justHappened,
                _board,
                _tokens,
                _hud.Cue,
                Game.CurrentExplorer.Id,
                explorer => _view.Throw(Game.Explorers[explorer.Value].Cell),
                _soundscape.At);
        }

        Light(aimed);
        ShowHud();
        SyncLook();
        SettlePad();
    }

    private void ShowHud()
    {
        _hud.SetAiming(_view.Inside);
        _hud.Show(Game, Mine && _table.Begun, Notice(), _hand);

        // Nothing is badged for a table watching someone else turn a tile: the board
        // in front of them is bare, and a badge would point at a tile that isn't there.
        _hud.Highlight(Mine ? _option : -1);
    }

    private void ToggleView()
    {
        _view.Toggle();

        // A full redraw, not just a camera move: which meeples are drawn, which cell
        // the crosshair rests on and which legend the hint line shows all depend on
        // the view.
        Refresh();
    }

    /// <summary>The look is free while a move can be made: a decision needs a button a
    /// cursor locked at the centre of the screen could never reach.</summary>
    private void SyncLook() =>
        _view.MayLook = _table.Begun && !Game.IsOver && Game.Pending is null && !_hud.MenuOpen;

    /// <summary>Who the table is waiting on, when there is more than one player.</summary>
    private string Notice()
    {
        if (!_table.IsOnline)
        {
            return string.Empty;
        }

        if (!_table.Begun)
        {
            return "En attente des autres joueurs…";
        }

        var name = Game.Explorers[Due.Value].Name;
        var asking = Game.Pending is not null;

        return (Mine, asking) switch
        {
            (true, true) => "À toi de trancher.",
            (true, false) => "À toi de jouer.",
            (false, true) => $"{name} doit trancher.",
            (false, false) => $"Au tour de {name}.",
        };
    }

    /// <summary>
    /// The cells to light: the answers to a pending arbitration, otherwise whatever the
    /// card in hand points at. Nothing at all for a table only watching.
    /// </summary>
    private Dictionary<Cell, HighlightView.Hint> Hints()
    {
        var hints = new Dictionary<Cell, HighlightView.Hint>();

        if (Game.IsOver || !_table.Begun || !Mine)
        {
            return hints;
        }

        // An arbitration takes the board over: only its own answers are worth pointing at.
        if (Game.Pending is { } decision)
        {
            foreach (var option in decision.Options)
            {
                if (option.Cell is { } cell)
                {
                    hints[cell] = HighlightView.Hint.Choice;
                }
            }

            return hints;
        }

        foreach (var (cell, aim) in _hand.Targets)
        {
            hints[cell] = aim switch
            {
                Aim.Unknown => HighlightView.Hint.Unknown,
                Aim.Rubble => HighlightView.Hint.Rubble,
                Aim.Ally => HighlightView.Hint.Ally,
                Aim.Enemy => HighlightView.Hint.Enemy,
                _ => HighlightView.Hint.Step,
            };
        }

        return hints;
    }

    /// <summary>Keeps the last few lines of the story on screen.</summary>
    private void Say(string line)
    {
        _log.Enqueue(line);

        while (_log.Count > LogDepth)
        {
            _log.Dequeue();
        }

        _hud.Say(string.Join('\n', _log));
    }

    /// <summary>
    /// One line of the log per command: who did what, then whatever came of it —
    /// « Le Guide révèle — tuile révélée : un Pont ». A plain step says just that.
    /// </summary>
    private void Chronicle(ExplorerId actor, GameCommand command, IReadOnlyList<GameEvent> events)
    {
        var what = command switch
        {
            Move => "se déplace",
            Run => "court",
            Reveal => "révèle",
            Explore => "explore",
            Heal => "soigne",
            Dig => "creuse",
            Attack => "attaque",
            PickUpItem => "ramasse",
            DropItem => "pose son objet",
            Overexert => "se dépasse",
            EndTurn => "finit son tour",
            Decide => "tranche",
            UseAbility use => $"joue {AbilityName(use.Ability)}",
            _ => "agit",
        };

        var told = Describe(events.Where(e => e is not AbilityUsed used || command is not UseAbility { } use || use.Ability != used.Ability).ToList());
        Say($"{Game.Explorers[actor.Value].Name} {what}{(told.Length > 0 ? $" — {told}" : "")}");
    }

    private static string AbilityName(string id) =>
        ExplorerRoster.All.SelectMany(sheet => new[] { sheet.First, sheet.Second })
            .FirstOrDefault(ability => ability.Id == id)?.Name ?? id;

    /// <summary>The events of a command, in a line, most interesting first.</summary>
    private static string Describe(IReadOnlyList<GameEvent> events) =>
        string.Join("   ·   ", events.Select(Tell).Where(line => line is not null));

    private static string? Tell(GameEvent @event) => @event switch
    {
        TileRevealed revealed => $"tuile révélée : {Say(revealed.Tile.Kind)}",
        TrapSprung trap => $"{Say(trap.Trap)} déclenché !",
        AbilityUsed used => AbilityName(used.Ability),
        HealthRegained regained => $"+{regained.Amount} ♥",
        GuardianEliminated => "un Gardien tombe",
        ShieldRaised => "Bouclier levé",
        ShieldLowered => "Bouclier baissé",
        TileConsolidated => "tuile consolidée",
        WallDemolished => "un mur tombe",
        TileReturned returned => $"{Say(returned.Tile.Kind)} retourne au sac",
        HealthLost lost => $"−{lost.Amount} ♥",
        ExplorerWentDown => "à terre !",
        GuardianAppeared => "un Gardien s'éveille",
        GuardianAttacked => "un Gardien frappe",
        RuinsCollapsed => "les ruines s'effondrent",
        SanctuaryFound => "le Sanctuaire est découvert",
        KeyDeposited deposited => $"{deposited.Total}ᵉ Clé déposée",
        ArtefactRevealed => "l'Artefact apparaît",
        CurseFell => "LA MALÉDICTION S'ABAT",
        VolcanoReady => "le volcan est prêt à exploser",
        VolcanoErupted => "LE VOLCAN ENTRE EN ÉRUPTION",
        ExplorerKilled => "englouti par la lave",
        ExplorerEscaped escaped => escaped.WithArtefact ? "sorti avec l'Artefact !" : "sorti du temple",
        GameEnded ended => $"FIN DE PARTIE — {ended.Outcome}",
        PerilRolled peril => $"Péril : {peril.Face.Name()}",
        DecisionRequired required => $"à trancher : {required.Decision.Prompt}",
        DecisionMade made => $"choix : {made.Chosen.Label}",
        _ => null,
    };

    private static string Say(TileKind kind) => kind switch
    {
        TileKind.Normal => "une galerie",
        TileKind.Bridge => "un Pont",
        TileKind.Key => "une Clé",
        TileKind.Lava => "une coulée de Lave",
        TileKind.SpikeTrap => "un piège à Pics",
        TileKind.DartTrap => "un piège à Fléchettes",
        TileKind.Ruins => "une Ruine",
        TileKind.Guardian => "une case Gardien",
        TileKind.Journal => "un Journal",
        TileKind.Entrance => "l'Entrée",
        TileKind.Sanctuary => "le Sanctuaire",
        _ => kind.ToString(),
    };
}
