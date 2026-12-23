using Godot;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>
/// The rules at a glance, on F1: the goal, a turn, what the actions cost, the six
/// faces of the Peril die, and the keys or the pad's buttons. A reminder for the table, not the rulebook.
/// </summary>
public partial class Hud
{
    private Control? _help;

    private static readonly (PerilFace Face, string Effect)[] PerilEffects =
    [
        (PerilFace.Stumble, "Qui s'est dépassé ce tour perd 1 ♥ de plus."),
        (PerilFace.Lava, "Tous ceux qui sont sur la Lave perdent 1 ♥ ; au bout de la piste, elle réveille le volcan."),
        (PerilFace.Collapse, "On lance le dé : la Ruine de ce chiffre s'effondre (5 ♥ à ceux dessus)."),
        (PerilFace.Trap, "Les pièges de la tuile de l'Explorateur actif, et les fléchettes voisines, se déclenchent."),
        (PerilFace.WakeGuardian, "Un Gardien apparaît sur la tuile Gardien la plus proche."),
        (PerilFace.ActivateGuardians, "Tous les Gardiens s'activent une fois."),
    ];

    /// <summary>Opens the reminder card, or puts it away.</summary>
    public void ToggleHelp()
    {
        if (_help is not null)
        {
            _help.QueueFree();
            _help = null;
            return;
        }

        var veil = new ColorRect { Color = new Color(0f, 0f, 0f, 0.55f), MouseFilter = Control.MouseFilterEnum.Stop };
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        veil.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
            {
                ToggleHelp();
            }
        };

        var centre = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        veil.AddChild(centre);

        var card = Paper.Sheet(30f, 20f, lift: 9f);
        card.MouseFilter = Control.MouseFilterEnum.Ignore;
        centre.AddChild(card);

        var columns = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        columns.AddThemeConstantOverride("separation", 28);
        card.AddChild(columns);

        var left = Column(columns);
        Heading(left, "Le but");
        Line(left, "Poser toutes les tuiles du sac : le Sanctuaire apparaît au bout du Temple.");
        Line(left, "Y déposer les trois Clés : l'Artefact est libéré — et la malédiction tombe.");
        Line(left, "Ressortir par l'Entrée avec l'Artefact avant que le volcan n'engloutisse tout.");
        Heading(left, "Un tour");
        Line(left, "Chaque Explorateur, à partir du Chef : 2 PA d'actions, puis un dé de Péril (deux si maudits).");
        Line(left, "Fin de manche : les Gardiens s'activent deux fois, l'Éruption avance (double si maudits).");
        Heading(left, "Les actions");

        var actions = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        actions.AddThemeConstantOverride("h_separation", 18);
        actions.AddThemeConstantOverride("v_separation", 3);
        left.AddChild(actions);

        foreach (var action in ActionCards.All)
        {
            actions.AddChild(Pictured(action.Icon, $"{action.Name} — {action.Cost.Replace("—", "gratuit")}", 226f, Pad.InUse ? null : action.Key));
        }

        actions.AddChild(Pictured("ability", "Capacités de l'Explorateur", 226f, Pad.InUse ? null : "1 · 2"));

        var right = Column(columns);
        Heading(right, "Le dé de Péril");

        foreach (var (face, effect) in PerilEffects)
        {
            right.AddChild(Pictured(Drawn(face), $"{face.Name()} — {effect}", ColumnWidth));
        }

        Heading(right, "Au plateau");

        if (Pad.InUse)
        {
            foreach (var hint in PadGlyph.Commands)
            {
                right.AddChild(Commanded(hint));
            }

            Lay(veil);
            return;
        }

        Line(right, "Prendre une carte, au bouton ou au clavier, puis cliquer la case visée.");
        Line(right, "Molette ou R : tourner la tuile, ou changer de case, avant de trancher.");
        Line(right, "Vue du dessus : molette ou + / − pour zoomer, flèches ou clic du milieu pour déplacer la vue.");
        Line(right, "V : vue à la première personne ↔ vue du dessus.   Échap ou clic droit : annuler — sinon, le menu (sauvegarder, quitter).");
        Line(right, "F1 : cette aide.");

        Lay(veil);
    }

    private void Lay(Control help)
    {
        AddChild(help);
        _help = help;
        Pad.Offer(help, ToggleHelp);
    }

    /// <summary>What some of the pad's buttons do, the buttons in a column of their own.</summary>
    private static Control Commanded(PadHint hint)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);

        var buttons = new HBoxContainer { CustomMinimumSize = new Vector2(76f, 0f), Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", 4);

        foreach (var button in hint.Buttons)
        {
            buttons.AddChild(PadGlyph.Make(button, 24f));
        }

        row.AddChild(buttons);
        row.AddChild(Paper.Text(hint.Words, 16));
        return row;
    }

    private const float ColumnWidth = 470f;

    private static VBoxContainer Column(Container parent)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(ColumnWidth, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 5);
        parent.AddChild(column);
        return column;
    }

    private static void Heading(Container column, string text) => column.AddChild(Paper.Title(text, 26, Paper.Sienna));

    private static void Line(Container column, string text)
    {
        var label = Paper.Text(text, 16, wrap: true);
        label.CustomMinimumSize = new Vector2(ColumnWidth, 0f);
        column.AddChild(label);
    }

    /// <summary>A line with its drawing in front, and the key that goes with it behind.</summary>
    private static Control Pictured(string icon, string text, float width, string? key = null)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(width, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(Paper.Icon(icon, 28f));
        var label = Paper.Text(text, 16, wrap: true);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(label);

        if (key is not null)
        {
            row.AddChild(Paper.KeyCap(key, 13));
        }

        return row;
    }
}
