using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// The paper the whole interface is printed on: its colours, its two typefaces, its icons,
/// and the few shapes everything is built from. The HUD, the accueil, the lobby and
/// Réglages all cut their cards here, so they read as one game box.
/// </summary>
public static class Paper
{
    /// <summary>The lightest sheet: a field to write in, a key's cap.</summary>
    public static readonly Color Field = new("f6ead0");

    public static readonly Color Card = new("ecd9b1");

    public static readonly Color CardShade = new("d8bf90");

    public static readonly Color CardSpine = new("f6e8c8");

    public static readonly Color BorderLine = new("2a1a14");

    public static readonly Color Ink = new("35211a");

    /// <summary>A low, warm accent for a heading or a hint — sienna ink.</summary>
    public static readonly Color Sienna = new("a53a1c");

    /// <summary>Words written straight on the dark, with no card under them.</summary>
    public static readonly Color OnDark = new("f3e2c0");

    public static readonly ShaderMaterial Grain = new()
    {
        Shader = GD.Load<Shader>("res://resources/shaders/paper_grain.gdshader"),
    };

    private const string Fonts = "res://resources/ui/fonts/";

    /// <summary>Cut in wood: titles, names, numbers.</summary>
    public static readonly Font Display = GD.Load<Font>($"{Fonts}LondrinaSolid-Regular.ttf");

    public static readonly Font Heavy = GD.Load<Font>($"{Fonts}LondrinaSolid-Black.ttf");

    /// <summary>Everything that is read rather than glanced at.</summary>
    public static readonly Font Bold = GD.Load<Font>($"{Fonts}AlegreyaSans-ExtraBold-lining.tres");

    // ── Words and pictures ──────────────────────────────────────────────────

    public static Label Text(string text, int size, Color? colour = null, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", colour ?? Ink);
        label.AddThemeFontSizeOverride("font_size", size);

        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }

