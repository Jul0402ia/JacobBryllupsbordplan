namespace JacobBryllupsbordplan;

public static class Room
{
    public const int Width = 1000;
    public const int Height = 580;
    public const int ChairRadius = 11;
    private const int Padding = 5;

    public static (double X, double Y) Size(Shape shape) => shape switch
    {
        Shape.Round => (65, 65),
        Shape.Square => (66, 66),
        _ => (91, 48)
    };

    public static (double X, double Y) Chair(Shape shape, int capacity, int seat)
    {
        var size = Size(shape);
        if (shape == Shape.Round)
        {
            var angle = 2 * Math.PI * (seat - 1) / capacity - Math.PI / 2;
            return ((size.X + 20) * Math.Cos(angle), (size.Y + 20) * Math.Sin(angle));
        }

        // Evenly distribute chairs along each edge, leaving space at the corners.
        var counts = shape == Shape.Square
            ? new[] { (capacity + 3) / 4, (capacity + 1) / 4, (capacity + 2) / 4, capacity / 4 }
            : new[] { (capacity * 3 + 9) / 10, capacity / 5,
                (capacity * 3 + 4) / 10, 0 };
        counts[3] = capacity - counts[0] - counts[1] - counts[2];
        var index = seat - 1;
        for (var edge = 0; edge < counts.Length; edge++)
        {
            var count = counts[edge];
            if (index >= count)
            {
                index -= count;
                continue;
            }

            var fraction = (index + 0.5) / count * 2 - 1;
            return edge switch
            {
                0 => (fraction * size.X, -size.Y - 20),
                1 => (size.X + 20, fraction * size.Y),
                2 => (-fraction * size.X, size.Y + 20),
                _ => (-size.X - 20, -fraction * size.Y)
            };
        }
        throw new ArgumentOutOfRangeException(nameof(seat));
    }

    public static (double X, double Y) Bounds(WeddingTable table)
    {
        var (x, y) = Size(table.Shape);
        for (var seat = 1; seat <= table.Capacity; seat++)
        {
            var chair = Chair(table.Shape, table.Capacity, seat);
            x = Math.Max(x, Math.Abs(chair.X) + ChairRadius);
            y = Math.Max(y, Math.Abs(chair.Y) + ChairRadius);
        }
        return table.Rotation % 180 == 0 ? (x + Padding, y + Padding) : (y + Padding, x + Padding);
    }

    public static void Clamp(WeddingTable table)
    {
        var (x, y) = Bounds(table);
        table.X = Math.Clamp(table.X, x, Width - x);
        table.Y = Math.Clamp(table.Y, y, Height - y);
    }

    public static (double X, double Y) NewPosition(List<WeddingTable> tables)
    {
        var points = from y in new[] { 105, 290, 475 }
                     from x in new[] { 125, 375, 625, 875 }
                     select (X: (double)x, Y: (double)y);
        return points.OrderByDescending(point => tables.Count == 0
            ? 0
            : tables.Min(table => Math.Pow(point.X - table.X, 2) + Math.Pow(point.Y - table.Y, 2))).First();
    }
}
