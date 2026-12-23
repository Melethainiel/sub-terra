using Godot;
using SubTerra.Core.Board;

namespace SubTerra.Presentation;

/// <summary>
/// The gamepad, from the first screen to the last (autoload): whether it is what the
/// player is holding, and how it gets about a screen made for a pointer. Whichever of the
/// pad and the mouse or keyboard was touched last is the one in use; everything that names
/// a control listens to <see cref="Changed"/> and names the other one.
/// </summary>
/// <remarks>
/// A screen, or a card laid over one, is handed over with <see cref="Offer"/>: its
/// buttons can then be walked through, and only its own. With none on offer the pad is the
/// table's, which listens to <see cref="Stepped"/> and to the buttons themselves.
/// Buttons never take the focus otherwise, or Space would press the last one clicked.
/// </remarks>
public partial class Pad : Node
{
    /// <summary>How far a stick is pushed before it counts, and how far back it comes
    /// before it no longer does.</summary>
    private const float Pushed = 0.55f;

    private const float Released = 0.35f;

    /// <summary>What a stick or a trigger at rest may still say.</summary>
    private const float Slack = 0.16f;

    /// <summary>
    /// A mouse taken in hand keeps moving: this many moves of this many pixels, each
    /// soon after the last. One alone is the table being knocked, or a window opening
    /// under the pointer.
    /// </summary>
    private const int MouseMoves = 3;

    private const float MouseNudge = 3f;

    private const ulong MousePauseMs = 250;

    private const double FirstRepeat = 0.38;

    private const double NextRepeats = 0.13;

    /// <summary>How far off a button the ring stands.</summary>
    private const float RingGap = 7f;

    private static Pad? _instance;

    /// <summary>A screen the pad can walk through.</summary>
    private sealed record Screen(Control Root, Action? Back, Func<Control?>? First)
    {
        /// <summary>Where the focus last was: a screen that rebuilds itself takes the
        /// button that had it away, and the one now in its place takes over.</summary>
        public Vector2? Last { get; set; }
    }

    private readonly List<Screen> _screens = [];

    private readonly Dictionary<JoyAxis, float> _axes = [];

    private CanvasLayer _overlay = null!;

    /// <summary>Over everything while the pad is in use: a hidden pointer must not go on
    /// lighting up whatever it was left on.</summary>
    private Control _glass = null!;

    private Panel _ring = null!;

    private Control? _legend;

    /// <summary>The way the cross or the left stick is held, and how long until it counts again.</summary>
    private Direction? _held;

    private bool _heldByStick;

    private double _untilRepeat;

    private bool _inUse;

    private bool _captured;

    private int _mouseMoves;

    private ulong _mouseMovedAt;

    /// <summary>The pad in use changed for the mouse and keyboard, or the other way round.</summary>
    public static event Action? Changed;

    /// <summary>The cross or the left stick was pushed one way, or is still held there —
    /// while no screen is on offer.</summary>
    public static event Action<Direction>? Stepped;

    /// <summary>Whether the pad is what the player is holding.</summary>
    public static bool InUse => _instance?._inUse ?? false;

    /// <summary>Whether a screen is on offer, and takes everything the pad says.</summary>
    public static bool IsBusy => _instance?.Current is not null;

    /// <summary>The right stick, at rest a true zero.</summary>
    public static Vector2 RightStick => _instance is { } pad
        ? new Vector2(pad.Axis(JoyAxis.RightX), pad.Axis(JoyAxis.RightY))
        : Vector2.Zero;

    /// <summary>The right trigger less the left one.</summary>
    public static float Triggers => _instance is { } pad ? pad.Axis(JoyAxis.TriggerRight) - pad.Axis(JoyAxis.TriggerLeft) : 0f;

    /// <summary>What is printed on the buttons of the pad in hand.</summary>
    public static PadMake Make { get; private set; } = OnDeck ? PadMake.Deck : PadMake.Xbox;

