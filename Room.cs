namespace JacobBryllupsbordplan;

public readonly record struct RoomLimits(double MinWidth, double MinHeight,
    double WidthFactor = 1, double HeightFactor = 1, double Margin = 0);

public static class Room
{
    public const int Width = 1000;
    public const int Height = 580;
    public const double TableScale = 0.69;
    public const double ChairScale = 0.68;
    public static readonly RoomLimits DanceLimits = new(DanceFloor.MinimumWidth, DanceFloor.MinimumHeight);

    public static bool IsEllipse(Shape? shape) => shape is Shape.Round or Shape.Oval;

    public static (double X, double Y) Size(Shape shape) => shape switch
    {
        Shape.Round => (65, 65),
        Shape.Square => (66, 66),
        Shape.Oval => (91, 56),
        _ => (91, 48)
    };

    public static (double X, double Y) Chair(Shape shape, int capacity, int seat, bool useCurrentLayout = true)
    {
        var size = Size(shape);
        if (IsEllipse(shape))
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

    public static readonly (double Width, double Height) BarSize = (145, 60);

    public static (double Width, double Height) StartingSize(WeddingTable table)
    {
        if (table.StartWidth > 0 && table.StartHeight > 0)
            return (table.StartWidth, table.StartHeight);
        if (table.IsBar) return BarSize;
        if (table.IsServiceTable) return (WeddingTable.DefaultBuffetWidth, WeddingTable.DefaultBuffetHeight);
        var (x, y) = Size(table.Shape);
        return (2 * x * TableScale, 2 * y * TableScale);
    }

    public static RoomRectangle TableRectangle(WeddingTable table)
    {
        if (table.IsServiceTable)
            return new(table.X, table.Y, table.BuffetWidth, table.BuffetHeight, table.Rotation);
        var (x, y) = Size(table.Shape);
        return new(table.X, table.Y, table.TableWidth > 0 ? table.TableWidth : 2 * x * TableScale,
            table.TableHeight > 0 ? table.TableHeight : 2 * y * TableScale, table.Rotation);
    }

    public static (double X, double Y) ChairRatio(WeddingTable table, int seat)
    {
        var size = Size(table.Shape);
        var (x, y) = Chair(table.Shape, table.Capacity, seat, table.UseCurrentChairLayout);
        return (x / (2 * size.X), y / (2 * size.Y));
    }

    public static double ChairFacing(Shape shape, (double X, double Y) ratio)
    {
        if (IsEllipse(shape)) return Math.Atan2(ratio.Y, ratio.X) * 180 / Math.PI + 90;
        if (Math.Abs(ratio.X) > .5) return ratio.X > 0 ? 90 : -90;
        return ratio.Y > 0 ? 180 : 0;
    }

    public static (double X, double Y) PlaceSettingRatio(Shape shape, (double X, double Y) chair)
    {
        if (IsEllipse(shape)) return (chair.X * .64, chair.Y * .64);
        return Math.Abs(chair.X) > .5
            ? (Math.CopySign(.39, chair.X), chair.Y)
            : (chair.X, Math.CopySign(.38, chair.Y));
    }

    public static RoomLimits TableLimits(WeddingTable table)
    {
        if (table.IsServiceTable) return new RoomLimits(55, 30);
        var size = Size(table.Shape);
        var ratios = Enumerable.Range(1, table.Capacity).Select(seat => ChairRatio(table, seat)).ToArray();
        var minScale = table.Capacity >= 16 ? 0.82 : 0.7;
        var start = StartingSize(table);
        return new RoomLimits(Math.Min(start.Width, 2 * size.X * TableScale * minScale),
            Math.Min(start.Height, 2 * size.Y * TableScale * minScale),
            Math.Max(1, 2 * ratios.Max(ratio => Math.Abs(ratio.X))),
            Math.Max(1, 2 * ratios.Max(ratio => Math.Abs(ratio.Y))), 10);
    }

    public static (double X, double Y) RectangleBounds(double width, double height, double angle)
    {
        var radians = angle * Math.PI / 180;
        var sin = Math.Abs(Math.Sin(radians));
        var cos = Math.Abs(Math.Cos(radians));
        return ((width * cos + height * sin) / 2, (width * sin + height * cos) / 2);
    }

    public static void Clamp(WeddingTable table)
    {
        var rectangle = TableRectangle(table).Fit(TableLimits(table));
        (table.X, table.Y) = (rectangle.X, rectangle.Y);
        if (!table.IsServiceTable && (table.TableWidth > 0 || table.TableHeight > 0))
            (table.TableWidth, table.TableHeight) = (rectangle.Width, rectangle.Height);
    }

    public static (double X, double Y) NewPosition(IReadOnlyCollection<(double X, double Y)> positions)
    {
        var points = from y in new[] { 85, 220, 360, 495 }
                     from x in new[] { 90, 255, 420, 580, 745, 910 }
                     select (X: (double)x, Y: (double)y);
        return points.OrderByDescending(point => positions.Count == 0
            ? 0
            : positions.Min(position => Math.Pow(point.X - position.X, 2) + Math.Pow(point.Y - position.Y, 2))).First();
    }
}
