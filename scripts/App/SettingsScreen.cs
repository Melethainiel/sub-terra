using Godot;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// Réglages: only what already does something in this build. Plein écran, the quality of
/// the picture and the vue par défaut are real and saved; the commands card underneath is a straight
/// reprint of <see cref="ActionCards"/>, the same data the HUD deals its
/// hand from, plus the keys no card carries — or what
/// the buttons of the pad do, while one is in use.
/// </summary>
public partial class SettingsScreen : Control
{
    /// <summary>The bindings <see cref="ActionCards"/> doesn't carry, because they're not
    /// card presses.</summary>
    private static readonly (string Key, string Label)[] ExtraKeys =
    [
        ("Molette / + −", "Zoomer la vue du dessus"),
        ("Flèches", "Déplacer la vue zoomée (ou clic du milieu)"),
        ("V", "Basculer vue FPS ↔ vue du dessus"),
        ("F1", "Aide : le but, un tour, les actions, le dé de Péril"),
        ("Échap", "Annuler / revenir à la vue du dessus / menu de partie"),
    ];

    private Control _commands = null!;

    private Label _viewNote = null!;

    private Control _fullscreen = null!;

    private Control _viewRow = null!;

    private Control _qualityRow = null!;

    private Label _qualityNote = null!;

    public override void _Ready()
    {
        Audio.Instance?.Menu();

        AddChild(Paper.Backdrop());

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 44);
        margin.AddThemeConstantOverride("margin_right", 44);
        margin.AddThemeConstantOverride("margin_top", 36);
        margin.AddThemeConstantOverride("margin_bottom", 36);
        AddChild(margin);

        var stage = new VBoxContainer();
        stage.AddThemeConstantOverride("separation", 18);
        margin.AddChild(stage);

        stage.AddChild(BuildHeader());

