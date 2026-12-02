using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace JacobBryllupsbordplan;

public enum GuestGender { Unspecified, Man, Woman }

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
    public double Rotation { get; set; }
    public string ChairPositions { get; set; } = "{}";
    [NotMapped]
    public Dictionary<int, ChairPosition> CustomChairs => customChairs ??= JsonSerializer.Deserialize<Dictionary<int, ChairPosition>>(ChairPositions) ?? [];
    private Dictionary<int, ChairPosition>? customChairs;

    public void SaveChairs() => ChairPositions = JsonSerializer.Serialize(CustomChairs);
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
    public GuestGender Gender { get; set; }
    public int? TableId { get; set; }
    public int? Seat { get; set; }
}

public sealed class PlanDb(DbContextOptions<PlanDb> options) : DbContext(options)
{
    public DbSet<WeddingTable> Tables => Set<WeddingTable>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<BuffetItem> BuffetItems => Set<BuffetItem>();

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
    private bool initialized;

    private async Task EnsureSchema(PlanDb db)
    {
        if (initialized) return;
        await db.Database.EnsureCreatedAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        // These columns are absent in databases created before the buffet and chair tools.
        if (!await HasColumn(db, "Tables", "ChairPositions"))
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "ChairPositions" TEXT NOT NULL DEFAULT '{{}}'""");
        if (!await HasColumn(db, "Guests", "Gender"))
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "Gender" INTEGER NOT NULL DEFAULT 0""");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "BuffetItems" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL, "Kind" INTEGER NOT NULL, "X" REAL NOT NULL, "Y" REAL NOT NULL)
            """);
        await transaction.CommitAsync();
        initialized = true;
    }

    private static Task<bool> HasColumn(PlanDb db, string table, string column)
        => db.Database.SqlQuery<int>($"SELECT 1 AS Value FROM pragma_table_info({table}) WHERE name = {column}").AnyAsync();

    public async Task<SeatingPlan> Load()
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await EnsureSchema(db);
            return await Read(db);
        }
        finally { gate.Release(); }
    }

    private static async Task<SeatingPlan> Read(PlanDb db) => new(
        await db.Tables.AsNoTracking().OrderBy(table => table.Id).ToListAsync(),
        await db.Guests.AsNoTracking().OrderBy(guest => guest.Id).ToListAsync());

    private Task<SeatingPlan> Change(Func<PlanDb, Task> edit) => Change(edit, Read);

    private async Task<T> Change<T>(Func<PlanDb, Task> edit, Func<PlanDb, Task<T>> read)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await EnsureSchema(db);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await edit(db);
            await db.SaveChangesAsync();
            var updated = await read(db);
            await transaction.CommitAsync();
            return updated;
        }
        finally { gate.Release(); }
    }

    public Task<SeatingPlan> SaveTable(int? id, Shape shape, int capacity) => Change(async db =>
    {
        if (!Enum.IsDefined(shape)) throw new PlanException("Vælg en bordform.");
        if (capacity is < 1 or > 20) throw new PlanException("Vælg mellem 1 og 20 siddepladser.");

        WeddingTable table;
        if (id is null)
        {
            var tables = await db.Tables.ToListAsync();
            if (tables.Count >= 20) throw new PlanException("Der kan højst være 20 borde i lokalet.");
            var position = Room.NewPosition(tables);
            table = new WeddingTable { X = position.X, Y = position.Y, NameKey = Guid.NewGuid().ToString("N") };
            db.Tables.Add(table);
        }
        else
        {
            table = await FindTable(db, id.Value);
            if (await db.Guests.AnyAsync(guest => guest.TableId == id && guest.Seat > capacity))
                throw new PlanException($"Flyt gæsterne fra de optagede stole med numre over {capacity}, før du fjerner stolene.");
        }

        foreach (var seat in table.CustomChairs.Keys.Where(seat => seat > capacity).ToArray())
            table.CustomChairs.Remove(seat);
        table.SaveChairs();
        table.Shape = shape;
        table.Capacity = capacity;
        if (table.CustomChairs.Any(entry => !Room.ValidChair(table, entry.Key, entry.Value)))
            throw new PlanException("Flyt de tilpassede stole, eller nulstil stolene, før du ændrer bordform eller stoleantal.");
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

    public Task<SeatingPlan> Rotate(int id, double angle) => Change(async db =>
    {
        if (!double.IsFinite(angle)) throw new PlanException("Vælg en gyldig vinkel.");
        var table = await FindTable(db, id);
        table.Rotation = ((angle % 360) + 360) % 360;
        Room.Clamp(table);
    });

    public Task<SeatingPlan> MoveChair(int id, int seat, double x, double y) => Change(async db =>
    {
        var table = await FindTable(db, id);
        var position = new ChairPosition(x, y);
        if (seat < 1 || seat > table.Capacity || !Room.ValidChair(table, seat, position))
            throw new PlanException("Sæt stolen tæt på bordet med plads til de andre stole.");
        table.CustomChairs[seat] = position;
        var bounds = Room.Bounds(table);
        if (table.X < bounds.X || table.X > Room.Width - bounds.X ||
            table.Y < bounds.Y || table.Y > Room.Height - bounds.Y)
            throw new PlanException("Stolen skal holdes inden for lokalet.");
        table.SaveChairs();
    });

    public Task<SeatingPlan> ResetChairs(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        table.CustomChairs.Clear();
        table.SaveChairs();
        Room.Clamp(table);
    });

    public Task<SeatingPlan> CopyTable(int id, double x, double y) => Change(async db =>
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new PlanException("Vælg en position i lokalet.");
        if (await db.Tables.CountAsync() >= 20) throw new PlanException("Der kan højst være 20 borde i lokalet.");
        var source = await FindTable(db, id);
        var copy = new WeddingTable
        {
            NameKey = Guid.NewGuid().ToString("N"), Shape = source.Shape, Capacity = source.Capacity,
            Rotation = source.Rotation, ChairPositions = source.ChairPositions, X = x, Y = y
        };
        Room.Clamp(copy);
        db.Tables.Add(copy);
    });

    public Task<SeatingPlan> DeleteTable(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        foreach (var guest in await db.Guests.Where(guest => guest.TableId == id).ToListAsync())
            SetSeat(guest, null, null);
        await db.SaveChangesAsync();
        db.Tables.Remove(table);
    });

    public Task<SeatingPlan> SaveGuest(int? id, string name, GuestGender gender) => Change(async db =>
    {
        var clean = CleanName(name, 100, "Gæstenavnet");
        var key = clean.ToUpperInvariant();
        if (await db.Guests.AnyAsync(guest => guest.Id != id && guest.NameKey == key))
            throw new PlanException("Der findes allerede en gæst med det navn.");
        var guest = id is int guestId ? await FindGuest(db, guestId) : new Guest();
        if (!Enum.IsDefined(gender)) throw new PlanException("Vælg mand eller kvinde.");
        guest.Gender = gender;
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

    public async Task<List<BuffetItem>> LoadBuffet()
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await EnsureSchema(db);
            return await ReadBuffet(db);
        }
        finally { gate.Release(); }
    }

    private static Task<List<BuffetItem>> ReadBuffet(PlanDb db)
        => db.BuffetItems.AsNoTracking().OrderBy(item => item.Id).ToListAsync();

    public Task<List<BuffetItem>> SaveBuffetItem(int? id, string name, FoodKind kind) => Change(async db =>
    {
        if (!Enum.IsDefined(kind)) throw new PlanException("Vælg en type.");
        var clean = CleanName(name, 50, "Navnet");
        BuffetItem item;
        if (id is int itemId)
            item = await FindBuffetItem(db, itemId);
        else
        {
            var items = await ReadBuffet(db);
            var position = BuffetItem.NewPosition(items);
            item = new BuffetItem { X = position.X, Y = position.Y };
            db.BuffetItems.Add(item);
        }
        item.Name = clean;
        item.Kind = kind;
    }, ReadBuffet);

    public Task<List<BuffetItem>> MoveBuffetItem(int id, double x, double y) => Change(async db =>
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new PlanException("Vælg en plads på buffeten.");
        var item = await FindBuffetItem(db, id);
        item.X = Math.Clamp(x, BuffetItem.HalfWidth, Room.Width - BuffetItem.HalfWidth);
        item.Y = Math.Clamp(y, BuffetItem.HalfHeight, BuffetItem.DisplayHeight - BuffetItem.HalfHeight);
    }, ReadBuffet);

    public Task<List<BuffetItem>> DeleteBuffetItem(int id) => Change(async db =>
        db.BuffetItems.Remove(await FindBuffetItem(db, id)), ReadBuffet);

    private static async Task<BuffetItem> FindBuffetItem(PlanDb db, int id)
        => await db.BuffetItems.FindAsync(id) ?? throw new PlanException("Retten findes ikke længere.");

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
