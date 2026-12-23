using SubTerra.Core.Board;

namespace SubTerra.Core.Tests;

public class PointingTests
{
    private static readonly Cell Here = new(0, 0);

    [Theory]
    [InlineData(Direction.North, 0, -1)]
    [InlineData(Direction.East, 1, 0)]
    [InlineData(Direction.South, 0, 1)]
    [InlineData(Direction.West, -1, 0)]
    public void APushGoesToTheNeighbourOnThatSide(Direction push, int column, int row)
    {
        var around = DirectionExtensions.All.Select(Here.Neighbour);

        Assert.Equal(new Cell(column, row), Pointing.Toward(around, Here, push));
    }

    [Fact]
    public void StraightAheadComesBeforeCloserButAside() =>
        Assert.Equal(new Cell(3, 0), Pointing.Toward([new Cell(1, 2), new Cell(3, 0)], Here, Direction.East));

    [Fact]
    public void NothingThatWayGoesNowhere()
    {
        Assert.Null(Pointing.Toward([new Cell(0, 1), new Cell(-1, 0), Here], Here, Direction.East));
        Assert.Null(Pointing.Toward([], Here, Direction.East));
        Assert.Null(Pointing.Nearest([], Here));
    }

    [Fact]
    public void TheNearestCanBeWhereOneStands() =>
        Assert.Equal(Here, Pointing.Nearest([new Cell(0, 1), Here], Here));

    /// <summary>
    /// Whatever a card lights, pushing the stick can get to all of it from anywhere in it:
    /// either the tiles a party stands on, wherever they are, or what one Explorer sees
    /// down the galleries.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryLitCellCanBeReachedFromEveryOther(bool downTheGalleries)
    {
        var random = new Random(7);

        Cell Somewhere() => new(random.Next(-4, 5), random.Next(-4, 5));

        Cell Seen() => random.Next(2) == 0 ? new(random.Next(-4, 5), 0) : new(0, random.Next(-4, 5));

        for (var round = 0; round < 5000; round++)
        {
            var cells = Enumerable.Range(0, downTheGalleries ? random.Next(2, 14) : random.Next(2, 7))
                .Select(_ => downTheGalleries ? Seen() : Somewhere())
                .ToHashSet();

            foreach (var start in cells)
            {
                var reached = new HashSet<Cell> { start };
                var next = new Queue<Cell>(reached);

                while (next.TryDequeue(out var cell))
                {
                    foreach (var push in DirectionExtensions.All)
                    {
                        if (Pointing.Toward(cells, cell, push) is { } to && reached.Add(to))
                        {
                            next.Enqueue(to);
                        }
                    }
                }

                Assert.True(reached.SetEquals(cells), $"from {start} in {string.Join(' ', cells)}: {string.Join(' ', cells.Except(reached))} never reached");
            }
        }
    }
}
