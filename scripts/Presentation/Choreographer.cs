using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// Plays back what a command did. The board and the tokens are always drawn as the
/// engine now stands; this takes the events that got them there and walks the
/// pieces through them one after another — a meeple steps from where it was, a tile
/// drops into place, a Guardian rises, a heart flies off — so the table can follow
/// the consequences in the order the engine settled them, not just see the result.
/// </summary>
/// <remarks>
/// Only ever animates towards what is already drawn, so a redraw in the middle of a
/// playback — the next command, a card picked up — simply lands everything where it
/// belongs. It never decides anything and never touches the engine.
/// </remarks>
public partial class Choreographer : Node3D
{
    private const float StepTime = 0.26f;
    private const float GuardianStepTime = 0.34f;
    private const float RiseTime = 0.4f;
    private const float TileDropTime = 0.32f;
    private const float TileDropHeight = 2.4f;
    private const float FallTime = 0.3f;
    private const float FloatTime = 1.1f;
    private const float SinkTime = 1.1f;

    /// <summary>After a die lands, a moment to read it before what it caused follows.</summary>
    private const float ReadTime = 0.35f;

    /// <summary>A little room between one consequence and the next.</summary>
    private const float Beat = 0.12f;

    /// <summary>
    /// Walks the pieces through <paramref name="events"/>. <paramref name="cue"/> is
    /// told about each die and each ending at the moment it lands in the playback,
    /// for whatever shows them outside the board. Returns how long the whole playback lasts.
    /// </summary>
    /// <param name="thrower">Whose turn it is as the command settles: the dice land at
    /// their feet, unless the events say a turn ended — then at the feet of whoever's it was.</param>
    /// <param name="sound">Told each event with the moment it happens in the playback —
    /// a die's at the start of its throw, which knows its own bounces.</param>
    /// <param name="throwFor">Where an explorer's dice land, and the horizontal direction
    /// they are thrown from — the view decides both.</param>
    public float Play(
        IReadOnlyList<GameEvent> events,
        BoardView board,
        TokenView tokens,
        Action<GameEvent>? cue = null,
        ExplorerId? thrower = null,
        Func<ExplorerId, (Vector3 Landing, Vector3 Toward, float Size)>? throwFor = null,
        Action<GameEvent, float>? sound = null)
    {
        foreach (var child in GetChildren())
        {
            child.QueueFree();
        }

        var clock = 0f;
        var walks = new Dictionary<ExplorerId, List<(float At, Cell From, Cell To)>>();
        var guardians = new List<GuardianTrail>();
        var cues = CreateTween();
        var cueClock = 0f;
        var cued = false;

        void Cue(GameEvent @event, float at)
        {
            if (cue is null)
            {
                return;
            }

            cues.TweenInterval(Math.Max(0f, at - cueClock));
            cues.TweenCallback(Callable.From(() => cue(@event)));
            cueClock = at;
            cued = true;
        }

        // Who goes down in this playback: drawn lying already, they walk there standing.
        var falling = new HashSet<ExplorerId>();

        // Several dice in one command — the curse doubles the Peril die — land side by side.
        var thrown = 0;

        foreach (var @event in events)
        {
            // The moment the event is heard: where the playback has got to, unless it
            // shows it later — a tile is heard when it lands, not when it starts to fall.
            var heard = @event is TileRevealed ? clock + TileDropTime : clock;
            sound?.Invoke(@event, heard);

            switch (@event)
            {
                case TurnEnded ended:
                    thrower = ended.Explorer;
                    break;

                case PerilRolled or DieRolled:
                    var (spot, toward, size) = thrower is { } who && throwFor is not null ? throwFor(who) : (Vector3.Zero, Vector3.Back, Dice.Size);
                    // A second die in the same command lands beside the first.
                    spot += toward.Cross(Vector3.Up) * (thrown == 0 ? 0f : (thrown % 2 == 1 ? 1.1f : -1.1f) * size);
                    var (model, up) = @event is PerilRolled peril
                        ? (Dice.Peril, Dice.FaceOf(peril.Face))
                        : (Dice.D6, Dice.FaceOf(((DieRolled)@event).Face));
                    Dice.Throw(this, model, up, spot, toward, clock, seed: Mathf.RoundToInt(clock * 1000f) + thrown * 7919, size);
                    thrown++;
                    Cue(@event, clock + Dice.ThrowTime);
                    clock += Dice.ThrowTime + ReadTime;
                    break;

                case ExplorerMoved moved:
                    if (!walks.TryGetValue(moved.Explorer, out var walk))
                    {
                        walks[moved.Explorer] = walk = [];
                    }

                    walk.Add((clock, moved.From, moved.To));
                    clock += StepTime;
                    break;

                case GuardianAppeared appeared:
                    guardians.Add(new GuardianTrail(appeared.Cell, clock));
                    clock += RiseTime;
                    break;

                case GuardianStepped stepped:
                    var trail = guardians.FirstOrDefault(g => g.End == stepped.From && !g.Gone)
                        ?? AddTrail(guardians, stepped.From);
                    trail.Steps.Add((clock, stepped.To));
                    clock += GuardianStepTime;
                    break;

                case GuardianEliminated eliminated:
                    // Whoever was tracked there is gone; a ghost stands in to fall.
                    if (guardians.FirstOrDefault(g => g.End == eliminated.Cell && !g.Gone) is { } fallen)
                    {
                        fallen.Gone = true;
                    }

                    Ghost(eliminated.Cell, clock);
                    clock += FallTime;
                    break;

                case TileRevealed revealed when board.TileNode(revealed.Cell) is { } tile:
                    Drop(tile, clock);
                    clock += TileDropTime;
                    break;

                case HealthLost lost:
                    Float(tokens, lost.Explorer, $"−{lost.Amount} ♥", Palette.Combat, clock);
                    clock += Beat;
                    break;

                case HealthRegained regained when regained.Amount > 0:
                    Float(tokens, regained.Explorer, $"+{regained.Amount} ♥", Palette.Support, clock);
                    clock += Beat;
                    break;

                case ExplorerWentDown down when tokens.ExplorerNode(down.Explorer) is { } meeple:
                    FallOver(meeple, clock);
                    falling.Add(down.Explorer);
                    clock += FallTime;
                    break;

                case TilesFlooded flooded:
                    foreach (var pool in flooded.Cells.Select(board.FloodNode).OfType<Node3D>())
                    {
                        Temple.Rise(pool, clock);
                    }

                    // Whoever stands there goes once it is round their feet, not once it is still.
                    clock += Temple.FloodTime / 2f;
                    break;

                case ExplorerKilled killed when killed.Cell != tokens.SeenFrom && tokens.Likeness(killed.Explorer) is { } lost:
                    Sink(lost, clock);
                    clock += FallTime;
                    break;

                case GameEnded:
                    Cue(@event, clock + Beat);
                    break;
            }
        }

        foreach (var (explorer, walk) in walks)
        {
            if (tokens.ExplorerNode(explorer) is { } meeple)
            {
                Walk(meeple, walk, standing: falling.Contains(explorer));
            }
        }

        // A trail ends where its Guardian is drawn now; pair each with one of those.
        var unclaimed = tokens.GuardianNodes.ToList();

        foreach (var trail in guardians.Where(g => !g.Gone))
        {
            var index = unclaimed.FindIndex(g => g.Cell == trail.End);

            if (index >= 0)
            {
                Follow(unclaimed[index].Node, trail);
                unclaimed.RemoveAt(index);
            }
        }

        // A tween with nothing to do is an error in Godot; one that cues at the very
        // start (a die rolled first thing) still has work, hence a flag, not the clock.
        if (!cued)
        {
            cues.Kill();
        }

        return clock;
    }