        var sections = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        sections.AddThemeConstantOverride("separation", 26);
        stage.AddChild(sections);

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(500f, 0f) };
        left.AddThemeConstantOverride("separation", 26);
        left.AddChild(BuildDisplaySection());
        left.AddChild(BuildSoundSection());
        sections.AddChild(left);
        _commands = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        sections.AddChild(_commands);

        NameControls();
        Pad.Changed += NameControls;
        Pad.Offer(this, GoHome, () => _fullscreen);
    }

    public override void _ExitTree() => Pad.Changed -= NameControls;

    private void GoHome() => GetTree().ChangeSceneToFile("res://scenes/app/Home.tscn");

    /// <summary>Everything that names a key, or a button of the pad if that is what is in
    /// hand.</summary>
    private void NameControls()
    {
        foreach (var child in _commands.GetChildren())
        {
            child.QueueFree();
        }

        _commands.AddChild(BuildCommandsSection());
        _viewNote.Text = $"{(Pad.InUse ? "Un bouton" : "V")} bascule entre les deux en cours de partie.";
    }

    private Control BuildHeader()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 22);
        row.AddChild(Paper.Link("‹ Accueil", GoHome, 22));
        row.AddChild(Paper.Title("Réglages", 48, Paper.OnDark));
        return row;
    }

    private static (PanelContainer Panel, VBoxContainer Column) BuildCard(string heading, Color accent)
    {
        var panel = Paper.Sheet(26f, 20f, lift: 7f);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 11);
        panel.AddChild(col);

        col.AddChild(Paper.Title(heading, 30, Paper.Sienna));
        col.AddChild(new ColorRect { Color = accent.Darkened(0.1f), CustomMinimumSize = new Vector2(0, 4) });

        return (panel, col);
    }

    private Control BuildDisplaySection()
    {
        var (panel, col) = BuildCard("Affichage", Palette.Unknown);

        var fullscreen = new HBoxContainer();
        fullscreen.AddThemeConstantOverride("separation", 12);
        _fullscreen = Paper.Checkbox(Settings.Fullscreen, on => Settings.Fullscreen = on);
        fullscreen.AddChild(_fullscreen);
        fullscreen.AddChild(Paper.Text("Plein écran", 18));
        col.AddChild(fullscreen);

        col.AddChild(Paper.Title("Qualité de l'image", 20));
        _qualityRow = new MarginContainer();
        col.AddChild(_qualityRow);
        _qualityNote = Note("");
        col.AddChild(_qualityNote);
        RebuildQualityRow();

        col.AddChild(Paper.Title("Vue par défaut", 20));
        _viewRow = new MarginContainer();
        col.AddChild(_viewRow);
        RebuildViewRow();
        _viewNote = Note("");
        col.AddChild(_viewNote);

        return panel;
    }

    private static Label Note(string text) => Paper.Text(text, 15, Paper.Ink with { A = 0.7f }, wrap: true);

    /// <summary>One slider per audio bus, saved as it moves.</summary>
    private static Control BuildSoundSection()
    {
        var (panel, col) = BuildCard("Son", Palette.Support);

        foreach (var (bus, label, _) in Settings.Buses)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);

            var name = Paper.Text(label, 18);
            name.CustomMinimumSize = new Vector2(110, 0);
            row.AddChild(name);

            var slider = new HSlider
            {
                MinValue = 0,
                MaxValue = 1,
                Step = 0.05,
                Value = Settings.Volume(bus),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            slider.ValueChanged += value =>
            {
                Settings.SetVolume(bus, (float)value);

                // Heard as it is set, for anything but the music, which is already playing.
                if (bus is "Sfx" or "Master")
                {
                    Audio.Instance?.Play("ui_click", -6f);
                }
            };
            Paper.Slider(slider);
            row.AddChild(slider);

            col.AddChild(row);
        }

        return panel;
    }

    /// <summary>What each level gives, said plainly: the machine decides, not taste.</summary>
    private void RebuildQualityRow()
    {
        foreach (var child in _qualityRow.GetChildren())
        {
            child.QueueFree();
        }

        _qualityRow.AddChild(Paper.Segmented(["Légère", "Moyenne", "Haute"], (int)Settings.Quality, i =>
        {
            Settings.Quality = (Settings.QualityLevel)i;
            RebuildQualityRow();
        }));

        _qualityNote.Text = Settings.Quality switch
        {
            Settings.QualityLevel.Low => "Ni ombres des torches ni brume : pour un portable ou une puce graphique intégrée.",
            Settings.QualityLevel.Medium => "Ombres, brume et occlusion ambiante.",
            _ => "En plus : la lumière rebondit sur la roche (illumination globale) et se reflète. Demande une vraie carte graphique.",
        };
    }

    private void RebuildViewRow()
    {
        foreach (var child in _viewRow.GetChildren())
        {
            child.QueueFree();
        }

        _viewRow.AddChild(Paper.Segmented(["Vue du dessus", "Première personne"], Settings.DefaultViewIsFps ? 1 : 0, i =>
        {
            Settings.DefaultViewIsFps = i == 1;
            RebuildViewRow();
        }));
    }

    private static Control BuildCommandsSection()
    {
        var (panel, col) = BuildCard("Commandes", Palette.Meta);
        panel.SizeFlagsVertical = SizeFlags.ShrinkBegin;

        if (Pad.InUse)
        {
            foreach (var hint in PadGlyph.Commands)
            {
                col.AddChild(BuildPadRow(hint));
            }

            return panel;
        }

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 34);
        grid.AddThemeConstantOverride("v_separation", 9);
        col.AddChild(grid);

        foreach (var card in ActionCards.All)
        {
            grid.AddChild(BuildKeyRow(card.Key, card.Name, card.Icon));
        }

        grid.AddChild(BuildKeyRow("1 · 2", "Capacités de l'Explorateur", "ability"));
        col.AddChild(Paper.Divider(vertical: false));

        foreach (var (key, label) in ExtraKeys)
        {
            col.AddChild(BuildKeyRow(key, label));
        }

        return panel;
    }

    private static Control BuildPadRow(PadHint hint)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);

        var buttons = new HBoxContainer { CustomMinimumSize = new Vector2(104f, 36f), Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 6);

        foreach (var button in hint.Buttons)
        {
            buttons.AddChild(PadGlyph.Make(button, 30f));
        }

        row.AddChild(buttons);
        row.AddChild(Paper.Text(hint.Words, 18));
        return row;
    }

    private static Control BuildKeyRow(string key, string label, string? icon = null)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);

        if (icon is not null)
        {
            row.AddChild(Paper.Icon(icon, 32f));
        }

        // The keys line up in a column of their own, as wide as the longest of them.
        var seat = new CenterContainer { CustomMinimumSize = new Vector2(icon is null ? 130 : 66, 0) };
        seat.AddChild(Paper.KeyCap(key, 16));
        row.AddChild(seat);
        row.AddChild(Paper.Text(label, 18));
        return row;
    }
}
