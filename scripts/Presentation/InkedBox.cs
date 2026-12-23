using Godot;

namespace SubTerra.Presentation;

/// <summary>
/// A piece of paper cut out and inked by hand: the frame every card, panel and button of
/// the game is drawn in. The outline wavers a little and is never quite the same thickness
/// twice, and the card throws a hard shadow — the same line and the same light as the
/// miniatures' own (see docs/art/direction-artistique.md).
/// </summary>
public partial class InkedBox : StyleBox
{
    public Color Fill { get; set; } = Colors.White;

    public Color Line { get; set; } = Colors.Black;

    public float Width { get; set; } = 3f;

    public float Radius { get; set; } = 12f;

    /// <summary>How far the card stands off what is under it, in pixels; none draws no shadow.</summary>
    public float Lift { get; set; }

    /// <summary>A lighter line just inside the ink, along the top: the card's own edge.</summary>
    public bool Edge { get; set; } = true;

    private const int CornerSteps = 6;

    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        if (Mathf.Min(rect.Size.X, rect.Size.Y) < Width + 2f)
        {
            return;
        }

        var small = Mathf.Min(rect.Size.X, rect.Size.Y);
        var waver = Mathf.Clamp(small / 60f, 0f, 1f) * 1.1f;
        var outline = Outline(rect.Grow(-Width / 2f), Radius, waver, 0f);

        if (Lift > 0f)
        {
            var shadow = outline.Select(at => at + new Vector2(Lift * 0.7f, Lift)).ToArray();
            Polygon(toCanvasItem, shadow, new Color(0.04f, 0.02f, 0.035f, 0.6f));
            Stroke(toCanvasItem, shadow, new Color(0.04f, 0.02f, 0.035f, 0.6f), Width);
        }

        if (Fill.A > 0f)
        {
            Polygon(toCanvasItem, outline, Fill);
        }

        if (Edge && Fill.A > 0.9f && small > 30f)
        {
            var inside = Outline(rect.Grow(-Width - 1.6f), Mathf.Max(Radius - Width, 1f), waver, 0f);
            // From the left side, over the top, to the right one.
            Stroke(toCanvasItem, inside[..((CornerSteps + 1) * 2)], Fill.Lightened(0.55f) with { A = 0.7f }, 1.6f, closed: false);
        }

        if (Width > 0f && Line.A > 0f)
        {
            Stroke(toCanvasItem, outline, Line, Width);

            if (waver > 0.5f && Width >= 2f)
            {
                // A second pass of the pen, a hair off the first: thick here, thin there.
                Stroke(toCanvasItem, Outline(rect.Grow(-Width / 2f), Radius, waver * 1.5f, 40f), Line, Width * 0.6f);
            }
        }
    }

    /// <summary>The card's outline, clockwise from the left of its top edge.</summary>
    private static Vector2[] Outline(Rect2 rect, float radius, float waver, float salt)
    {
        // Never quite a half-circle: two corners sharing a point is not an outline any more.
        radius = Mathf.Clamp(radius, 0.5f, Mathf.Max(Mathf.Min(rect.Size.X, rect.Size.Y) / 2f - 0.5f, 0.1f));
        var points = new List<Vector2>();
        var corners = new[]
        {
            (rect.Position + new Vector2(radius, radius), Mathf.Pi),
            (new Vector2(rect.End.X - radius, rect.Position.Y + radius), Mathf.Pi * 1.5f),
            (rect.End - new Vector2(radius, radius), 0f),
            (new Vector2(rect.Position.X + radius, rect.End.Y - radius), Mathf.Pi * 0.5f),
        };

        foreach (var (centre, start) in corners)
        {
            for (var step = 0; step <= CornerSteps; step++)
            {
                var angle = start + Mathf.Pi / 2f * step / CornerSteps;
                points.Add(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }

        // The hand shakes slowly along the line, by an amount that depends only on where
        // on the card it is: the same card is drawn the same way every time.
        for (var i = 0; i < points.Count; i++)
        {
            var at = points[i] - rect.Position;
            points[i] += waver * new Vector2(
                Mathf.Sin(at.Y * 0.071f + at.X * 0.013f + rect.Size.X + salt),
                Mathf.Sin(at.X * 0.057f + at.Y * 0.017f + rect.Size.Y + salt));
        }

        return [.. points];
    }

    private static void Polygon(Rid canvas, Vector2[] points, Color colour) =>
        RenderingServer.CanvasItemAddPolygon(canvas, points, new[] { colour });

    private static void Stroke(Rid canvas, Vector2[] points, Color colour, float width, bool closed = true) =>
        RenderingServer.CanvasItemAddPolyline(canvas, closed ? [.. points, points[0], points[1]] : points, new[] { colour }, width, antialiased: true);
}
