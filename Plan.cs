using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace JacobBryllupsbordplan;

public enum Shape { Round, Square, Rectangle }

public sealed class WeddingTable
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public Shape Shape { get; set; }
    public int Capacity { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int Rotation { get; set; }
    public static string Label(Shape shape) => shape switch
    {
        Shape.Round => "Rundt",
        Shape.Square => "Firkantet",
        _ => "Rektangulært"
    };
}

public sealed class Guest
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int? TableId { get; set; }
    public int? Seat { get; set; }
}

public sealed class PlanDb(DbContextOptions<PlanDb> options) : DbContext(options)
{
    public DbSet<WeddingTable> Tables => Set<WeddingTable>();
    public DbSet<Guest> Guests => Set<Guest>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<WeddingTable>().HasIndex(table => table.NameKey).IsUnique();
        builder.Entity<Guest>().HasIndex(guest => guest.NameKey).IsUnique();
        builder.Entity<Guest>().HasIndex(guest => new { guest.TableId, guest.Seat }).IsUnique();
        builder.Entity<Guest>().HasOne<WeddingTable>().WithMany()
            .HasForeignKey(guest => guest.TableId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WeddingTable>().ToTable(table => table.HasCheckConstraint(
            "CK_Table_Capacity", "Capacity BETWEEN 1 AND 20"));
        builder.Entity<Guest>().ToTable(table => table.HasCheckConstraint(
            "CK_Guest_Seat", "(TableId IS NULL AND Seat IS NULL) OR (TableId IS NOT NULL AND Seat IS NOT NULL AND Seat BETWEEN 1 AND 20)"));
    }
}

public sealed record SeatingPlan(List<WeddingTable> Tables, List<Guest> Guests);

public sealed class PlanException(string message) : Exception(message);

public sealed class PlanStore(IDbContextFactory<PlanDb> factory)
{
    private readonly SemaphoreSlim gate = new(1);