    private static bool OnDeck => OS.GetEnvironment("SteamDeck") == "1";

    /// <summary>Whether the pointer is locked to the centre of the screen, to look around
    /// with. Otherwise it shows, or hides while the pad is in use.</summary>
    public static bool CapturesPointer
    {
        get => _instance?._captured ?? false;
        set
        {
            if (_instance is { } pad)
            {
                pad._captured = value;
                pad.SyncPointer();
            }
        }
    }

    /// <summary>
    /// Lets the pad walk through a screen's buttons, sliders and fields until it leaves
    /// the tree. The last one offered is the one walked through.
    /// </summary>
    /// <param name="back">What B does; nothing if there is nowhere to go back to.</param>
    /// <param name="first">What to start on, instead of the first there is.</param>
    public static void Offer(Control root, Action? back = null, Func<Control?>? first = null)
    {
        if (_instance is not { } pad)
        {
            return;
        }

        pad._screens.Add(new Screen(root, back, first));
        root.TreeExiting += () =>
        {
            pad._screens.RemoveAll(screen => screen.Root == root);
            Callable.From(pad.Retune).CallDeferred();
        };
        pad.Retune();
    }

    private Screen? Current => _screens.LastOrDefault(screen => IsInstanceValid(screen.Root) && !screen.Root.IsQueuedForDeletion());

    public override void _Ready()
    {
        _instance = this;
        ProcessMode = ProcessModeEnum.Always;

        _overlay = new CanvasLayer { Layer = 90 };
        AddChild(_overlay);

        _glass = new Control { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _glass.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _overlay.AddChild(_glass);

        _ring = new Panel { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _ring.AddThemeStyleboxOverride("panel", Paper.CardStyle(bg: Colors.Transparent, border: Palette.Choice, borderWidth: 5f, radius: 13f));
        _overlay.AddChild(_ring);

        // Godot presses the button in focus on this action, and leaves the pad out of it.
        InputMap.ActionAddEvent("ui_accept", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Device = -1 });

        GetTree().NodeAdded += Tune;
        Input.JoyConnectionChanged += OnConnection;

        // The Deck's own pad is always in hand.
        Use(OnDeck);
    }

    public override void _ExitTree()
    {
        GetTree().NodeAdded -= Tune;
        Input.JoyConnectionChanged -= OnConnection;
    }

    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventJoypadButton button:
                if (button.Pressed)
                {
                    Recognise(button.Device);
                    Use(true);
                }

                OnButton(button);
                break;

            case InputEventJoypadMotion motion:
                _axes[motion.Axis] = motion.AxisValue;

                if (Mathf.Abs(motion.AxisValue) > Pushed)
                {
                    Recognise(motion.Device);
                    Use(true);
                }

                OnStick();

                // The walk through a screen is this node's own: it repeats while held.
                if (Current is not null)
                {
                    GetViewport().SetInputAsHandled();
                }

                break;

            case InputEventMouseMotion mouse when mouse.Relative.Length() >= MouseNudge && IsTakenInHand():
            case InputEventMouseButton { Pressed: true }:
            case InputEventKey { Pressed: true, Echo: false }:
                Use(false);
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (_held is { } way && (_untilRepeat -= delta) <= 0)
        {
            _untilRepeat = NextRepeats;
            Step(way);
        }

        Follow();
    }

    private bool IsTakenInHand()
    {
        var now = Time.GetTicksMsec();
        _mouseMoves = now - _mouseMovedAt <= MousePauseMs ? _mouseMoves + 1 : 1;
        _mouseMovedAt = now;
        return _mouseMoves >= MouseMoves;
    }

    private float Axis(JoyAxis axis)
    {
        var value = _axes.GetValueOrDefault(axis);
        return Mathf.Abs(value) < Slack ? 0f : (value - Mathf.Sign(value) * Slack) / (1f - Slack);
    }

