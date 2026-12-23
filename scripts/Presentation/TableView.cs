using Godot;
using SubTerra.Core.Board;
using SubTerra.Core.Explorers;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// How this machine looks at the temple: from above, or through the eyes of the
/// Explorer followed. Purely local — every peer at the table picks its own, so it
/// never travels as a command. Knows no rules: it is told who to follow, where they
/// stand and which cells the temple covers.
/// </summary>
/// <remarks>
/// <see cref="Look"/>, <see cref="Zoom"/>, <see cref="Pan"/>, <see cref="AimAt"/>
/// and <see cref="Seek"/> are the view's own verbs; <see cref="Handle"/> only translates
/// the mouse and the keyboard into them, and the table the pad.
/// </remarks>
public partial class TableView : Node
{
    /// <summary>An adult's eyes above the floor, under a 2.25 m vault.</summary>
    private const float EyeHeight = 1.6f;

    /// <summary>Where a look resets to: tipped down a little, not level. That keeps
    /// <see cref="CellAt"/>'s floor raycast working and the floor's highlight
    /// patches in view until the look goes somewhere else.</summary>
    private const float RestPitchDegrees = -12f;

    private const float InsideFov = 78f;

    /// <summary>Degrees the look turns per pixel of mouse motion.</summary>
    private const float MouseSensitivity = 0.12f;

    private const float LookPitchMin = -75f;

    private const float LookPitchMax = 60f;

    private const float ZoomStep = 0.2f;

    /// <summary>How far above the table the fully zoomed camera stands.</summary>
    private const float CloseDistance = 5.5f;

    /// <summary>One press of an arrow key moves the zoomed view this far.</summary>
    private const float PanStep = 2f;

    /// <summary>Half the height of the walls seen from above: a click on a wall's top and
    /// one on the floor beside it both land on the tile they were meant for.</summary>
    private const float ClickPlane = Temple.WallTop / 2f;

    /// <summary>How far back the view from above stands, for each metre up: enough to see
    /// the figures' faces and the walls' height.</summary>
    private const float OverviewLean = 0.72f;

    /// <summary>What that lean makes of a metre up, along the way the camera looks.</summary>
    private static readonly float OverviewSlant = Mathf.Sqrt(1f + OverviewLean * OverviewLean);

    /// <summary>The way each explorer was last seen walking, dug, or turned to
    /// reveal.</summary>
    private readonly Dictionary<ExplorerId, Direction> _facing = [];

    private readonly Camera3D _camera;
    private readonly DirectionalLight3D _sun;
    private readonly Atmosphere _atmosphere;
    private readonly BoardView _board;
    private readonly float _overviewFov;

    /// <summary>Who the camera follows, where they stand and what the temple covers, as
    /// last told to <see cref="Frame"/>.</summary>
    private ExplorerId _subject;
    private Cell _stands;
    private IEnumerable<Cell> _temple = [];

    private Cell? _hovered;
    private bool _mayLook;

    /// <summary>
    /// How close the view from above has come: 0 frames the whole temple, 1 stands over
    /// the Explorer followed. Eased towards <see cref="_zoomTarget"/> each frame.
    /// </summary>
    private float _zoom;
    private float _zoomTarget;

    /// <summary>Where the zoomed view has been moved to, off the Explorer it follows.</summary>
    private Vector3 _pan;

    /// <summary>Who the pan was set over: following someone else brings the view back to them.</summary>
    private ExplorerId? _panFor;

    /// <summary>The pan the camera was last framed with.</summary>
    private Vector3 _framedPan;

    /// <summary>The look built in first person, and whose it is — so a turn changing
    /// hands, or a step taken, resets it instead of leaving the camera pointed wherever
    /// it was last left for nobody in particular.</summary>
    private float _lookYaw;
    private float _lookPitch;
    private ExplorerId? _lookSubject;

    /// <summary>The cell the look is on its way to. It is aimed at from the start.</summary>
    private Cell? _turningTo;

    public TableView(Camera3D camera, DirectionalLight3D sun, Atmosphere atmosphere, BoardView board, bool inside)
    {
        Name = "TableView";
        _camera = camera;
        _sun = sun;
        _atmosphere = atmosphere;
        _board = board;
        _overviewFov = camera.Fov;
        Inside = inside;
    }

    /// <summary>The cell aimed at changed through input. <see cref="Frame"/> does not
    /// raise it: it returns the cell instead.</summary>
    public event Action<Cell?>? Aimed;