    /// <summary>One Guardian's part in the playback: where it came from, or rose.</summary>
    private sealed class GuardianTrail(Cell start, float? risesAt = null)
    {
        public Cell Start { get; } = start;

        public float? RisesAt { get; } = risesAt;

        public List<(float At, Cell To)> Steps { get; } = [];

        public bool Gone { get; set; }

        public Cell End => Steps.Count > 0 ? Steps[^1].To : Start;
    }

    private static GuardianTrail AddTrail(List<GuardianTrail> trails, Cell start)
    {
        var trail = new GuardianTrail(start);
        trails.Add(trail);
        return trail;
    }

    /// <summary>
    /// Puts a meeple back where its walk began and steps it along, square by square,
    /// keeping whatever offset its tile gave it now so it lands on its own spot.
    /// </summary>
    /// <param name="standing">It only goes down later in the playback: it walks on its
    /// base, not at the height it will lie at.</param>
    private static void Walk(Node3D meeple, List<(float At, Cell From, Cell To)> walk, bool standing)
    {
        var offset = meeple.Position - BoardView.ToWorld(walk[^1].To);

        if (standing)
        {
            offset.Y = 0f;
        }

        meeple.Position = BoardView.ToWorld(walk[0].From) + offset;

        var tween = meeple.CreateTween();
        var time = 0f;

        foreach (var (at, _, to) in walk)
        {
            if (at > time)
            {
                tween.TweenInterval(at - time);
            }

            tween.TweenProperty(meeple, "position", BoardView.ToWorld(to) + offset, StepTime)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            time = at + StepTime;
        }
    }

