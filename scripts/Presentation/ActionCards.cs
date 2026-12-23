using Godot;

namespace SubTerra.Presentation;

/// <summary>One action card, and the keyboard shortcut printed on
/// it — the same fact the Réglages screen's command reference reprints, so the two
/// can never drift apart.</summary>
public sealed record ActionCardInfo(
    string Action,
    string Name,
    string Icon,
    string Cost,
    string Key,
    bool Targeted,
    Color Accent);

/// <summary>
/// Every action, in the order they are held along the bottom of the screen — a drawing
/// (tools/ui/icons.py) and a name apiece, what it costs and its key. Shared between the
/// HUD, which deals the cards, and the Réglages screen, which only reprints the keys.
/// </summary>
public static class ActionCards
{
    public static readonly IReadOnlyList<ActionCardInfo> All =
    [
        new("move", "Se déplacer", "move", "1 PA", "M", true, Palette.Step),
        new("explore", "Explorer", "explore", "1 PA", "E", true, Palette.Unknown),
        new("reveal", "Révéler", "reveal", "1 PA", "R", true, Palette.Unknown),
        new("dig", "Creuser", "dig", "2 PA", "C", true, Palette.Rubble),
        new("run", "Courir", "run", "2 PA", "U", true, Palette.Step),
        new("attack", "Attaquer", "attack", "1 PA", "A", false, Palette.Combat),
        new("heal", "Soigner", "heal", "1 PA", "H", true, Palette.Support),
        new("pickup", "Ramasser", "pickup", "1 PA", "P", false, Palette.Support),
        new("drop", "Poser", "drop", "1 PA", "D", false, Palette.Support),
        new("overexert", "Se dépasser", "overexert", "1 ♥", "O", false, Palette.Meta),
        new("endturn", "Finir le tour", "endturn", "—", "Espace", false, Palette.Meta),
    ];
}