    /// <summary>Whether the view is through an Explorer's eyes rather than from above.</summary>
    public bool Inside { get; private set; }

    /// <summary>
    /// Whether the game leaves the look free to turn: not while a decision needs a
    /// button on screen, and not once nothing is being played any more. Setting it
    /// locks or frees the mouse to match. A free cursor stops dead at the edge of the
    /// screen; locked, it is hidden and re-centred every frame, which gives an
    /// unbroken stream of relative motion.
    /// </summary>
    public bool MayLook
    {
        get => _mayLook;
        set
        {
            _mayLook = value;
            Pad.CapturesPointer = Inside && value;
        }
    }

    /// <summary>The cell aimed at.</summary>
    public Cell? Aim => _hovered;

    /// <summary>The way that is up on the screen: the Temple is seen from above with the
    /// North at the top, and an Explorer looks where they look.</summary>
    public Direction Up
    {
        get
        {
            if (!Inside)
            {
                return Direction.North;
            }

            // The camera looks down its -Z; rows grow towards +Z.
            var ahead = -_camera.GlobalBasis.Z;
            return Mathf.Abs(ahead.X) > Mathf.Abs(ahead.Z)
                ? ahead.X > 0f ? Direction.East : Direction.West
                : ahead.Z > 0f ? Direction.South : Direction.North;
        }
    }

    /// <summary>The mouse is let go of with the table.</summary>
    public override void _ExitTree() => Pad.CapturesPointer = false;

    /// <summary>Changes view. Nothing moves until the next <see cref="Frame"/>.</summary>
    public void Toggle()
    {
        Inside = !Inside;
        _turningTo = null;
    }

    /// <summary>
    /// Places the camera for the current view and returns the cell aimed at: the one
    /// under the crosshair in first person, the one last pointed at from above.
    /// </summary>
    public Cell? Frame(ExplorerId follow, Cell stands, IEnumerable<Cell> temple)
    {
        _subject = follow;
        _stands = stands;
        _temple = temple;

        _board.ShowVaults(Inside);
        _atmosphere.Enter(Inside);
        // Up there it stands in for the table's lamp; no sun reaches the galleries.
        _sun.Visible = !Inside;

        if (Inside)
        {
            FrameExplorer();
            // The crosshair has moved with the camera even though nothing was input:
            // what it now rests on is what a click would act on.
            _hovered = _turningTo ?? CellAt(default);
        }
        else
        {
            if (_panFor != follow)
            {
                _panFor = follow;
                _pan = Vector3.Zero;
            }

            FrameBoard();
        }

        return _hovered;
    }

    public override void _Process(double delta)
    {
        if (Inside)
        {
            TurnOn((float)delta);
            return;
        }

        if (_panFor is null)
        {
            return;
        }

        var eased = Mathf.Lerp(_zoom, _zoomTarget, 1f - Mathf.Exp(-12f * (float)delta));
        var moved = Mathf.Abs(eased - _zoom) > 0.0005f || _pan != _framedPan;
        _zoom = Mathf.Abs(eased - _zoomTarget) < 0.001f ? _zoomTarget : eased;

        if (moved)
        {
            FrameBoard();
        }
    }

    /// <summary>
    /// The cell a pointer at this screen position is on. In first person there is no
    /// pointer: it is the cell under the crosshair, at the centre of the screen.
    /// </summary>
    public Cell? CellAt(Vector2 pointer)
    {
        var screen = Inside ? GetViewport().GetVisibleRect().Size / 2f : pointer;
        var origin = _camera.ProjectRayOrigin(screen);
        var direction = _camera.ProjectRayNormal(screen);

        if (Mathf.IsZeroApprox(direction.Y))
        {
            return null;
        }

        var plane = Inside ? 0f : ClickPlane;
        var hit = origin + (direction * ((plane - origin.Y) / direction.Y));

        return new Cell(
            Mathf.RoundToInt(hit.X / BoardView.TileSize),
            Mathf.RoundToInt(hit.Z / BoardView.TileSize));
    }

    /// <summary>Moves the aim to a cell.</summary>
    public void AimAt(Cell? cell)
    {
        if (cell == _hovered)
        {
            return;
        }

        _hovered = cell;
        Aimed?.Invoke(cell);
    }

