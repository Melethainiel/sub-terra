namespace SubTerra.Core.Board;

/// <summary>
/// Going from one lit cell to another without a pointer: which one is meant by a
/// push of the stick, and which one to start on.
/// </summary>
public static class Pointing
{
    /// <summary>How much further a cell feels for each one it is off to the side.</summary>
    private const int Sideways = 2;

    /// <summary>
    /// The cell a push that way goes to from <paramref name="from"/>: the closest on
    /// that side, one straight ahead before one off to the side. None if there is
    /// nothing that way.
    /// </summary>
    public static Cell? Toward(IEnumerable<Cell> cells, Cell from, Direction push) =>
        First(cells.Where(cell => Ahead(from, cell, push) > 0), cell => Ahead(from, cell, push) + Sideways * Aside(from, cell, push));

    /// <summary>The cell closest to <paramref name="from"/>, itself included.</summary>
    public static Cell? Nearest(IEnumerable<Cell> cells, Cell from) =>
        First(cells, cell => Math.Abs(cell.Column - from.Column) + Math.Abs(cell.Row - from.Row));

    /// <summary>The cell that costs least; the northernmost, then the westernmost, of
    /// those that cost the same, whatever order they came in.</summary>
    private static Cell? First(IEnumerable<Cell> cells, Func<Cell, int> cost) =>
        cells.OrderBy(cost).ThenBy(cell => cell.Row).ThenBy(cell => cell.Column).Select(cell => (Cell?)cell).FirstOrDefault();

    private static int Ahead(Cell from, Cell to, Direction push) => push switch
    {
        Direction.North => from.Row - to.Row,
        Direction.East => to.Column - from.Column,
        Direction.South => to.Row - from.Row,
        _ => from.Column - to.Column,
    };

    private static int Aside(Cell from, Cell to, Direction push) => push is Direction.North or Direction.South
        ? Math.Abs(to.Column - from.Column)
        : Math.Abs(to.Row - from.Row);
}