    private void Use(bool pad)
    {
        if (_inUse == pad)
        {
            return;
        }

        _inUse = pad;
        _glass.Visible = pad;
        SyncPointer();
        Retune();
        Changed?.Invoke();
    }

    private void SyncPointer()
    {
        var mode = _captured ? Input.MouseModeEnum.Captured
            : _inUse ? Input.MouseModeEnum.Hidden
            : Input.MouseModeEnum.Visible;

        if (Input.MouseMode != mode)
        {
            Input.MouseMode = mode;
        }
    }

    /// <summary>Takes note of whose pad it is, for the signs on its buttons.</summary>
    private static void Recognise(int device)
    {
        var name = Input.GetJoyName(device);
        bool Says(params string[] words) => words.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

        Make = Says("PS3", "PS4", "PS5", "DualSense", "DualShock", "Sony", "PlayStation") ? PadMake.PlayStation
            : OnDeck || Says("Steam Deck") ? PadMake.Deck
            : PadMake.Xbox;
    }

    private void OnConnection(long device, bool connected)
    {
        if (!connected)
        {
            // Unplugged with a stick held over, it would stay held.
            _axes.Clear();
            _held = null;
        }
    }

    private void OnButton(InputEventJoypadButton button)
    {
        if (WayOf(button.ButtonIndex) is { } way)
        {
            if (button.Pressed)
            {
                Hold(way, byStick: false);
            }
            else if (_held == way && !_heldByStick)
            {
                _held = null;
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (!button.Pressed || Current is not { } screen)
        {
            return;
        }

        switch (button.ButtonIndex)
        {
            case JoyButton.B:
                GetViewport().SetInputAsHandled();
                screen.Back?.Invoke();
                break;

            // There is no keyboard on a pad: a field is written in with its own keys.
            case JoyButton.A when GetViewport().GuiGetFocusOwner() is LineEdit field:
                GetViewport().SetInputAsHandled();

                if (field.Editable)
                {
                    _overlay.AddChild(new NumberPad(field));
                }

                break;
        }
    }

    private static Direction? WayOf(JoyButton button) => button switch
    {
        JoyButton.DpadUp => Direction.North,
        JoyButton.DpadRight => Direction.East,
        JoyButton.DpadDown => Direction.South,
        JoyButton.DpadLeft => Direction.West,
        _ => null,
    };

    /// <summary>The left stick, taken for a cross.</summary>
    private void OnStick()
    {
        var stick = new Vector2(_axes.GetValueOrDefault(JoyAxis.LeftX), _axes.GetValueOrDefault(JoyAxis.LeftY));
        var reach = Mathf.Max(Mathf.Abs(stick.X), Mathf.Abs(stick.Y));

        if (reach < Released)
        {
            if (_heldByStick)
            {
                _held = null;
                _heldByStick = false;
            }

            return;
        }

        if (reach < Pushed)
        {
            return;
        }

        var way = Mathf.Abs(stick.X) > Mathf.Abs(stick.Y)
            ? stick.X > 0f ? Direction.East : Direction.West
            : stick.Y > 0f ? Direction.South : Direction.North;

        if (_held != way)
        {
            Hold(way, byStick: true);
        }
    }

    private void Hold(Direction way, bool byStick)
    {
        _held = way;
        _heldByStick = byStick;
        _untilRepeat = FirstRepeat;
        Step(way);
    }

    private void Step(Direction way)
    {
        if (Current is not { } screen)
        {
            Stepped?.Invoke(way);
            return;
        }

        if (GetViewport().GuiGetFocusOwner() is not { } from)
        {
            return;
        }

        if (from is Slider slider && (way is Direction.East or Direction.West))
        {
            slider.Value += slider.Step * (way == Direction.East ? 1 : -1);
            return;
        }

        if (from.FindValidFocusNeighbor(SideOf(way)) is { } to)
        {
            // Noted first: taking the focus can make the screen rebuild itself.
            screen.Last = to.GetGlobalRect().GetCenter();
            to.GrabFocus();
        }
    }

    private static Side SideOf(Direction way) => way switch
    {
        Direction.North => Side.Top,
        Direction.East => Side.Right,
        Direction.South => Side.Bottom,
        _ => Side.Left,
    };

    // ------------------------------------------------------------- the focus

    /// <summary>What can be pressed, slid or written in — and anything else that says it
    /// can be pressed, by joining the group.</summary>
    public const string Pressable = "pressable";

    private static bool TakesFocus(Node node) =>
        node is BaseButton or Slider or LineEdit || node.IsInGroup(Pressable);

    private static IEnumerable<Control> Focusables(Node root) => root.GetChildren()
        .Where(child => !child.IsQueuedForDeletion())
        .SelectMany(child => (TakesFocus(child) ? new[] { (Control)child } : []).Concat(Focusables(child)));

    private void Tune(Node node)
    {
        if (_screens.Count > 0 && TakesFocus(node))
        {
            Tune((Control)node, Current);
        }
    }

    /// <summary>Only what is on offer takes the focus, and only from the pad — but for a
    /// field, which a click must be able to write in.</summary>
    private void Tune(Control control, Screen? current) =>
        control.FocusMode = _inUse && current is not null && current.Root.IsAncestorOf(control)
            || !_inUse && control is LineEdit
                ? Control.FocusModeEnum.All
                : Control.FocusModeEnum.None;

    private void Retune()
    {
        var current = Current;

        foreach (var screen in _screens.Where(screen => IsInstanceValid(screen.Root)))
        {
            foreach (var control in Focusables(screen.Root))
            {
                Tune(control, current);
            }
        }

        Tell(current);
    }

    /// <summary>Keeps the focus on the screen on offer, and the ring round it.</summary>
    private void Follow()
    {
        if (!_inUse || Current is not { } screen)
        {
            _ring.Visible = false;
            return;
        }

        var owner = GetViewport().GuiGetFocusOwner();

        if (owner is null || !screen.Root.IsAncestorOf(owner) || !owner.IsVisibleInTree())
        {
            owner = Start(screen);
            owner?.GrabFocus();
        }

        _ring.Visible = owner is not null;

        if (owner is null)
        {
            return;
        }

        var around = owner.GetGlobalRect();
        screen.Last = around.GetCenter();
        around = around.Grow(RingGap);
        _ring.Position = around.Position;
        _ring.Size = around.Size;
    }

    private static Control? Start(Screen screen)
    {
        var all = Focusables(screen.Root).Where(control => control.IsVisibleInTree()).ToList();

        return screen.Last is { } last
            ? all.MinBy(control => control.GetGlobalRect().GetCenter().DistanceSquaredTo(last))
            : screen.First?.Invoke() ?? all.FirstOrDefault();
    }

    /// <summary>The strip along the bottom that says what A and B do on this screen.</summary>
    private void Tell(Screen? current)
    {
        _legend?.QueueFree();
        _legend = null;

        if (!_inUse || current is null)
        {
            return;
        }

        var hints = new List<PadHint>();

        if (Focusables(current.Root).Any())
        {
            hints.Add(new PadHint("Choisir", PadButton.A));
        }

        if (current.Back is not null)
        {
            hints.Add(new PadHint("Retour", PadButton.B));
        }

        var strip = Paper.Sheet(16f, 2f, bg: Paper.CardShade, radius: 8f, lift: 2f);
        strip.MouseFilter = Control.MouseFilterEnum.Ignore;
        strip.AddChild(PadGlyph.Legend(hints));
        strip.AnchorLeft = strip.AnchorRight = 0.5f;
        strip.AnchorTop = strip.AnchorBottom = 1f;
        strip.GrowHorizontal = Control.GrowDirection.Both;
        strip.GrowVertical = Control.GrowDirection.Begin;
        strip.OffsetTop = strip.OffsetBottom = -3f;
        _overlay.AddChild(strip);
        _legend = strip;
    }
}