    /// <summary>
    /// Aims at a cell that was not pointed at: in first person the look turns to it, from
    /// above the view backs off if it is out of the picture.
    /// </summary>
    public void Seek(Cell cell)
    {
        if (Inside)
        {
            if (MayLook && CellAt(default) != cell)
            {
                _turningTo = cell;
            }
        }
        else if (!GetViewport().GetVisibleRect().HasPoint(_camera.UnprojectPosition(BoardView.ToWorld(cell))))
        {
            Zoom(-1f);
        }

        AimAt(cell);
    }

    /// <summary>A little further towards the cell being turned to; its middle is what the
    /// crosshair ends on.</summary>
    private void TurnOn(float delta)
    {
        if (_turningTo is not { } cell)
        {
            return;
        }

        var to = BoardView.ToWorld(cell) - _camera.Position;
        var flat = new Vector2(to.X, to.Z).Length();

        // Underfoot there is no way to turn to: only down.
        var yaw = flat < 0.1f ? _lookYaw : Mathf.RadToDeg(Mathf.Atan2(-to.X, -to.Z));
        var pitch = Mathf.Clamp(Mathf.RadToDeg(Mathf.Atan2(to.Y, flat)), LookPitchMin, LookPitchMax);
        var left = Mathf.Wrap(yaw - _lookYaw, -180f, 180f);
        var share = 1f - Mathf.Exp(-14f * delta);
        var there = Mathf.Abs(left) < 0.5f && Mathf.Abs(pitch - _lookPitch) < 0.5f;

        _lookYaw += there ? left : left * share;
        _lookPitch = there ? pitch : Mathf.Lerp(_lookPitch, pitch, share);
        _camera.RotationDegrees = new Vector3(_lookPitch, _lookYaw, 0f);

        if (there)
        {
            _turningTo = null;
        }
    }

    /// <summary>
    /// Turns the first-person look, in degrees: + X to the right, + Y downwards, as on
    /// screen. The crosshair stays at the centre and the world turns under it, so what
    /// is now dead ahead is aimed at.
    /// </summary>
    public void Look(Vector2 degrees)
    {
        if (!Inside || !MayLook)
        {
            return;
        }

        _turningTo = null;
        _lookYaw -= degrees.X;
        _lookPitch = Mathf.Clamp(_lookPitch - degrees.Y, LookPitchMin, LookPitchMax);

        _camera.RotationDegrees = new Vector3(_lookPitch, _lookYaw, 0f);
        AimAt(CellAt(default));
    }

    /// <summary>Brings the view from above closer (+) or further (−), 1 being the whole range.</summary>
    public void Zoom(float amount)
    {
        if (!Inside)
        {
            _zoomTarget = Mathf.Clamp(_zoomTarget + amount, 0f, 1f);
        }
    }

    /// <summary>Whether there is anywhere to pan: the view is from above, and zoomed in.</summary>
    public bool CanPan => !Inside && _zoom >= 0.05f;

    /// <summary>Moves the zoomed view over the table, in metres: + X right, + Y towards
    /// the player.</summary>
    public void Pan(Vector2 metres)
    {
        if (CanPan)
        {
            _pan += new Vector3(metres.X, 0f, metres.Y);
        }
    }

    /// <summary>
    /// What the mouse and the keyboard do to the view. Returns whether the input is
    /// used up; a pointer moving never is.
    /// </summary>
    /// <param name="wheelTaken">The wheel is turning something else: it does not zoom.</param>
    public bool Handle(InputEvent @event, bool wheelTaken)
    {
        if (!Inside && Zooming(@event, wheelTaken) is { } amount)
        {
            Zoom(amount);
            return true;
        }

        if (CanPan && Panning(@event) is { } shift)
        {
            Pan(shift);
            return true;
        }

        if (@event is InputEventMouseMotion motion)
        {
            if (!Inside)
            {
                AimAt(CellAt(motion.Position));
            }
            else
            {
                // With the pointer free — a decision is open — this is a still image:
                // no turning, and no aim from a cursor that is nowhere near the crosshair.
                Look(motion.Relative * MouseSensitivity);
            }
        }

        return false;
    }

    /// <summary>Takes note of the way an explorer now faces.</summary>
    public void Faced(ExplorerId explorer, Direction direction)
    {
        _facing[explorer] = direction;

        // The look may have turned elsewhere since the last step; walking a new way
        // re-centres it, same as the direction.
        if (_lookSubject == explorer)
        {
            ResetLook(explorer);
        }
    }

