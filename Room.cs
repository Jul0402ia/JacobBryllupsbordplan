namespace JacobBryllupsbordplan;

public sealed record ChairPosition(double X, double Y, bool FixedInRoom = false);

public static class Room
{
    public const int Width = 1000;
    public const int Height = 580;
    public const double TableScale = 0.62;
    public const int ChairRadius = 11;
    private const int Padding = 5;

    public static (double X, double Y) Size(Shape shape) => shape switch
    {
        Shape.Round => (65, 65),
        Shape.Square => (66, 66),
        _ => (91, 48)
    };

    public static (double X, double Y) Chair(Shape shape, int capacity, int seat, bool useCurrentLayout = true)
    {
        var size = Size(shape);
        if (shape == Shape.Round)
        {
            var angle = 2 * Math.PI * (seat - 1) / capacity - Math.PI / 2;
            return ((size.X + 20) * Math.Cos(angle), (size.Y + 20) * Math.Sin(angle));
        }

        // Evenly distribute chairs along each edge, leaving space at the corners.
        var counts = (useCurrentLayout, shape, capacity) switch
        {
            (true, Shape.Rectangle, 6) => new[] { 3, 0, 3, 0 },
            (true, Shape.Rectangle, 8) => new[] { 3, 1, 3, 1 },
            (true, Shape.Square, 2) => new[] { 2, 0, 0, 0 },
            (true, Shape.Square, 4) => new[] { 2, 0, 2, 0 },
            (_, Shape.Square, _) => new[] { (capacity + 3) / 4, (capacity + 1) / 4, (capacity + 2) / 4, capacity / 4 },
            _ => RectangleCounts(capacity)
        };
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

    private static int[] RectangleCounts(int capacity)
    {
        var top = (capacity * 3 + 9) / 10;
        var right = capacity / 5;
        var bottom = (capacity * 3 + 4) / 10;
        return [top, right, bottom, capacity - top - right - bottom];
    }

    public static ChairPosition Chair(WeddingTable table, int seat)
    {
        if (table.CustomChairs.TryGetValue(seat, out var custom))
            return custom.FixedInRoom ? ToTable(table, custom.X, custom.Y) : custom;
        return StartingChair(table, seat);
    }

    public static ChairPosition StartingChair(WeddingTable table, int seat)
    {
        var (x, y) = Chair(table.Shape, table.Capacity, seat, table.UseCurrentChairLayout);
        return new ChairPosition(x, y);
    }

    public static ChairPosition ToRoom(WeddingTable table, double x, double y)
    {
        var angle = table.Rotation * Math.PI / 180;
        return new ChairPosition(table.X + (x * Math.Cos(angle) - y * Math.Sin(angle)) * TableScale,
            table.Y + (x * Math.Sin(angle) + y * Math.Cos(angle)) * TableScale);
    }

    public static ChairPosition ToTable(WeddingTable table, double x, double y)
    {
        var angle = table.Rotation * Math.PI / 180;
        var dx = (x - table.X) / TableScale;
        var dy = (y - table.Y) / TableScale;
        return new ChairPosition(dx * Math.Cos(angle) + dy * Math.Sin(angle),
            -dx * Math.Sin(angle) + dy * Math.Cos(angle));
    }

    public static (double X, double Y) RectangleBounds(double width, double height, double angle)
    {
        var radians = angle * Math.PI / 180;
        var sin = Math.Abs(Math.Sin(radians));
        var cos = Math.Abs(Math.Cos(radians));
        return ((width * cos + height * sin) / 2, (width * sin + height * cos) / 2);
    }

    public static (double X, double Y) Bounds(WeddingTable table)
    {
        if (table.IsBuffet)
            return RectangleBounds(table.BuffetWidth, table.BuffetHeight, table.Rotation);
        var size = Size(table.Shape);
        var angle = table.Rotation * Math.PI / 180;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var x = table.Shape == Shape.Round ? size.X : Math.Abs(size.X * cos) + Math.Abs(size.Y * sin);
        var y = table.Shape == Shape.Round ? size.Y : Math.Abs(size.X * sin) + Math.Abs(size.Y * cos);
        for (var seat = 1; seat <= table.Capacity; seat++)
        {
            if (table.CustomChairs.GetValueOrDefault(seat)?.FixedInRoom == true) continue;
            var chair = Chair(table, seat);
            x = Math.Max(x, Math.Abs(chair.X * cos - chair.Y * sin) + ChairRadius);
            y = Math.Max(y, Math.Abs(chair.X * sin + chair.Y * cos) + ChairRadius);
        }
        return (x * TableScale + Padding, y * TableScale + Padding);
    }

    public static void Clamp(WeddingTable table)
    {
        var (x, y) = Bounds(table);
        table.X = Math.Clamp(table.X, x, Width - x);
        table.Y = Math.Clamp(table.Y, y, Height - y);
    }

    public static (double X, double Y) NewPosition(List<WeddingTable> tables)
    {
        var points = from y in new[] { 85, 220, 360, 495 }
                     from x in new[] { 90, 255, 420, 580, 745, 910 }
                     select (X: (double)x, Y: (double)y);
        return points.OrderByDescending(point => tables.Count == 0
            ? 0
            : tables.Min(table => Math.Pow(point.X - table.X, 2) + Math.Pow(point.Y - table.Y, 2))).First();
    }
}
