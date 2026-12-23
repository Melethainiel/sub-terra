using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// The keys to write in a field with a gamepad: digits and the dot, which is all an
/// address, a port or a seed is made of. What is pressed is written in the field there and
/// then, so its own rules on length and content still hold.
/// </summary>
public partial class NumberPad : ColorRect
{
    private static readonly Vector2 KeySize = new(92f, 62f);

    private readonly LineEdit _field;

    private Label _written = null!;

    public NumberPad(LineEdit field)
    {
        _field = field;
        Color = new Color(0f, 0f, 0f, 0.55f);
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>For Godot, which rebuilds the scripts it reloads with nothing in hand.</summary>
    private NumberPad()
        : this(new LineEdit())
    {
    }

    public override void _Ready()
    {
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var card = Paper.Sheet(28f, 22f, lift: 9f);
        centre.AddChild(card);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        card.AddChild(column);

        var slip = Paper.Sheet(14f, 6f, bg: Paper.Field, radius: 8f, lift: 0f);
        _written = Paper.Title("", 30);
        _written.HorizontalAlignment = HorizontalAlignment.Center;
        slip.AddChild(_written);
        column.AddChild(slip);

        var keys = new GridContainer { Columns = 3 };
        keys.AddThemeConstantOverride("h_separation", 14);
        keys.AddThemeConstantOverride("v_separation", 14);
        column.AddChild(keys);

        Button? first = null;

        foreach (var key in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0" })
        {
            var button = Key(key, () => Write(_field.Text + key));
            first ??= button;
            keys.AddChild(button);
        }

        keys.AddChild(Key("Effacer", () => Write(_field.Text.Length > 0 ? _field.Text[..^1] : ""), 19));
        column.AddChild(Paper.Button("C'est bon", QueueFree, 26, Palette.Step.Lerp(Paper.Card, 0.25f)));

        Show(_field.Text);

        // The screen it was opened from can go, and takes the field with it.
        _field.TreeExiting += Close;
        Pad.Offer(this, QueueFree, () => first);
    }

    public override void _ExitTree() => _field.TreeExiting -= Close;

    private void Close() => QueueFree();

    private static Button Key(string text, Action press, int size = 30)
    {
        var key = Paper.Button(text, press, size, Paper.Field, horizontal: 6f);
        key.CustomMinimumSize = KeySize;
        return key;
    }

    private void Write(string text)
    {
        if (_field.MaxLength > 0 && text.Length > _field.MaxLength)
        {
            return;
        }

        // Set from code, a field does not say it changed.
        _field.Text = text;
        _field.EmitSignal(LineEdit.SignalName.TextChanged, text);
        Show(text);
    }

    private void Show(string text) => _written.Text = text.Length > 0 ? text : _field.PlaceholderText.Length > 0 ? _field.PlaceholderText : " ";
}
