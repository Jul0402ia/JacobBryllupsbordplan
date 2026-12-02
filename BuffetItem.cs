namespace JacobBryllupsbordplan;

public enum FoodKind { Starter, Main, Side, Dessert, Drink }

public sealed class BuffetItem
{
    public const int DisplayHeight = 430;
    public const int HalfWidth = 75;
    public const int HalfHeight = 48;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public FoodKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }

    public static string Label(FoodKind kind) => kind switch
    {
        FoodKind.Starter => "Forret",
        FoodKind.Main => "Hovedret",
        FoodKind.Side => "Tilbehør",
        FoodKind.Dessert => "Dessert",
        _ => "Drikkevarer"
    };

    public static string Symbol(FoodKind kind) => kind switch
    {
        FoodKind.Starter => "🥗",
        FoodKind.Main => "🍲",
        FoodKind.Side => "🍞",
        FoodKind.Dessert => "🍰",
        _ => "🥂"
    };

    public static (double X, double Y) NewPosition(List<BuffetItem> items)
    {
        var points = from y in new[] { 65, 165, 265, 365 }
                     from x in new[] { 90, 254, 418, 582, 746, 910 }
                     select (X: (double)x, Y: (double)y);
        return points.FirstOrDefault(point => items.All(item =>
            Math.Abs(point.X - item.X) >= 2 * HalfWidth || Math.Abs(point.Y - item.Y) >= 2 * HalfHeight),
            (X: 500d, Y: 215d));
    }
}
