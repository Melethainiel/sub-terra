using Godot;
using SubTerra.Core.Game;

namespace SubTerra.Presentation;

/// <summary>One action card, and the keyboard shortcut printed on
/// it — the same fact the Réglages screen's command reference reprints, so the two
/// can never drift apart.</summary>
public sealed record ActionCardInfo(
    Card Card,
    string Name,
    string Icon,
    string Cost,
    string Key,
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
        new(Card.Move, "Se déplacer", "move", "1 PA", "M", Palette.Step),
        new(Card.Explore, "Explorer", "explore", "1 PA", "E", Palette.Unknown),
        new(Card.Reveal, "Révéler", "reveal", "1 PA", "R", Palette.Unknown),
        new(Card.Dig, "Creuser", "dig", "2 PA", "C", Palette.Rubble),
        new(Card.Run, "Courir", "run", "2 PA", "U", Palette.Step),
        new(Card.Attack, "Attaquer", "attack", "1 PA", "A", Palette.Combat),
        new(Card.Heal, "Soigner", "heal", "1 PA", "H", Palette.Support),
        new(Card.PickUp, "Ramasser", "pickup", "1 PA", "P", Palette.Support),
        new(Card.Drop, "Poser", "drop", "1 PA", "D", Palette.Support),
        new(Card.Overexert, "Se dépasser", "overexert", "1 ♥", "O", Palette.Meta),
        new(Card.EndTurn, "Finir le tour", "endturn", "—", "Espace", Palette.Meta),
    ];
}
