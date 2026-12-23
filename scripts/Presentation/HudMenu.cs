using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// The table's own menu — Échap, or the Menu button top right: go back to the game,
/// save it, read the rules, leave for the accueil or quit altogether. The game saves
/// itself after every action; the menu says so, and when it last did.
/// </summary>
public partial class Hud
{
    /// <summary>What was chosen: open, resume, save, help, home, quit.</summary>
    [Signal]
    public delegate void MenuChosenEventHandler(string choice);

    private Control? _menu;

    private PanelContainer? _toast;

    public bool MenuOpen => _menu is not null;

    public bool HelpOpen => _help is not null;

    /// <summary>The Menu button, top right, for whoever looks for one before trying Échap.</summary>
    private void BuildMenuButton()
    {
        var button = Paper.Button("Menu", () => EmitSignal(SignalName.MenuChosen, "open"), 20, horizontal: 14f, vertical: 5f);
        button.Icon = Paper.Drawing("menu");
        button.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
        button.AddThemeConstantOverride("icon_max_width", 22);
        button.AddThemeConstantOverride("h_separation", 8);
        button.ExpandIcon = true;
        button.AnchorLeft = button.AnchorRight = 1f;
        button.OffsetLeft = -128f;
        button.OffsetRight = -18f;
        button.OffsetTop = 16f;
        button.OffsetBottom = 54f;
        AddChild(button);
    }

    /// <summary>Opens the menu, or closes it. <paramref name="saveNote"/> says how the game
    /// is being kept — automatically, and when last; or by the host.</summary>
    public void ToggleMenu(string saveNote, bool canSave)
    {
        if (_menu is not null)
        {
            _menu.QueueFree();
            _menu = null;
            return;
        }

        var veil = new ColorRect { Color = new Color(0f, 0f, 0f, 0.5f), MouseFilter = Control.MouseFilterEnum.Stop };
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var centre = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        veil.AddChild(centre);

        var card = Paper.Sheet(34f, 24f, lift: 9f);
        card.CustomMinimumSize = new Vector2(400f, 0f);
        centre.AddChild(card);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 13);
        card.AddChild(column);

        var title = Paper.Title("Une halte", 40, Paper.Sienna);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);

        void Offer(string text, string choice, Color? bg = null) =>
            column.AddChild(Paper.Button(text, () => EmitSignal(SignalName.MenuChosen, choice), 22, bg));

        Offer("Reprendre la partie", "resume", Palette.Step.Lerp(Paper.Card, 0.3f));

        if (canSave)
        {
            Offer("Sauvegarder", "save");
        }

        Offer("Aide", "help");
        Offer("Quitter vers l'accueil", "home");
        Offer("Quitter le jeu", "quit");

        var note = Paper.Text(saveNote, 15, Ink with { A = 0.75f }, wrap: true);
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.CustomMinimumSize = new Vector2(320f, 0f);
        column.AddChild(note);

        AddChild(veil);
        _menu = veil;
        Pad.Offer(veil, () => EmitSignal(SignalName.MenuChosen, "resume"));
    }

    /// <summary>A short line under the party bar that says something was done, then goes.</summary>
    public void Toast(string text)
    {
        if (IsInstanceValid(_toast))
        {
            _toast!.QueueFree();
        }

        var toast = Paper.Sheet(20f, 7f, border: Palette.Support.Darkened(0.2f), radius: 9f);
        toast.MouseFilter = Control.MouseFilterEnum.Ignore;
        toast.AnchorLeft = toast.AnchorRight = 0.5f;
        toast.OffsetTop = 206f;
        toast.GrowHorizontal = Control.GrowDirection.Both;
        toast.AddChild(Paper.Title(text, 20));
        AddChild(toast);
        _toast = toast;

        var tween = toast.CreateTween();
        tween.TweenInterval(1.8f);
        tween.TweenProperty(toast, "modulate:a", 0f, 0.5f);
        tween.TweenCallback(Callable.From(toast.QueueFree));
    }
}
