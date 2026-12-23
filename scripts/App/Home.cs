using Godot;
using SubTerra.Presentation;

namespace SubTerra.App;

/// <summary>
/// The accueil: the party round its fire, the Guardian behind, and the doors — Solo,
/// Coopératif, Réglages. Nothing here decides anything about a game; it only sends the
/// player on to whichever screen answers that door.
/// </summary>
public partial class Home : Control
{
    private const float MenuWidth = 330f;

    public override void _Ready()
    {
        Settings.Apply();
        Audio.Instance?.Menu();

        AddChild(new TitleScene());
        AddChild(BuildShade());

        var stage = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        stage.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        stage.OffsetLeft = 96f;
        stage.OffsetRight = 96f + 520f;
        stage.AddThemeConstantOverride("separation", 34);
        AddChild(stage);

        stage.AddChild(BuildBrand());
        stage.AddChild(BuildMenu());

        AddChild(BuildFooter());
    }

    /// <summary>The dark gathers on the side the words are on.</summary>
    private static Control BuildShade()
    {
        var shade = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = TextureFilterEnum.Linear,
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient
                {
                    Offsets = [0f, 0.34f, 0.62f],
                    Colors = [new Color(0.05f, 0.025f, 0.05f, 0.88f), new Color(0.05f, 0.025f, 0.05f, 0.55f), new Color(0.05f, 0.025f, 0.05f, 0f)],
                },
                Width = 256,
                Height = 4,
            },
        };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        return shade;
    }

    private static Control BuildBrand()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", -14);

        foreach (var (word, size, colour) in new[] { ("SUB", 118, Paper.OnDark), ("TERRA II", 118, Palette.Unknown) })
        {
            var title = Paper.Title(word, size, colour);
            title.AddThemeFontOverride("font", Paper.Heavy);
            title.AddThemeColorOverride("font_outline_color", Paper.BorderLine);
            title.AddThemeConstantOverride("outline_size", 18);
            title.AddThemeColorOverride("font_shadow_color", new Color("a5301a"));
            title.AddThemeConstantOverride("shadow_offset_x", 4);
            title.AddThemeConstantOverride("shadow_offset_y", 7);
            title.AddThemeConstantOverride("shadow_outline_size", 18);
            title.AddThemeConstantOverride("line_spacing", -20);
            box.AddChild(title);
        }

        var subtitle = Paper.Title("Au bord de l'enfer", 34, Paper.OnDark);
        subtitle.AddThemeColorOverride("font_outline_color", Paper.BorderLine);
        subtitle.AddThemeConstantOverride("outline_size", 10);
        var under = new MarginContainer();
        under.AddThemeConstantOverride("margin_top", 26);
        under.AddThemeConstantOverride("margin_left", 6);
        under.AddChild(subtitle);
        box.AddChild(under);
        return box;
    }

    private Control BuildMenu()
    {
        var menu = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(MenuWidth, 0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        };
        menu.AddThemeConstantOverride("separation", 14);

        // A game left mid-way, if one still replays: it comes first.
        if (SaveGame.Read() is { } saved)
        {
            menu.AddChild(BuildDoor("Reprendre la partie", "round", () =>
            {
                Session.Resume = saved;
                Session.Party = [.. saved.Party.Select(sheet => new Session.Seat(sheet, Session.HostPeer))];
                Session.Seed = saved.Seed;
                Session.Difficulty = saved.Difficulty;
                Session.IsOnline = false;
                Session.IsHost = true;
                Session.LocalPeer = Session.HostPeer;
                GetTree().ChangeSceneToFile("res://scenes/app/Main.tscn");
            }));
        }

        menu.AddChild(BuildDoor("Solo", "explore", () =>
        {
            Session.RequestedMode = Session.LobbyMode.Solo;
            GetTree().ChangeSceneToFile("res://scenes/app/Lobby.tscn");
        }));

        menu.AddChild(BuildDoor("Coopératif", "leader", () =>
        {
            Session.RequestedMode = Session.LobbyMode.Coop;
            GetTree().ChangeSceneToFile("res://scenes/app/Lobby.tscn");
        }));

        menu.AddChild(BuildDoor("Réglages", "dig", () =>
            GetTree().ChangeSceneToFile("res://scenes/app/SettingsScreen.tscn")));

        return menu;
    }

    /// <summary>One door: a card with its drawing, that slides forward under the pointer.</summary>
    private static Control BuildDoor(string label, string icon, Action onChosen)
    {
        var place = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        var door = Paper.Button(label, onChosen, 30, horizontal: 20f, vertical: 9f);
        door.Alignment = HorizontalAlignment.Left;
        door.Icon = Paper.Drawing(icon);
        door.TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        door.AddThemeConstantOverride("icon_max_width", 36);
        door.AddThemeConstantOverride("h_separation", 16);
        place.AddChild(door);

        void Slide(int to)
        {
            var tween = place.CreateTween();
            tween.TweenMethod(Callable.From((int x) =>
            {
                place.AddThemeConstantOverride("margin_left", x);
                place.AddThemeConstantOverride("margin_right", -x);
            }), place.GetThemeConstant("margin_left"), to, 0.12f);
        }

        door.MouseEntered += () => Slide(14);
        door.MouseExited += () => Slide(0);
        return place;
    }

    private Control BuildFooter()
    {
        // Anchored to the bottom edge and grown upwards from it, or it would sit below
        // the screen.
        var bar = new MarginContainer { GrowVertical = GrowDirection.Begin, MouseFilter = MouseFilterEnum.Ignore };
        bar.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide, LayoutPresetMode.Minsize);
        bar.AddThemeConstantOverride("margin_left", 98);
        bar.AddThemeConstantOverride("margin_right", 40);
        bar.AddThemeConstantOverride("margin_bottom", 26);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(Paper.Link("Quitter", () => GetTree().Quit(), 22));
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        var colophon = Paper.Text($"Édition numérique · v{ProjectSettings.GetSetting("application/config/version")}", 16, Paper.OnDark with { A = 0.65f });
        colophon.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(colophon);
        bar.AddChild(row);
        return bar;
    }
}
