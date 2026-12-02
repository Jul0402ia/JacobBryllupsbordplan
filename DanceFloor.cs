namespace JacobBryllupsbordplan;

public sealed class DanceFloor
{
    public const int MinimumWidth = 80;
    public const int MinimumHeight = 60;

    public int Id { get; set; } = 1;
    public double X { get; set; } = 400;
    public double Y { get; set; } = 125;
    public double Width { get; set; } = 200;
    public double Rotation { get; set; }
    public double Height { get; set; } = 110;
}


public readonly record struct RoomRectangle(double X, double Y, double Width, double Height, double Rotation)
{
    public RoomRectangle Fit(RoomLimits limits)
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) ||
            !double.IsFinite(Height) || !double.IsFinite(Rotation))
            throw new PlanException("Vælg en gyldig størrelse, vinkel og placering.");

        var rotation = ((Rotation % 360) + 360) % 360;
        var width = Math.Clamp(Width, limits.MinWidth, Room.Width);
        var height = Math.Clamp(Height, limits.MinHeight, Room.Height);
        var (bx, by) = Room.RectangleBounds(width * limits.WidthFactor, height * limits.HeightFactor, rotation);
        var scale = Math.Min(1, Math.Min((Room.Width - 2 * limits.Margin) / (2 * bx), (Room.Height - 2 * limits.Margin) / (2 * by)));
        width *= scale;
        height *= scale;
        bx = bx * scale + limits.Margin;
        by = by * scale + limits.Margin;
        return new RoomRectangle(Math.Clamp(X, bx, Math.Max(bx, Room.Width - bx)),
            Math.Clamp(Y, by, Math.Max(by, Room.Height - by)), width, height, rotation);
    }
}