    private static void Follow(Node3D meeple, GuardianTrail trail)
    {
        var offset = meeple.Position - BoardView.ToWorld(trail.End);
        var rest = meeple.Position;
        var tween = meeple.CreateTween();
        var time = 0f;

        if (trail.RisesAt is { } rises)
        {
            // Up out of the floor of the tile that woke it.
            meeple.Position = BoardView.ToWorld(trail.Start) + offset + new Vector3(0f, -2.2f, 0f);
            meeple.Visible = false;
            tween.TweenInterval(rises);
            tween.TweenCallback(Callable.From(() => meeple.Visible = true));
            tween.TweenProperty(meeple, "position", BoardView.ToWorld(trail.Start) + offset, RiseTime)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            time = rises + RiseTime;
        }
        else
        {
            meeple.Position = BoardView.ToWorld(trail.Start) + offset;
        }

        foreach (var (at, to) in trail.Steps)
        {
            if (at > time)
            {
                tween.TweenInterval(at - time);
            }

            tween.TweenProperty(meeple, "position", BoardView.ToWorld(to) + offset, GuardianStepTime)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            time = at + GuardianStepTime;
        }

        if (trail.Steps.Count == 0 && trail.RisesAt is null)
        {
            meeple.Position = rest;
        }
    }

    /// <summary>A tile just out of the bag falls into its place from above.</summary>
    private static void Drop(Node3D tile, float at)
    {
        var rest = tile.Position;
        tile.Position = rest + new Vector3(0f, TileDropHeight, 0f);
        tile.Visible = false;

        var tween = tile.CreateTween();
        tween.TweenInterval(at);
        tween.TweenCallback(Callable.From(() => tile.Visible = true));
        tween.TweenProperty(tile, "position", rest, TileDropTime)
            .SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
    }

    /// <summary>A meeple drawn lying down is stood back up, then goes over at its moment.</summary>
    private static void FallOver(Node3D meeple, float at)
    {
        var lying = meeple.RotationDegrees;
        var restingAt = meeple.Position;
        meeple.RotationDegrees = Vector3.Zero;
        meeple.Position = restingAt with { Y = 0f };

        var tween = meeple.CreateTween();
        tween.TweenInterval(at);
        // Not SetParallel: it would run the fall alongside the wait, not after it.
        tween.TweenProperty(meeple, "rotation_degrees", lying, FallTime).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(meeple, "position", restingAt, FallTime).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
    }

    /// <summary>A Guardian that is no more: a stand-in crumbles down into the floor.</summary>
    private void Ghost(Cell cell, float at)
    {
        var ghost = Miniature.Stand(TokenView.GuardianFigure, Miniature.GuardianBase, ring: Palette.Guardian);
        ghost.Position = BoardView.ToWorld(cell);
        AddChild(ghost);

        var tween = ghost.CreateTween();
        tween.TweenInterval(at);
        tween.TweenProperty(ghost, "position:y", -2.4f, FallTime * 2f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(ghost, "rotation_degrees", new Vector3(14f, 40f, 9f), FallTime * 2f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(ghost.QueueFree));
    }

    /// <summary>An Explorer the lava has caught goes under where they stood.</summary>
    private void Sink(Node3D lost, float at)
    {
        AddChild(lost);

        var tween = lost.CreateTween();
        tween.TweenInterval(at);
        tween.TweenProperty(lost, "position:y", -2.2f, SinkTime).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(lost.QueueFree));
    }

    /// <summary>Hearts lost or regained, rising off whoever they belong to.</summary>
    private void Float(TokenView tokens, ExplorerId explorer, string text, Color colour, float at)
    {
        if (tokens.ExplorerNode(explorer) is not { } meeple)
        {
            return;
        }

        var label = new Label3D
        {
            Text = text,
            Modulate = colour,
            OutlineModulate = new Color(0f, 0f, 0f, 0.85f),
            OutlineSize = 10,
            FontSize = 48,
            // The same size on screen however far the camera stands: from above the
            // whole temple is in frame, and a heart the size of the meeple is a dot.
            FixedSize = true,
            PixelSize = 0.0009f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Visible = false,
            Position = meeple.Position + new Vector3(0f, 2.1f, 0f),
        };
        AddChild(label);

        var tween = label.CreateTween();
        tween.TweenInterval(at);
        tween.TweenCallback(Callable.From(() => label.Visible = true));
        tween.SetParallel();
        tween.TweenProperty(label, "position:y", label.Position.Y + 0.9f, FloatTime).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", 0f, FloatTime).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }
}