    /// <summary>
    /// Where dice thrown for an explorer standing on <paramref name="cell"/> land, and
    /// from which side they come. From above, on their tile in front of the figures,
    /// thrown from the camera's side of the table; in first person, smaller and a
    /// couple of paces ahead of the camera, where it can be seen. Ask after
    /// <see cref="Frame"/>: the answer depends on where the camera stands.
    /// </summary>
    public (Vector3 Landing, Vector3 Toward, float Size) Throw(Cell cell)
    {
        // The camera looks down its -Z: its +Z, flattened, points back at the players.
        var toViewer = _camera.GlobalBasis.Z;
        toViewer.Y = 0f;
        toViewer = toViewer.LengthSquared() > 0.001f ? toViewer.Normalized() : Vector3.Back;

        if (Inside)
        {
            // At an Explorer's own scale, far enough ahead to fall in the middle of the view.
            var feet = _camera.GlobalPosition with { Y = 0f };
            return (feet - toViewer * 2.2f, toViewer, Dice.Size * 0.6f);
        }

        return (BoardView.ToWorld(cell) + toViewer * 0.55f, toViewer, Dice.Size);
    }

    private static float? Zooming(InputEvent @event, bool wheelTaken) => @event switch
    {
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } when !wheelTaken => ZoomStep,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } when !wheelTaken => -ZoomStep,
        InputEventKey { Pressed: true, Keycode: Key.Equal or Key.KpAdd or Key.Plus } => ZoomStep,
        InputEventKey { Pressed: true, Keycode: Key.Minus or Key.KpSubtract } => -ZoomStep,
        _ => null,
    };

    /// <summary>How far an input moves the zoomed view, if it does: the arrow keys, or a
    /// drag with the middle button — scaled so the table follows the pointer.</summary>
    private Vector2? Panning(InputEvent @event) => @event switch
    {
        InputEventKey { Pressed: true, Keycode: Key.Left } => new Vector2(-PanStep, 0f),
        InputEventKey { Pressed: true, Keycode: Key.Right } => new Vector2(PanStep, 0f),
        InputEventKey { Pressed: true, Keycode: Key.Up } => new Vector2(0f, -PanStep),
        InputEventKey { Pressed: true, Keycode: Key.Down } => new Vector2(0f, PanStep),
        InputEventMouseMotion { ButtonMask: MouseButtonMask.Middle } drag =>
            -drag.Relative * (_camera.GlobalPosition.Y / 450f),
        _ => null,
    };

    /// <summary>
    /// Drops the camera to the eyes of the Explorer followed. The look itself is
    /// whatever was last set for them — reset to face the way they were last seen
    /// walking whenever the camera picks up a different one.
    /// </summary>
    private void FrameExplorer()
    {
        if (_lookSubject != _subject)
        {
            _lookSubject = _subject;
            ResetLook(_subject);
        }

        _camera.Fov = InsideFov;
        _camera.Position = BoardView.ToWorld(_stands) + new Vector3(0f, EyeHeight, 0f);
        _camera.RotationDegrees = new Vector3(_lookPitch, _lookYaw, 0f);
    }

    /// <summary>Faces the look back the way an explorer was last seen walking, at the
    /// resting pitch — the same convention <see cref="BoardView"/> turns a tile by.</summary>
    private void ResetLook(ExplorerId explorer)
    {
        var facing = _facing.GetValueOrDefault(explorer, Direction.South);
        _lookYaw = BoardView.QuarterTurnDegrees * (int)facing;
        _lookPitch = RestPitchDegrees;
        _turningTo = null;
    }

    /// <summary>Keeps the whole temple in frame as it grows.</summary>
    private void FrameBoard()
    {
        _camera.Fov = _overviewFov;

        var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        var max = new Vector3(float.MinValue, 0f, float.MinValue);

        foreach (var cell in _temple)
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

        // Zoomed in, the view slides from the temple's middle to the Explorer followed
        // — moved by the pan — and comes down towards them.
        var focus = BoardView.ToWorld(_stands) + _pan;
        var look = centre.Lerp(focus, _zoom);
        var height = Mathf.Lerp(distance, Mathf.Min(CloseDistance, distance), _zoom);

        // The cards take the bottom of the screen: what matters sits a little above its middle.
        look += new Vector3(0f, 0f, height * 0.09f);
        _camera.LookAtFromPosition(look + new Vector3(0f, height, height * OverviewLean), look, Vector3.Up);
        _framedPan = _pan;
    }
}
