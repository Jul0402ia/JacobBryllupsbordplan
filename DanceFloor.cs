namespace JacobBryllupsbordplan;

public sealed class DanceFloor
{
    public const int MinimumWidth = 80;
    public const int MinimumHeight = 60;

    public int Id { get; set; }
    public double X { get; set; } = 400;
    public double Y { get; set; } = 125;
    public double Width { get; set; } = 200;
    public double Rotation { get; set; }
    public double Height { get; set; } = 110;

    public RoomRectangle Geometry => new(X + Width / 2, Y + Height / 2, Width, Height, Rotation);

    public void SetGeometry(RoomRectangle position)
    {
        var fit = position.Fit(Room.DanceLimits);
        X = fit.X - fit.Width / 2;
        Y = fit.Y - fit.Height / 2;
        Width = fit.Width;
        Height = fit.Height;
        Rotation = fit.Rotation;
    }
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