        return label;
    }

    public static Label Title(string text, int size, Color? colour = null, bool wrap = false)
    {
        var label = Text(text, size, colour, wrap);
        label.AddThemeFontOverride("font", Display);
        return label;
    }

    /// <summary>The note that comes up under the pointer, on the same paper as the rest.</summary>
    public static Theme Tips => _tips ??= MakeTips();

    private static Theme? _tips;

    private static Theme MakeTips()
    {
        var tips = new Theme();
        tips.SetStylebox("panel", "TooltipPanel", WithMargins(CardStyle(borderWidth: 2f, lift: 3f), 12f, 7f));
        tips.SetColor("font_color", "TooltipLabel", Ink);
        tips.SetFontSize("font_size", "TooltipLabel", 17);
        return tips;
    }

    /// <summary>One of the drawn icons (tools/ui/icons.py), by name.</summary>
    public static Texture2D Drawing(string icon) => GD.Load<Texture2D>($"res://resources/ui/icons/{icon}.svg");

    public static TextureRect Icon(string icon, float size) => new()
    {
        Texture = Drawing(icon),
        CustomMinimumSize = Vector2.One * size,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
    };

    /// <summary>
    /// An Explorer's face in a frame of their colour, taken from their own miniature
    /// (<c>StyleBoard</c>, <c>portraits</c>). One without a portrait gets a bare frame.
    /// </summary>
    public static Control Portrait(string? id, Color colour, Vector2 size, float line = 2.5f)
    {
        var frame = new Control { CustomMinimumSize = size, MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = false };

        var back = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        back.AddThemeStyleboxOverride("panel", CardStyle(bg: colour.Lerp(new Color("5a4650"), 0.12f), borderWidth: 0f, radius: 9f));
        frame.AddChild(back);

        var path = $"res://resources/ui/portraits/{id}.png";

        if (id is not null && ResourceLoader.Exists(path))
        {
            var face = new TextureRect
            {
                Texture = GD.Load<Texture2D>(path),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            face.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            face.OffsetLeft = face.OffsetTop = 2f;
            face.OffsetRight = face.OffsetBottom = -2f;
            frame.AddChild(face);
        }

        var rim = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        rim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        rim.AddThemeStyleboxOverride("panel", CardStyle(bg: Colors.Transparent, borderWidth: line, radius: 9f));
        frame.AddChild(rim);
        return frame;
    }

    /// <summary>Hearts in a row, the lost ones left as empty outlines.</summary>
    public static HBoxContainer Hearts(int health, int most, float size)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 1);

        for (var i = 0; i < most; i++)
        {
            row.AddChild(Icon(i < health ? "heart" : "heart_empty", size));
        }

        return row;
    }

    /// <summary>A key's cap, printed the way it looks on the keyboard.</summary>
    public static Control KeyCap(string key, int size = 14)
    {
        var cap = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        cap.AddThemeStyleboxOverride("panel", WithMargins(CardStyle(bg: Field, borderWidth: 1.5f, radius: 5f), 6, 1));
        var label = Text(key, size);
        label.AddThemeFontOverride("font", Bold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.CustomMinimumSize = new Vector2(size * 0.7f, 0f);
        cap.AddChild(label);
        return cap;
    }

    // ── Cards ───────────────────────────────────────────────────────────────

    /// <summary>A sheet of parchment inked round its edge — the one shape every card, panel
    /// and button is cut from. <paramref name="lift"/> is how far it stands off the table.</summary>
    public static InkedBox CardStyle(Color? bg = null, Color? border = null, float borderWidth = 3f, float radius = 14f, float lift = 0f)
    {
        var box = new InkedBox
        {
            Fill = bg ?? Card,
            Line = border ?? BorderLine,
            Width = borderWidth,
            Radius = radius,
            Lift = lift,
        };
        return WithMargins(box, borderWidth, borderWidth);
    }

    public static InkedBox WithMargins(InkedBox style, float horizontal, float vertical)
    {
        style.ContentMarginLeft = horizontal;
        style.ContentMarginRight = horizontal;
        style.ContentMarginTop = vertical;
        style.ContentMarginBottom = vertical;
        return style;
    }

    /// <summary>A card with something in it.</summary>
    public static PanelContainer Sheet(float horizontal = 20f, float vertical = 16f, Color? bg = null, Color? border = null, float radius = 14f, float lift = 5f)
    {
        var sheet = new PanelContainer { Material = Grain };
        sheet.AddThemeStyleboxOverride("panel", WithMargins(CardStyle(bg, border, radius: radius, lift: lift), horizontal, vertical));
        return sheet;
    }

    /// <summary>The thin rule between two panes of the same card.</summary>
    public static ColorRect Divider(bool vertical = true) => new()
    {
        Color = BorderLine with { A = 0.3f },
        CustomMinimumSize = vertical ? new Vector2(2f, 0f) : new Vector2(0f, 2f),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>What the paper screens lie on: the mountain, out of focus.</summary>
    public static Control Backdrop()
    {
        var backdrop = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/backdrop.gdshader") },
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return backdrop;
    }

    // ── Controls ────────────────────────────────────────────────────────────

    /// <summary>
    /// A button cut from the same card. It never takes the keyboard focus — otherwise
    /// Space would press the last thing clicked instead of ending the turn.
    /// </summary>
    public static Button Button(string text, Action onPress, int size = 20, Color? bg = null, float horizontal = 18f, float vertical = 7f)
    {
        var button = new Button { Text = text };
        Dress(button, size, bg, horizontal, vertical);
        button.Pressed += onPress;
        return button;
    }

    public static void Dress(Button button, int size = 20, Color? bg = null, float horizontal = 18f, float vertical = 7f)
    {
        var rest = bg ?? CardSpine;
        button.FocusMode = Control.FocusModeEnum.None;
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.Material = Grain;

        InkedBox Face(Color fill, float lift, Color? line = null) =>
            WithMargins(CardStyle(fill, line, borderWidth: 2.5f, radius: 9f, lift: lift), horizontal, vertical);

        button.AddThemeStyleboxOverride("normal", Face(rest, 3f));
        button.AddThemeStyleboxOverride("hover", Face(rest.Lightened(0.28f), 4f, Sienna));
        button.AddThemeStyleboxOverride("pressed", Face(rest.Darkened(0.12f), 0f));
        button.AddThemeStyleboxOverride("hover_pressed", Face(rest.Darkened(0.12f), 0f));
        button.AddThemeStyleboxOverride("disabled", Face(rest.Lerp(CardShade, 0.7f), 0f, BorderLine with { A = 0.5f }));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeFontOverride("font", Display);
        button.AddThemeFontSizeOverride("font_size", size);
        Inks(button, Ink);
        button.AddThemeColorOverride("font_disabled_color", Ink with { A = 0.45f });
    }

    /// <summary>A button that is only words, for the way out of a screen.</summary>
    public static Button Link(string text, Action onPress, int size = 20)
    {
        var button = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };

        foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
        {
            button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        }

        button.AddThemeFontOverride("font", Display);
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", OnDark with { A = 0.75f });
        button.AddThemeColorOverride("font_hover_color", Palette.Key);
        button.AddThemeColorOverride("font_pressed_color", Palette.Key);
        button.Pressed += onPress;
        return button;
    }

    private static void Inks(Button button, Color colour)
    {
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
        {
            button.AddThemeColorOverride(state, colour);
        }
    }

    /// <summary>
    /// A row of mutually exclusive choices on one strip of card. <paramref name="selected"/>
    /// names which is active; <paramref name="onPick"/> is told which one was clicked.
    /// </summary>
    public static Control Segmented(IReadOnlyList<string> options, int selected, Action<int> onPick)
    {
        var frame = new PanelContainer();
        frame.AddThemeStyleboxOverride("panel", WithMargins(CardStyle(bg: CardShade, borderWidth: 2.5f, radius: 9f), 4f, 4f));

        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 2);
        frame.AddChild(row);

        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var active = i == selected;
            var pill = new Button
            {
                Text = options[i],
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            };

            InkedBox Pill(Color fill) => WithMargins(new InkedBox { Fill = fill, Width = 0f, Radius = 6f, Edge = false }, 12f, 4f);

            pill.AddThemeStyleboxOverride("normal", Pill(active ? Ink : Colors.Transparent));
            pill.AddThemeStyleboxOverride("hover", Pill(active ? Ink : BorderLine with { A = 0.14f }));
            pill.AddThemeStyleboxOverride("pressed", Pill(Ink));
            pill.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            Inks(pill, active ? CardSpine : Ink);
            pill.AddThemeFontOverride("font", Display);
            pill.AddThemeFontSizeOverride("font_size", 17);
            pill.Pressed += () => onPick(index);
            row.AddChild(pill);
        }

        return frame;
    }

    /// <summary>A slider on paper: a groove, filled in sienna up to the grabber.</summary>
    public static void Slider(HSlider slider)
    {
        InkedBox Rail(Color colour) => WithMargins(new InkedBox { Fill = colour, Line = BorderLine, Width = 2f, Radius = 5f, Edge = false }, 5f, 5f);

        slider.AddThemeStyleboxOverride("slider", Rail(CardShade));
        slider.AddThemeStyleboxOverride("grabber_area", Rail(Sienna));
        slider.AddThemeStyleboxOverride("grabber_area_highlight", Rail(Sienna.Lightened(0.15f)));

        foreach (var state in new[] { "grabber", "grabber_highlight", "grabber_disabled" })
        {
            slider.AddThemeIconOverride(state, Drawing("grabber"));
        }

        slider.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        slider.FocusMode = Control.FocusModeEnum.None;
    }

    /// <summary>A text field on paper: ink on a lighter card, sienna round it when written in.</summary>
    public static void TextField(LineEdit edit)
    {
        InkedBox Box(Color border, float width) => WithMargins(CardStyle(bg: Field, border: border, borderWidth: width, radius: 7f), 10f, 5f);

        edit.AddThemeStyleboxOverride("normal", Box(BorderLine, 2f));
        edit.AddThemeStyleboxOverride("focus", Box(Sienna, 3f));
        edit.AddThemeStyleboxOverride("read_only", Box(BorderLine with { A = 0.4f }, 2f));
        edit.AddThemeColorOverride("font_color", Ink);
        edit.AddThemeColorOverride("font_uneditable_color", Ink with { A = 0.55f });
        edit.AddThemeColorOverride("font_placeholder_color", Ink with { A = 0.45f });
        edit.AddThemeColorOverride("caret_color", Ink);
        edit.AddThemeColorOverride("selection_color", Sienna with { A = 0.3f });
        edit.AddThemeFontSizeOverride("font_size", 17);
    }

    /// <summary>A printed checkbox — a square of paper, ticked by hand once it's on.</summary>
    public static Control Checkbox(bool value, Action<bool> onToggle)
    {
        var box = new Button
        {
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(30, 30),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };

        box.AddThemeStyleboxOverride("normal", CardStyle(bg: Field, borderWidth: 2.5f, radius: 6f));
        box.AddThemeStyleboxOverride("hover", CardStyle(bg: Field, border: Sienna, borderWidth: 2.5f, radius: 6f));
        box.AddThemeStyleboxOverride("pressed", CardStyle(bg: CardShade, borderWidth: 2.5f, radius: 6f));
        box.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var tick = Icon("check", 20f);
        tick.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, margin: 5);
        tick.Visible = value;
        box.AddChild(tick);

        // The tick is the box's own state: it flips itself and only then tells the caller.
        box.Pressed += () =>
        {
            tick.Visible = !tick.Visible;
            onToggle(tick.Visible);
        };

        return box;
    }
}
