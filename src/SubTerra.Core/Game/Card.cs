namespace SubTerra.Core.Game;

/// <summary>
/// The cards in front of whoever's turn it is: the common actions, and the two
/// ability columns of their sheet.
/// </summary>
public enum Card
{
    Move,
    Explore,
    Reveal,
    Dig,
    Run,
    Attack,
    Heal,
    PickUp,
    Drop,
    Overexert,
    EndTurn,
    FirstAbility,
    SecondAbility,
}