    public async Task<SeatingPlan> Load()
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await db.Database.EnsureCreatedAsync();
            return await Read(db);
        }
        finally { gate.Release(); }
    }

    private static async Task<SeatingPlan> Read(PlanDb db) => new(
        await db.Tables.AsNoTracking().OrderBy(table => table.Id).ToListAsync(),
        await db.Guests.AsNoTracking().OrderBy(guest => guest.Id).ToListAsync());

    private async Task<SeatingPlan> Change(Func<PlanDb, Task> edit)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await edit(db);
            await db.SaveChangesAsync();
            var updated = await Read(db);
            await transaction.CommitAsync();
            return updated;
        }
        finally { gate.Release(); }
    }

    public Task<SeatingPlan> SaveTable(int? id, string name, Shape shape, int capacity) => Change(async db =>
    {
        var clean = CleanName(name, 50, "Bordnavnet");
        var key = clean.ToUpperInvariant();
        if (!Enum.IsDefined(shape)) throw new PlanException("Vælg en bordform.");
        if (capacity is < 1 or > 20) throw new PlanException("Vælg mellem 1 og 20 siddepladser.");
        if (await db.Tables.AnyAsync(table => table.Id != id && table.NameKey == key))
            throw new PlanException("Der findes allerede et bord med det navn.");

        WeddingTable table;
        if (id is null)
        {
            var tables = await db.Tables.ToListAsync();
            if (tables.Count >= 20) throw new PlanException("Der kan højst være 20 borde i lokalet.");
            var position = Room.NewPosition(tables);
            table = new WeddingTable { X = position.X, Y = position.Y };
            db.Tables.Add(table);
        }
        else
        {
            table = await FindTable(db, id.Value);
            if (await db.Guests.AnyAsync(guest => guest.TableId == id && guest.Seat > capacity))
                throw new PlanException($"Flyt gæsterne fra de optagede stole med numre over {capacity}, før du fjerner stolene.");
        }

        table.Name = clean;
        table.NameKey = key;
        table.Shape = shape;
        table.Capacity = capacity;
        Room.Clamp(table);
    });

    public Task<SeatingPlan> MoveTable(int id, double x, double y) => Change(async db =>
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new PlanException("Vælg en position i lokalet.");
        var table = await FindTable(db, id);
        table.X = x;
        table.Y = y;
        Room.Clamp(table);
    });

    public Task<SeatingPlan> Rotate(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        table.Rotation = (table.Rotation + 90) % 360;
        Room.Clamp(table);
    });

    public Task<SeatingPlan> DeleteTable(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        foreach (var guest in await db.Guests.Where(guest => guest.TableId == id).ToListAsync())
            SetSeat(guest, null, null);
        await db.SaveChangesAsync();
        db.Tables.Remove(table);
    });

    public Task<SeatingPlan> SaveGuest(int? id, string name) => Change(async db =>
    {
        var clean = CleanName(name, 100, "Gæstenavnet");
        var key = clean.ToUpperInvariant();
        if (await db.Guests.AnyAsync(guest => guest.Id != id && guest.NameKey == key))
            throw new PlanException("Der findes allerede en gæst med det navn.");
        var guest = id is int guestId ? await FindGuest(db, guestId) : new Guest();
        guest.Name = clean;
        guest.NameKey = key;
        if (id is null) db.Guests.Add(guest);
    });

    public Task<SeatingPlan> DeleteGuest(int id) => Change(async db => db.Guests.Remove(await FindGuest(db, id)));

    public Task<SeatingPlan> Place(int guestId, int? tableId, int? seat) => Change(async db =>
    {
        var guest = await FindGuest(db, guestId);
        if (tableId is int id)
        {
            var table = await FindTable(db, id);
            if (seat is null || seat < 1 || seat > table.Capacity)
                throw new PlanException("Vælg en ledig stol i lokalet.");
            if (await db.Guests.AnyAsync(other => other.Id != guestId && other.TableId == id && other.Seat == seat))
                throw new PlanException("Stolen er optaget. Vælg en ledig stol.");
        }
        SetSeat(guest, tableId, tableId is null ? null : seat);
    });

    public Task<SeatingPlan> Swap(int firstId, int secondId) => Change(async db =>
    {
        var first = await FindGuest(db, firstId);
        var second = await FindGuest(db, secondId);
        if (firstId == secondId || first.TableId is null || second.TableId is null)
            throw new PlanException("Vælg to forskellige gæster, der begge sidder ved et bord.");
        var firstPlace = (first.TableId, first.Seat);
        var secondPlace = (second.TableId, second.Seat);
        SetSeat(first, null, null);
        SetSeat(second, null, null);
        await db.SaveChangesAsync();
        SetSeat(first, secondPlace.TableId, secondPlace.Seat);
        SetSeat(second, firstPlace.TableId, firstPlace.Seat);
    });

    public Task<SeatingPlan> Reset() => Change(async db =>
    {
        await db.Guests.ExecuteDeleteAsync();
        await db.Tables.ExecuteDeleteAsync();
    });

    private static void SetSeat(Guest guest, int? table, int? seat)
        => (guest.TableId, guest.Seat) = (table, seat);

    private static async Task<Guest> FindGuest(PlanDb db, int id)
        => await db.Guests.FindAsync(id) ?? throw new PlanException("Gæsten findes ikke længere.");

    private static async Task<WeddingTable> FindTable(PlanDb db, int id)
        => await db.Tables.FindAsync(id) ?? throw new PlanException("Bordet findes ikke længere.");

    private static string CleanName(string name, int maximum, string label)
    {
        var clean = Regex.Replace(name.Trim(), @"\s+", " ").Normalize(NormalizationForm.FormC);
        if (clean.Length < 1 || clean.Length > maximum)
            throw new PlanException($"{label} skal være mellem 1 og {maximum} tegn.");
        return clean;
    }
}
