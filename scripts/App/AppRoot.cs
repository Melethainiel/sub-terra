using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;
using SubTerra.Core.Tiles;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Drives a game from the keyboard and mouse. It owns this machine's
/// <see cref="GameState"/> and redraws the board after each command, handing the
/// board whatever events the command produced so a tile can show what just
/// happened to it.
/// </summary>
/// <remarks>
/// On a networked table every peer runs the same game from the same seed and applies
/// the same commands in the same order. Nothing of the state itself travels: the host
/// validates a command and relays the one line of text that describes it, and each
/// peer replays it. A fingerprint rides along so a divergence is heard about rather
/// than lived with.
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

    /// <summary>How this machine currently looks at the temple. Purely local — every
    /// peer at the table is free to pick its own, so it never travels as a command.</summary>
    private enum ViewMode
    {
        Overview,
        Fps,
    }

    /// <summary>An adult's eyes above the floor, under a 2.25 m vault.</summary>
    private const float EyeHeight = 1.6f;

    /// <summary>Where a look resets to: tipped down a little, not level. That keeps
    /// <see cref="CellUnder"/>'s floor raycast working and the floor's highlight
    /// patches in view until the mouse looks somewhere else.</summary>
    private const float FpsRestPitchDegrees = -12f;

    private const float FpsFov = 78f;

    /// <summary>Degrees the look turns per pixel of mouse motion.</summary>
    private const float LookSensitivity = 0.12f;

    private const float LookPitchMin = -75f;

    private const float LookPitchMax = 60f;

    private readonly Queue<string> _log = [];

    /// <summary>Host only: the peers that have the temple on screen.</summary>
    private readonly HashSet<long> _seated = [];

    /// <summary>The way each explorer was last seen walking, dug, or turned to
    /// reveal — purely presentational, and rebuilt the same way by every peer as it
    /// replays the same commands, so nothing needs to travel for it.</summary>
    private readonly Dictionary<ExplorerId, Direction> _facing = [];

    private GameState _game = null!;

    /// <summary>The game so far, as a record: what is saved, and what a latecomer is
    /// handed. <c>null</c> for a scene run on its own with a throwaway party.</summary>
    private GameRecord? _record;

    /// <summary>The game so far, for a latecomer to be handed.</summary>
    public GameRecord Record => _record ?? GameRecord.Start(Session.Seed, Session.Difficulty, []);

    /// <summary>This machine's game, to read — for the dev tools that drive a table.</summary>
    internal GameState Game => _game;

    /// <summary>Plays a command as this machine's player would — for the dev tools that
    /// drive a table without a mouse.</summary>
    internal void Submit(GameCommand command) => Apply(command);

    /// <summary>Whether this machine may act now — for the same dev tools.</summary>
    internal bool IsDueHere => Session.Owns(Due) && _begun;
    private BoardView _board = null!;
    private TokenView _tokens = null!;
    private Choreographer _choreographer = null!;
    private Soundscape _soundscape = null!;
    private HighlightView _highlights = null!;
    private Hud _hud = null!;
    private Camera3D _camera = null!;
    private Atmosphere _atmosphere = null!;
    private DirectionalLight3D _sun = null!;
    private Cell? _hovered;

    /// <summary>Which answer to the pending arbitration is currently laid out on the
    /// board — the tile just drawn, turned the way that option would turn it.</summary>
    private int _option;

    /// <summary>
    /// The targeted action card currently in hand, waiting on a cell to point at —
    /// "move", "explore", "reveal", "dig" or "run" — or <c>null</c> when none is
    /// armed. Every other card fires the moment it is pressed; these need a second
    /// click on the board, the same two-step the printed cards ask for.
    /// </summary>
    private string? _armed;

    /// <summary>The directions Courir has built up so far, one click at a time — up
    /// to three, sent together as a single <see cref="Run"/> once the route is
    /// confirmed.</summary>
    private readonly List<Direction> _runSteps = [];

    private ViewMode _viewMode = Settings.DefaultViewIsFps ? ViewMode.Fps : ViewMode.Overview;

    /// <summary>
    /// How close the view from above has come: 0 frames the whole temple, 1 stands over
    /// the Explorer whose turn it is. Eased towards <see cref="_zoomTarget"/> each frame.
    /// </summary>
    private float _zoom;
    private float _zoomTarget;

    /// <summary>Where the zoomed view has been moved to, off the Explorer it follows.</summary>
    private Vector3 _pan;

    /// <summary>Whose turn the pan was set in: a new turn brings the view back to them.</summary>
    private ExplorerId? _panFor;

    private const float ZoomStep = 0.2f;

    /// <summary>How far above the table the fully zoomed camera stands.</summary>
    private const float CloseDistance = 5.5f;

    /// <summary>One press of an arrow key moves the zoomed view this far.</summary>
    private const float PanStep = 2f;
    private float _overviewFov;

    /// <summary>The look the mouse has built in FPS mode, and whose look it is — so a
    /// turn changing hands, or a step taken, resets it instead of leaving the camera
    /// pointed wherever the mouse last left it for nobody in particular.</summary>
    private float _lookYaw;
    private float _lookPitch;
    private ExplorerId? _lookSubject;

    /// <summary>Whether play has opened. A networked table waits for everybody.</summary>
    private bool _begun = true;

    public override void _Ready()
    {
        _camera = GetNode<Camera3D>("Camera3D");
        _overviewFov = _camera.Fov;
        _hud = GetNode<Hud>("Hud");

        _hud.ActionRequested += HandleAction;
        _hud.OptionChosen += option => Apply(new Decide(option));
        _hud.OptionPreviewed += ShowOption;
        _hud.CanReplay = !Session.IsOnline;
        _hud.MenuChosen += OnMenu;
        _hud.EndChosen += again =>
        {
            if (again && !Session.IsOnline)
            {
                // Same party, a temple they have not seen.
                Session.Seed = (ulong)System.Random.Shared.NextInt64();
                GetTree().ReloadCurrentScene();
                return;
            }

            Multiplayer.MultiplayerPeer?.Close();
            GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
        };

        _sun = GetNode<DirectionalLight3D>("Sun");
        _atmosphere = Atmosphere.In(this);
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

        var resumed = Session.Resume is not null;
        _game = NewGame();

        Refresh();
        Say(resumed ? "La partie reprend où elle s'était arrêtée." : "L'expédition entre dans le temple.");

        if (Net.Instance is { } net)
        {
            net.Table = this;
        }

        if (Session.IsOnline)
        {
            _listening = true;
            Multiplayer.ServerDisconnected += HostGone;
            OpenTable();
        }
    }

    /// <summary>Whether this table listens to the network coming and going.</summary>
    private bool _listening;

    public override void _ExitTree()
    {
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
    /// The party the lobby agreed on — or, when this scene is run on its own from the
    /// editor, the throwaway one the exported properties describe.
    /// </summary>
    private GameState NewGame()
    {
        // A game picked up — a save, or the game a latecomer is handed — is replayed
        // from its record, command by command, into the very same state.
        if (Session.Resume is { } record && record.Replay() is { } resumed)
        {
            Session.Resume = null;
            _record = record;
            return resumed;
        }

        Session.Resume = null;

        if (Session.IsHost)
        {
            Session.ForgetOrphans();
        }

        var party = Session.Sheets.ToList();

        if (party.Count >= ExplorerRoster.SmallestParty)
        {
            _record = GameRecord.Start(Session.Seed, Session.Difficulty, Session.Party.Select(seat => seat.SheetId));
            return GameState.NewGame(party, Session.Seed, Session.Difficulty);
        }

        var roster = Enumerable.Range(1, PartySize).Select(number => ($"Explorateur {number}", 5));
        return GameState.NewGame(roster, (ulong)Seed, Difficulty);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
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
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _armed is not null)
        {
            Disarm();
            GetViewport().SetInputAsHandled();
            return;
        }

        // With the pointer captured and invisible this is the only way out that
        // doesn't need the pointer back to work. It surfaces rather than toggles:
        // from underground you always come up, never the other way round.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
            && _viewMode == ViewMode.Fps)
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

        if (_game.IsOver || !_begun)
        {
            return;
        }

        // The view from above zooms: the wheel, unless it is turning what is being
        // weighed up (below), and + / − whatever is going on.
        if (_viewMode == ViewMode.Overview && Zooming(@event) is { } step)
        {
            _zoomTarget = Mathf.Clamp(_zoomTarget + step, 0f, 1f);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_viewMode == ViewMode.Overview && Panning(@event) is { } shift)
        {
            _pan += shift;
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

            case InputEventMouseMotion motion when _viewMode == ViewMode.Fps && ShouldCapture:
                Look(motion.Relative);
                break;

            // Looking through an Explorer's eyes with the pointer free — a decision
            // is open — is looking at a still image: no turning, and no hover from a
            // cursor that is nowhere near what the crosshair is on.
            case InputEventMouseMotion when _viewMode == ViewMode.Fps:
                break;

            case InputEventMouseMotion motion:
                Hover(CellUnder(motion.Position));
                break;

            case InputEventKey { Pressed: true, Echo: false } key when Bind(key.Keycode) is { } action:
                HandleAction(action);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click
                when CellUnder(_viewMode == ViewMode.Fps ? ScreenCentre() : click.Position) is { } cell:
                ClickOn(cell);
                GetViewport().SetInputAsHandled();
                break;

            // The other way to put a card back down without reaching for the keyboard.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } when _armed is not null:
                Disarm();
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>
    /// Turns the FPS look by a mouse delta — the crosshair stays screen-centre, the
    /// world turns under it instead. Repaints the hover highlight the same way a
    /// mouse move over the board does in the overview, so whatever is dead ahead is
    /// lit up before it is clicked.
    /// </summary>
    private void Look(Vector2 relative)
    {
        _lookYaw -= relative.X * LookSensitivity;
        _lookPitch = Mathf.Clamp(_lookPitch - relative.Y * LookSensitivity, LookPitchMin, LookPitchMax);

        _camera.RotationDegrees = new Vector3(_lookPitch, _lookYaw, 0f);
        Hover(CellUnder(ScreenCentre()));
    }

    private Vector2 ScreenCentre() => GetViewport().GetVisibleRect().Size / 2f;

    /// <summary>Every card, whether it came from a key or from a button.</summary>
    private static string? Bind(Key key) => key switch
    {
        Key.Space => "endturn",
        Key.A => "attack",
        Key.H => "heal",
        Key.O => "overexert",
        Key.D => "drop",
        Key.P => "pickup",
        Key.M => "move",
        Key.E => "explore",
        Key.R => "reveal",
        Key.C => "dig",
        Key.U => "run",
        Key.Key1 => "ability1",
        Key.Key2 => "ability2",
        _ => null,
    };

    /// <summary>Ordonner in hand: who has been picked to move, before where to.</summary>
    private ExplorerId? _orderee;

    /// <summary>The last grant <see cref="Refresh"/> saw, so it arms the granted card
    /// once per change rather than on every redraw.</summary>
    private GrantedActions? _lastGranted;

    private static string CardFor(GrantedAction action) => action switch
    {
        GrantedAction.Move => "move",
        GrantedAction.Reveal => "reveal",
        _ => "dig",
    };

    /// <summary>Whether the turn can pay for a common action — or an ability already has.</summary>
    private bool Affords(GrantedAction action, int cost) =>
        _game.Granted?.Action == action || _game.ActionPoints >= cost;

    /// <summary>The abilities the engine already plays that aim at another Explorer.
    /// Any other ability's column stays greyed until its turn comes.</summary>
    private static readonly HashSet<string> HealingAbilities = [AbilityIds.Guerir, AbilityIds.Ranimer];

    /// <summary>The ability behind the column <c>ability1</c> or <c>ability2</c>, for
    /// whoever's turn it is.</summary>
    private Ability? AbilityIn(string action) => (action, _game.CurrentExplorer.Sheet) switch
    {
        ("ability1", { } sheet) => sheet.First,
        ("ability2", { } sheet) => sheet.Second,
        _ => null,
    };

    /// <summary>
    /// Who a heal card reaches: plain Soigner for <c>heal</c>, or the healing ability
    /// in that column. <c>null</c> when the card is not a heal at all.
    /// </summary>
    private IEnumerable<ExplorerId>? HealTargetsFor(string action) => action switch
    {
        "heal" => _game.HealTargets(),
        _ when AbilityIn(action) is { } ability && HealingAbilities.Contains(ability.Id) => _game.HealTargets(ability.Id),
        _ => null,
    };

    /// <summary>The cards that need no target beyond the explorer's own tile — the
    /// rest are armed rather than played outright, see <see cref="ToggleArm"/>.</summary>
    private GameCommand? Command(string action) => action switch
    {
        "endturn" => new EndTurn(),
        "attack" => new Attack(),
        "overexert" => new Overexert(),
        "drop" => new DropItem(),
        "pickup" when _game.ItemsOn(_game.CurrentExplorer.Cell) is [var item, ..] => new PickUpItem(item),
        "pickup" => null,
        _ => null,
    };

    /// <summary>The cards that point somewhere on the board rather than firing on
    /// the spot: pressing one arms it, and it takes a click on a cell to play it.</summary>
    private static readonly HashSet<string> TargetedActions =
        ["move", "explore", "reveal", "dig", "run", "heal", "ability1", "ability2"];

    /// <summary>Where a card, from either the HUD or the keyboard, ends up: armed if
    /// it points somewhere, played on the spot otherwise.</summary>
    private void HandleAction(string action)
    {
        // Mending oneself is the usual case and has nowhere else to point: no need to
        // arm the card and click one's own tile for it.
        if (action == "heal" && _game.HealTargets().ToList() is [var only] && only == _game.CurrentExplorer.Id)
        {
            Apply(new Heal(only));
            return;
        }

        // An ability that aims at nobody is played on the spot; whatever it buys then
        // comes into hand on its own (see Refresh).
        if (AbilityIn(action) is { } ability && !HealingAbilities.Contains(ability.Id)
            && ability.Id != AbilityIds.Ordonner && !GameState.AimsAtACell(ability.Id))
        {
            Apply(new UseAbility(ability.Id));
            return;
        }

        if (TargetedActions.Contains(action))
        {
            ToggleArm(action);
            return;
        }

        Apply(Command(action));
    }

    /// <summary>
    /// Puts a targeted card in hand, or takes it back out. Pressing the card already
    /// armed either cancels it, or — mid-route on Courir — confirms what has been
    /// clicked so far rather than waiting for a third step.
    /// </summary>
    private void ToggleArm(string action)
    {
        if (_game.IsOver || _game.Pending is not null)
        {
            return;
        }

        if (NotYourTurn() is { } refusal)
        {
            Say(refusal);
            return;
        }

        if (_armed == action)
        {
            if (action == "run" && _runSteps.Count > 0)
            {
                SubmitRun();
            }
            else
            {
                Disarm();
            }

            return;
        }

        if (!CanArm(action))
        {
            Say("Rien à faire avec cette action pour l'instant.");
            return;
        }

        _armed = action;
        _runSteps.Clear();
        Refresh();
    }

    /// <summary>Puts whatever card is in hand back down, unplayed.</summary>
    private void Disarm()
    {
        _armed = null;
        _orderee = null;
        _runSteps.Clear();
        Refresh();
    }

    /// <summary>
    /// Whether a targeted card has anywhere to point right now — for comfort only:
    /// the engine is what actually decides once a command is sent.
    /// </summary>
    private bool CanArm(string action) => action switch
    {
        "move" => Affords(GrantedAction.Move, 1) && _game.Steps().Any(),
        "explore" => _game.ActionPoints >= 1 && _game.Exits().Any(),
        "reveal" => Affords(GrantedAction.Reveal, 1) && _game.Exits().Any(),
        "dig" => Affords(GrantedAction.Dig, 2) && _game.DigTargets().Any(),
        "run" => _game.ActionPoints >= 2 && _game.Steps().Any(),
        "heal" => HealTargetsFor(action)?.Any() ?? false,
        "ability1" or "ability2" => AbilityIn(action) is { } ability
            && (ability.Id switch
            {
                AbilityIds.Ordonner => _game.OrderTargets().Any(),
                _ when GameState.AimsAtACell(ability.Id) => _game.AbilityCells(ability.Id).Any(),
                _ when HealingAbilities.Contains(ability.Id) => _game.HealTargets(ability.Id).Any(),
                _ => _game.AbilityUnavailable(ability.Id) is null,
            }),
        _ => true,
    };

    /// <summary>
    /// One click: settle the tie the game is waiting on if there is one, otherwise
    /// play whatever card is currently armed against this cell. A card is spent the
    /// moment it is clicked, valid target or not — same as pointing at the wrong
    /// square on the table and being told so.
    /// </summary>
    private void ClickOn(Cell cell)
    {
        if (_game.Pending is { } decision)
        {
            // Every way of turning a drawn tile answers on the same cell, so a click
            // on the board takes the one it is showing rather than the first in the
            // list: what you see laid out is what you lay down.
            var option = decision.Options[_option].Cell == cell
                ? _option
                : decision.Options.ToList().FindIndex(candidate => candidate.Cell == cell);

            if (option >= 0)
            {
                Apply(new Decide(option));
                return;
            }

            Say($"{_game.Chooser(decision).Name} doit d'abord trancher.");
            return;
        }

        if (_armed is null)
        {
            Say("Choisis d'abord une action.");
            return;
        }

        var from = _game.CurrentExplorer.Cell;

        switch (_armed)
        {
            case "move":
                // Put down first: what the click plays may put a card straight back
                // in hand (an ability's second free action), and that one stays.
                Disarm();

                if (from.DirectionTo(cell) is { } moveDirection)
                {
                    Apply(new Move(moveDirection));
                }
                else
                {
                    Say($"{cell} n'est pas voisine de {from}.");
                }

                break;

            case "explore":
                // Put down first: what the click plays may put a card straight back
                // in hand (an ability's second free action), and that one stays.
                Disarm();

                if (from.DirectionTo(cell) is { } exploreDirection)
                {
                    Apply(new Explore(exploreDirection));
                }
                else
                {
                    Say($"{cell} n'est pas voisine de {from}.");
                }

                break;

            case "reveal":
                // Put down first: what the click plays may put a card straight back
                // in hand (an ability's second free action), and that one stays.
                Disarm();

                if (from.DirectionTo(cell) is { } revealDirection)
                {
                    Apply(new Reveal(revealDirection));
                }
                else
                {
                    Say($"{cell} n'est pas voisine de {from}.");
                }

                break;

            case "dig":
                // Unlike the others, a dig target may be the explorer's own tile —
                // no neighbour to check.
                Disarm();
                Apply(new Dig(cell));
                break;

            case "run":
                ContinueRun(cell);
                break;

            case "ability1" or "ability2" when AbilityIn(_armed)?.Id == AbilityIds.Ordonner:
                Order(cell);
                break;

            case "ability1" or "ability2" when AbilityIn(_armed) is { } aimed && GameState.AimsAtACell(aimed.Id):
                Disarm();

                if (_game.AbilityAt(aimed.Id, cell) is { } command)
                {
                    Apply(command);
                }
                else
                {
                    Say($"{aimed.Name} ne vise pas {cell}.");
                }

                break;

            case "heal" or "ability1" or "ability2":
                var armed = _armed;
                Disarm();
                HealOn(armed, cell);
                break;
        }
    }

    /// <summary>
    /// Ordonner takes two clicks: first the Explorer who is told to move, then the
    /// tile they are sent to.
    /// </summary>
    private void Order(Cell cell)
    {
        if (_orderee is not { } orderee)
        {
            var targets = _game.OrderTargets().ToHashSet();

            if (_game.Explorers.FirstOrDefault(e => e.Cell == cell && targets.Contains(e.Id)) is not { } picked)
            {
                Say("Personne ici à qui donner un ordre.");
                return;
            }

            _orderee = picked.Id;
            Say($"Où envoyer {picked.Name} ?");
            Refresh();
            return;
        }

        var from = _game.Explorers[orderee.Value].Cell;
        Disarm();

        if (from.DirectionTo(cell) is { } direction && _game.StepsOf(orderee).Contains(direction))
        {
            Apply(new UseAbility(AbilityIds.Ordonner, orderee, direction));
        }
        else
        {
            Say($"{cell} n'est pas un pas possible depuis {from}.");
        }
    }

    /// <summary>
    /// Plays the armed heal on whoever stands on <paramref name="cell"/> and can be
    /// reached — the most hurt of them if the tile is crowded, since that is who a
    /// player pointing at it almost always means.
    /// </summary>
    private void HealOn(string action, Cell cell)
    {
        var reachable = HealTargetsFor(action)?.ToHashSet() ?? [];
        var patient = _game.Explorers
            .Where(explorer => explorer.Cell == cell && reachable.Contains(explorer.Id))
            .OrderBy(explorer => explorer.Health)
            .FirstOrDefault();

        if (patient is null)
        {
            Say("Personne à soigner sur cette case.");
            return;
        }

        Apply(action == "heal"
            ? new Heal(patient.Id)
            : new UseAbility(AbilityIn(action)!.Id, patient.Id));
    }

    /// <summary>
    /// One more step of Courir's route. Where the route would stand after the steps
    /// already clicked is worked out from geometry alone — the engine is the one
    /// that checks each step is actually open once the route is sent — so only the
    /// very first step is shown as a hint on the board; the rest trust the click.
    /// </summary>
    private void ContinueRun(Cell cell)
    {
        var projected = _game.CurrentExplorer.Cell;

        foreach (var step in _runSteps)
        {
            projected = projected.Neighbour(step);
        }

        if (projected.DirectionTo(cell) is not { } direction)
        {
            Say($"{cell} n'est pas voisine de {projected}.");
            Disarm();
            return;
        }

        _runSteps.Add(direction);

        if (_runSteps.Count >= 3)
        {
            SubmitRun();
            return;
        }

        Refresh();
    }

    /// <summary>Sends whatever of Courir's route has been clicked so far as one command.</summary>
    private void SubmitRun()
    {
        // Put down before playing, as every card does: a redraw after the command
        // would cut its playback short.
        var route = new Run([.. _runSteps]);
        Disarm();
        Apply(route);
    }

    /// <summary>
    /// A command from this machine's player. Alone, it is played on the spot; on a
    /// networked table it goes to the host, who is the only one allowed to decide that
    /// it happened.
    /// </summary>
    private void Apply(GameCommand? command)
    {
        if (command is null)
        {
            Say("Rien à faire ici.");
            return;
        }

        if (NotYourTurn() is { } refusal)
        {
            Say(refusal);
            return;
        }

        if (!Session.IsOnline || Session.IsHost)
        {
            Settle(command);
            return;
        }

        RpcId(Session.HostPeer, nameof(Request), CommandCodec.Encode(command));
    }

    /// <summary>
    /// Whoever is due to act: the chooser while an arbitration stands, the explorer
    /// whose turn it is otherwise.
    /// </summary>
    private ExplorerId Due => _game.Pending is { } decision ? decision.Chooser : _game.CurrentExplorer.Id;

    /// <summary>
    /// Where an explorer's dice land, and from which side they come. From above, on
    /// their tile in front of the figures, thrown from the camera's side of the table;
    /// through someone's eyes, smaller and a couple of paces ahead, where it can be seen.
    /// </summary>
    private (Vector3 Landing, Vector3 Toward, float Size) ThrowFor(ExplorerId explorer)
    {
        // The camera looks down its -Z: its +Z, flattened, points back at the players.
        var toViewer = _camera.GlobalBasis.Z;
        toViewer.Y = 0f;
        toViewer = toViewer.LengthSquared() > 0.001f ? toViewer.Normalized() : Vector3.Back;

        if (_viewMode == ViewMode.Fps)
        {
            // At an Explorer's own scale, far enough ahead to fall in the middle of the view.
            var ahead = -toViewer;
            var feet = _camera.GlobalPosition with { Y = 0f };
            return (feet + ahead * 2.2f, toViewer, Dice.Size * 0.6f);
        }

        return (BoardView.ToWorld(_game.Explorers[explorer.Value].Cell) + toViewer * 0.55f, toViewer, Dice.Size);
    }

    /// <summary>Where the Keys go, and how many are there, once the Sanctuary is found.</summary>
    private (Cell Hall, int Keys)? Sanctuary() =>
        _game.SanctuaryHall is { } hall ? (hall, _game.KeysDeposited) : null;

    private string? NotYourTurn() =>
        Session.Owns(Due) ? null : $"C'est à {_game.Explorers[Due.Value].Name} de jouer.";

    /// <summary>
    /// Remembers which way an explorer was facing when they last moved, dug in a
    /// direction, or turned to reveal a tile — so the FPS view has somewhere to look
    /// besides straight into the wall they arrived from.
    /// </summary>
    private void TrackFacing(ExplorerId actor, GameCommand command)
    {
        var facing = command switch
        {
            Move move => move.Direction,
            Explore explore => explore.Direction,
            Reveal reveal => reveal.Direction,
            Run { Steps: [.., var last] } => last,
            _ => (Direction?)null,
        };

        if (facing is { } direction)
        {
            _facing[actor] = direction;

            // The mouse may have turned this explorer's look elsewhere since the
            // last step; walking a new way re-centres it, same as the direction.
            if (_lookSubject == actor)
            {
                ResetLook(actor);
            }
        }
    }

    /// <summary>The host's word: it plays the command and tells everyone else to.</summary>
    private void Settle(GameCommand command)
    {
        var actor = Due;
        var result = _game.Execute(command);

        if (!result.Accepted)
        {
            Say(result.Rejection ?? "Impossible.");
            return;
        }

        Remember(command);
        TrackFacing(actor, command);
        Refresh(result.Events);
        Chronicle(actor, command, result.Events);

        if (Session.IsOnline)
        {
            Rpc(nameof(Play), CommandCodec.Encode(command), _game.Fingerprint);
        }
    }

    /// <summary>
    /// Adds a settled command to the record and, on the machine that owns the game —
    /// alone, or hosting — saves it; a finished game leaves no save behind.
    /// </summary>
    private void Remember(GameCommand command)
    {
        if (_record is null)
        {
            return;
        }

        _record = _record.With(command);

        if (!Session.IsHost)
        {
            return;
        }

        if (_game.IsOver)
        {
            SaveGame.Delete();
        }
        else
        {
            SaveGame.Write(_record);
            _savedAt = DateTime.Now;
        }
    }

    /// <summary>A client asking the host for something. Anything here is suspect.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Request(string line)
    {
        var sender = Multiplayer.GetRemoteSenderId();

        if (CommandCodec.Decode(line) is not { } command)
        {
            GD.PushWarning($"Commande illisible de {sender} : {line}");
            return;
        }

        var actor = Due;

        if (Session.SeatOf(actor)?.Peer != sender)
        {
            RpcId(sender, nameof(Refused), "Ce n'est pas à vous de jouer.");
            return;
        }

        var result = _game.Execute(command);

        if (!result.Accepted)
        {
            RpcId(sender, nameof(Refused), result.Rejection ?? "Impossible.");
            return;
        }

        Remember(command);
        TrackFacing(actor, command);
        Refresh(result.Events);
        Chronicle(actor, command, result.Events);
        Rpc(nameof(Play), line, _game.Fingerprint);
    }

    /// <summary>
    /// The host says this happened. Every peer replays it on its own game — same seed,
    /// same commands, same temple — and checks it landed on the same state.
    /// </summary>
    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Play(string line, long fingerprint)
    {
        if (CommandCodec.Decode(line) is not { } command)
        {
            return;
        }

        var actor = Due;
        var result = _game.Execute(command);

        Remember(command);
        TrackFacing(actor, command);
        Refresh(result.Events);
        Chronicle(actor, command, result.Events);

        if (_game.Fingerprint != fingerprint)
        {
            // Rather than play on a game that is no longer the host's, take the host's.
            GD.PushError($"Désynchronisation après « {line} » : resynchronisation.");
            Say("Désynchronisation avec l'hôte : la partie est rechargée depuis la sienne.");
            Net.Instance?.AskForResync();
        }
    }

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Refused(string reason) => Say(reason);

    // -------------------------------------------------------------- the table

    /// <summary>
    /// Nobody plays until everyone has the temple on screen: a command sent to a peer
    /// still loading would be lost, and a lost command is a divergence.
    /// </summary>
    private void OpenTable()
    {
        _begun = false;
        Multiplayer.PeerDisconnected += Abandoned;

        if (Session.IsHost)
        {
            Seat(Session.LocalPeer);
            return;
        }

        // The host may still be leaving the lobby, so keep saying it until it answers.
        var knock = new Godot.Timer { Name = "Knock", WaitTime = SeatingCall, Autostart = true };
        knock.Timeout += () =>
        {
            if (_begun)
            {
                knock.QueueFree();
                return;
            }

            RpcId(Session.HostPeer, nameof(AtTheTable), _record?.Commands.Count ?? 0);
        };

        AddChild(knock);
        Refresh();
    }

    /// <summary>
    /// A peer is at the table, having played <paramref name="commands"/> commands. One
    /// that fell behind — the game moved on while it was still loading, and the
    /// commands sent meanwhile found no table — is handed the game again rather than
    /// let in to drift.
    /// </summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AtTheTable(int commands)
    {
        var peer = Multiplayer.GetRemoteSenderId();

        if (_record is { } record && commands != record.Commands.Count)
        {
            Net.Instance?.HandGame(peer, record);
            return;
        }

        Seat(peer);
    }

    private void Seat(long peer)
    {
        _seated.Add(peer);

        // A knock that crossed the answer: say it again to that peer alone.
        if (_begun)
        {
            if (peer != Session.LocalPeer)
            {
                RpcId(peer, nameof(Begin));
            }

            return;
        }

        if (_seated.Count <= Multiplayer.GetPeers().Length)
        {
            Refresh();
            return;
        }

        Rpc(nameof(Begin));
        Begin();
    }

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Begin()
    {
        _begun = true;
        Refresh();
        Say("Tout le monde est là. L'expédition commence.");
    }

    /// <summary>
    /// A player who drops out would otherwise take their Explorers' turns with them.
    /// The host picks up their seats so the expedition can go on.
    /// </summary>
    private void Abandoned(long peer)
    {
        if (!Session.IsHost)
        {
            return;
        }

        Session.HandOver(peer);
        Rpc(nameof(Seats), Session.Encode(Session.Party));
        Refresh();
        Say($"Le joueur {peer} a quitté la table ; l'hôte reprend ses Explorateurs.");
    }

    /// <summary>When the game was last written to disk, if it has been this session.</summary>
    private DateTime? _savedAt;

    /// <summary>Whether this machine keeps the game: alone, or hosting — a client's
    /// game is the host's to save.</summary>
    private bool KeepsTheGame => Session.IsHost && _record is not null;

    private void ToggleMenu()
    {
        var note = !KeepsTheGame
            ? "C'est l'hôte qui sauvegarde la partie."
            : _game.IsOver
                ? "La partie est terminée : il n'y a plus rien à reprendre."
                : _savedAt is { } at
                    ? $"Sauvegarde automatique après chaque action — dernière à {at:HH:mm:ss}. Tu la retrouveras sous « Reprendre la partie » à l'accueil."
                    : "Sauvegarde automatique après chaque action. Tu la retrouveras sous « Reprendre la partie » à l'accueil.";

        _hud.ToggleMenu(note, KeepsTheGame && !_game.IsOver);
        SyncMouseMode();
    }

    /// <summary>Writes the game now, if this machine keeps it and it is not over.</summary>
    private bool SaveNow()
    {
        if (!KeepsTheGame || _game.IsOver)
        {
            return false;
        }

        SaveGame.Write(_record!);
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

    /// <summary>Someone took up seats the host had been minding: everyone is told.</summary>
    public void SeatsChanged()
    {
        Rpc(nameof(Seats), Session.Encode(Session.Party));
        Refresh();
        Say("Un joueur revient et reprend ses Explorateurs.");
    }

    /// <summary>The host left: there is no table any more to play at.</summary>
    private void HostGone()
    {
        Say("L'hôte a quitté la partie.");
        _begun = false;
        Refresh();
        GetTree().CreateTimer(3.0).Timeout += () => GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");
    }

    [Rpc(CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Seats(string party)
    {
        Session.Party = Session.Decode(party);
        Refresh();
    }

    private void Hover(Cell? cell)
    {
        if (cell == _hovered)
        {
            return;
        }

        _hovered = cell;
        _highlights.Render(Hints(), _hovered, _viewMode == ViewMode.Fps);
    }

    /// <summary>
    /// Whether the question on the table is one the board itself shows — a tile
    /// waiting to be turned, a Guardian about to stir in one pocket or another — and
    /// this machine is the one being asked.
    /// </summary>
    /// <summary>How much an input zooms the view from above in (+) or out (−), if it does.</summary>
    private float? Zooming(InputEvent @event) => @event switch
    {
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } when !Weighing => ZoomStep,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } when !Weighing => -ZoomStep,
        InputEventKey { Pressed: true, Keycode: Key.Equal or Key.KpAdd or Key.Plus } => ZoomStep,
        InputEventKey { Pressed: true, Keycode: Key.Minus or Key.KpSubtract } => -ZoomStep,
        _ => null,
    };

    /// <summary>How far an input moves the zoomed view, if it does: the arrow keys, or a
    /// drag with the middle button — scaled so the table follows the pointer.</summary>
    private Vector3? Panning(InputEvent @event)
    {
        if (_zoom < 0.05f)
        {
            return null;
        }

        return @event switch
        {
            InputEventKey { Pressed: true, Keycode: Key.Left } => new Vector3(-PanStep, 0f, 0f),
            InputEventKey { Pressed: true, Keycode: Key.Right } => new Vector3(PanStep, 0f, 0f),
            InputEventKey { Pressed: true, Keycode: Key.Up } => new Vector3(0f, 0f, -PanStep),
            InputEventKey { Pressed: true, Keycode: Key.Down } => new Vector3(0f, 0f, PanStep),
            InputEventMouseMotion { ButtonMask: MouseButtonMask.Middle } drag =>
                new Vector3(-drag.Relative.X, 0f, -drag.Relative.Y) * (_camera.GlobalPosition.Y / 450f),
            _ => null,
        };
    }

    public override void _Process(double delta)
    {
        if (_viewMode != ViewMode.Overview)
        {
            return;
        }

        // A new turn brings the zoomed view back over whoever it now belongs to.
        if (_panFor != Due)
        {
            _panFor = Due;
            _pan = Vector3.Zero;
        }

        var eased = Mathf.Lerp(_zoom, _zoomTarget, 1f - Mathf.Exp(-12f * (float)delta));
        var moved = Mathf.Abs(eased - _zoom) > 0.0005f || _pan != _framedPan;
        _zoom = Mathf.Abs(eased - _zoomTarget) < 0.001f ? _zoomTarget : eased;

        if (moved)
        {
            FrameBoard();
        }
    }

    /// <summary>The pan the camera was last framed with.</summary>
    private Vector3 _framedPan;

    private bool Weighing =>
        _game.Pending is { Kind: DecisionKind.TileOrientation or DecisionKind.GuardianAwakening }
        && Session.Owns(Due)
        && _begun;

    /// <summary>Goes a notch through the answers, either way round.</summary>
    private void Turn(int notches)
    {
        if (_game.Pending is not { } decision)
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
        if (_game.Pending is not { } decision || option < 0 || option >= decision.Options.Count
            || !Session.Owns(Due))
        {
            return;
        }

        _option = option;
        _board.Render(_game.Board, Previewed(), rubble: _game.Rubble, sanctuary: Sanctuary());
        _tokens.Render(_game, _viewMode == ViewMode.Fps ? Due : null, Stirring());
        _hud.Highlight(_option);
    }

    /// <summary>
    /// The tile the temple is being asked about, turned the way the option under
    /// consideration would turn it — there is nothing to show for the other questions,
    /// whose answers are already on the table.
    /// </summary>
    private (Cell Cell, PlacedTile Tile)? Previewed() =>
        _game.Pending is { } decision
        && Session.Owns(Due)
        && decision.Options[_option] is { Cell: { } cell, Tile: { } tile }
            ? (cell, tile)
            : null;

    /// <summary>
    /// The Guardian pocket being weighed up, where the meeple stands while the player
    /// makes up their mind. The other questions about Guardians are about ones already
    /// on the table, and have nothing to put there.
    /// </summary>
    private Cell? Stirring() =>
        _game.Pending is { Kind: DecisionKind.GuardianAwakening } decision && Session.Owns(Due)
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

        // Illuminer, Sprinter and Excaver buy a common action to take there and then:
        // its card is put straight in hand, and again after each one taken while any
        // are left. Only when what was granted changes, so Échap still puts it down —
        // and not while a question stands, or the tile being turned would swallow the
        // change and the card would never come back.
        if (_game.Granted != _lastGranted && _game.Pending is null)
        {
            _lastGranted = _game.Granted;

            if (_game.Granted is { } granted && Session.Owns(Due))
            {
                _armed = CardFor(granted.Action);
                _runSteps.Clear();
            }
        }

        // Checked after the grant: a free action with nowhere left to go is put
        // down like any other card.
        //
        // Whatever was armed answers a state of the game that has just moved on —
        // a decision came up, the turn changed hands, the last action point went —
        // so a card left in hand from before is put back down rather than trusted.
        if (_armed is not null && (_game.Pending is not null || !Session.Owns(Due) || !CanArm(_armed)))
        {
            _armed = null;
            _orderee = null;
            _runSteps.Clear();
        }

        _board.Render(_game.Board, Previewed(), justHappened, _game.Rubble, Sanctuary());
        _soundscape.Mood(_game);
        _tokens.Render(_game, _viewMode == ViewMode.Fps ? Due : null, Stirring());

        if (justHappened is not null)
        {
            _choreographer.Play(
                justHappened,
                _board,
                _tokens,
                _hud.Cue,
                _game.CurrentExplorer.Id,
                ThrowFor,
                _soundscape.At);
        }

        // Before the highlights: in the FPS view the camera decides what the
        // crosshair rests on, and that is the cell they have to light up.
        PositionCamera();
        _highlights.Render(Hints(), _hovered, _viewMode == ViewMode.Fps);
        _hud.Show(_game, Session.Owns(Due) && _begun, Notice(), _armed, CanArm);

        // Nothing is badged for a table watching someone else turn a tile: the board
        // in front of them is bare, and a badge would point at a tile that isn't there.
        _hud.Highlight(Session.Owns(Due) ? _option : -1);
        SyncMouseMode();
    }

    /// <summary>Local to this machine: which of the two ways it currently looks at
    /// the temple.</summary>
    private void ToggleView()
    {
        _viewMode = _viewMode == ViewMode.Overview ? ViewMode.Fps : ViewMode.Overview;
        _hud.SetAiming(_viewMode == ViewMode.Fps);

        // A full redraw, not just a camera move: which meeples are drawn, which cell
        // the crosshair rests on and which legend the hint line shows all depend on
        // the view, and all three were left as the other view had them.
        Refresh();
    }

    /// <summary>
    /// Whether the mouse should be locked to the window for a look, rather than free
    /// to click things: not while a decision needs a HUD button a captured, invisible
    /// cursor stuck at screen-centre could never reach, and not once nothing is being
    /// played any more.
    /// </summary>
    private bool ShouldCapture => _viewMode == ViewMode.Fps && _begun && !_game.IsOver && _game.Pending is null && !_hud.MenuOpen;

    /// <summary>
    /// A free cursor stops dead at the edge of the screen, so turning any further
    /// takes picking the mouse up and moving it again — unplayable as a look. Locking
    /// it hides the pointer and re-centres it every frame instead, so <see cref="Look"/>
    /// gets a clean, unbroken stream of relative motion.
    /// </summary>
    private void SyncMouseMode() =>
        Input.MouseMode = ShouldCapture ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;

    private void PositionCamera()
    {
        _board.ShowVaults(_viewMode == ViewMode.Fps);
        _atmosphere.Enter(_viewMode == ViewMode.Fps);
        // Up there it stands in for the table's lamp; no sun reaches the galleries.
        _sun.Visible = _viewMode == ViewMode.Overview;

        if (_viewMode == ViewMode.Fps)
        {
            FrameExplorer();
        }
        else
        {
            FrameBoard();
        }
    }

    /// <summary>
    /// Drops the camera to the eyes of whoever is due to act. The look itself is
    /// whatever the mouse last set it to for that explorer — reset to face the way
    /// they were last seen walking whenever the camera picks up a different one.
    /// </summary>
    private void FrameExplorer()
    {
        var explorer = _game.Explorers[Due.Value];

        if (_lookSubject != explorer.Id)
        {
            _lookSubject = explorer.Id;
            ResetLook(explorer.Id);
        }

        _camera.Fov = FpsFov;
        _camera.Position = BoardView.ToWorld(explorer.Cell) + new Vector3(0f, EyeHeight, 0f);
        _camera.RotationDegrees = new Vector3(_lookPitch, _lookYaw, 0f);

        // The crosshair has moved with the camera even though the mouse hasn't: what
        // it now rests on is what a click would act on, so light that up.
        Hover(CellUnder(ScreenCentre()));
    }

    /// <summary>Faces the look back the way an explorer was last seen walking, at the
    /// resting pitch that keeps <see cref="CellUnder"/> able to find a floor to click
    /// on — the same convention <see cref="BoardView"/> turns a tile by.</summary>
    private void ResetLook(ExplorerId explorer)
    {
        var facing = _facing.GetValueOrDefault(explorer, Direction.South);
        _lookYaw = BoardView.QuarterTurnDegrees * (int)facing;
        _lookPitch = FpsRestPitchDegrees;
    }

    /// <summary>Who the table is waiting on, when there is more than one player.</summary>
    private string Notice()
    {
        if (!Session.IsOnline)
        {
            return string.Empty;
        }

        if (!_begun)
        {
            return "En attente des autres joueurs…";
        }

        var name = _game.Explorers[Due.Value].Name;
        var asking = _game.Pending is not null;

        return (Session.Owns(Due), asking) switch
        {
            (true, true) => "À toi de trancher.",
            (true, false) => "À toi de jouer.",
            (false, true) => $"{name} doit trancher.",
            (false, false) => $"Au tour de {name}.",
        };
    }

    /// <summary>
    /// What the card currently in hand would do, cell by cell — nothing at all while
    /// no card is armed, so a lit-up temple never promises more than one click will
    /// actually spend. The engine is the one asked for the legal cells either way;
    /// this only paints the answer, and every command is checked again on the way in.
    /// </summary>
    private Dictionary<Cell, HighlightView.Hint> Hints()
    {
        var hints = new Dictionary<Cell, HighlightView.Hint>();

        if (_game.IsOver || !_begun || !Session.Owns(Due))
        {
            return hints;
        }

        // An arbitration takes the board over: only its own answers are worth pointing at.
        if (_game.Pending is { } decision)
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

        var from = _game.CurrentExplorer.Cell;

        switch (_armed)
        {
            case "explore" or "reveal":
                foreach (var direction in _game.Exits())
                {
                    hints[from.Neighbour(direction)] = HighlightView.Hint.Unknown;
                }

                break;

            case "move":
                foreach (var direction in _game.Steps())
                {
                    hints[from.Neighbour(direction)] = HighlightView.Hint.Step;
                }

                break;

            case "dig":
                foreach (var cell in _game.DigTargets())
                {
                    hints[cell] = HighlightView.Hint.Rubble;
                }

                break;

            case "ability1" or "ability2" when AbilityIn(_armed) is { } aimed && GameState.AimsAtACell(aimed.Id):
                var hint = aimed.Id switch
                {
                    AbilityIds.Lunette or AbilityIds.Rechercher => HighlightView.Hint.Unknown,
                    AbilityIds.Demolir => HighlightView.Hint.Rubble,
                    _ => HighlightView.Hint.Enemy,
                };

                foreach (var cell in _game.AbilityCells(aimed.Id))
                {
                    hints[cell] = hint;
                }

                break;

            case "ability1" or "ability2" when AbilityIn(_armed)?.Id == AbilityIds.Ordonner:
                if (_orderee is { } orderee)
                {
                    var at = _game.Explorers[orderee.Value].Cell;

                    foreach (var direction in _game.StepsOf(orderee))
                    {
                        hints[at.Neighbour(direction)] = HighlightView.Hint.Step;
                    }
                }
                else
                {
                    foreach (var id in _game.OrderTargets())
                    {
                        hints[_game.Explorers[id.Value].Cell] = HighlightView.Hint.Ally;
                    }
                }

                break;

            case "heal" or "ability1" or "ability2":
                foreach (var id in HealTargetsFor(_armed) ?? [])
                {
                    hints[_game.Explorers[id.Value].Cell] = HighlightView.Hint.Ally;
                }

                break;

            case "run" when _runSteps.Count == 0:
                // Only the first step of a route is legality the engine can vouch for
                // in advance; the second and third are trusted to the click, then
                // checked for real once the whole route is sent.
                foreach (var direction in _game.Steps())
                {
                    hints[from.Neighbour(direction)] = HighlightView.Hint.Step;
                }

                break;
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
        Say($"{_game.Explorers[actor.Value].Name} {what}{(told.Length > 0 ? $" — {told}" : "")}");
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

    /// <summary>Half the height of the walls seen from above: a click on a wall's top and
    /// one on the floor beside it both land on the tile they were meant for.</summary>
    private const float ClickPlane = Temple.WallTop / 2f;

    /// <summary>Turns a click into the tile it landed on, using the table's own plane.</summary>
    private Cell? CellUnder(Vector2 screen)
    {
        var origin = _camera.ProjectRayOrigin(screen);
        var direction = _camera.ProjectRayNormal(screen);

        if (Mathf.IsZeroApprox(direction.Y))
        {
            return null;
        }

        var plane = _viewMode == ViewMode.Overview ? ClickPlane : 0f;
        var hit = origin + (direction * ((plane - origin.Y) / direction.Y));

        return new Cell(
            Mathf.RoundToInt(hit.X / BoardView.TileSize),
            Mathf.RoundToInt(hit.Z / BoardView.TileSize));
    }

    /// <summary>How far back the view from above stands, for each metre up: enough to see
    /// the figures' faces and the walls' height.</summary>
    private const float OverviewLean = 0.72f;

    /// <summary>What that lean makes of a metre up, along the way the camera looks.</summary>
    private static readonly float OverviewSlant = Mathf.Sqrt(1f + OverviewLean * OverviewLean);

    /// <summary>Keeps the whole temple in frame as it grows.</summary>
    private void FrameBoard()
    {
        _camera.Fov = _overviewFov;

        var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        var max = new Vector3(float.MinValue, 0f, float.MinValue);

        foreach (var cell in _game.Board.Tiles.Keys)
        {
            var position = BoardView.ToWorld(cell);
            min = new Vector3(Mathf.Min(min.X, position.X), 0f, Mathf.Min(min.Z, position.Z));
            max = new Vector3(Mathf.Max(max.X, position.X), 0f, Mathf.Max(max.Z, position.Z));
        }

        // Pulled back just far enough for the temple and one ring of cells round it, within
        // what the HUD leaves free of the screen: a band along the top, the cards below.
        var centre = (min + max) / 2f;
        var ring = BoardView.TileSize * 3f;
        var aspect = GetViewport().GetVisibleRect().Size.Aspect();
        var half = Mathf.Tan(Mathf.DegToRad(_overviewFov / 2f));
        var wide = (max.X - min.X + ring) / (2f * half * aspect * 0.98f);
        var deep = (max.Z - min.Z + ring) / (2f * half * 0.8f);
        var distance = Mathf.Max(Mathf.Max(wide, deep) / OverviewSlant, 9f);

        // Zoomed in, the view slides from the temple's middle to the Explorer due to act
        // — moved by the pan — and comes down towards them.
        var focus = BoardView.ToWorld(_game.Explorers[Due.Value].Cell) + _pan;
        var look = centre.Lerp(focus, _zoom);
        var height = Mathf.Lerp(distance, Mathf.Min(CloseDistance, distance), _zoom);

        // The cards take the bottom of the screen: what matters sits a little above its middle.
        look += new Vector3(0f, 0f, height * 0.09f);
        _camera.LookAtFromPosition(look + new Vector3(0f, height, height * OverviewLean), look, Vector3.Up);
        _framedPan = _pan;
    }
}
