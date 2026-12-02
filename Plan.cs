using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace JacobBryllupsbordplan;

public enum WeddingRole { None, Bride, Groom }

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
    public const double DefaultBuffetWidth = 112.84;
    public const double DefaultBuffetHeight = 59.52;
    public double BuffetWidth { get; set; } = DefaultBuffetWidth;
    public double BuffetHeight { get; set; } = DefaultBuffetHeight;
    public bool UseCurrentChairLayout { get; set; }
    [NotMapped]
    public bool IsBuffet => Capacity == 0;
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
    public WeddingRole Role { get; set; }
    public int? TableId { get; set; }
    public int? Seat { get; set; }
}

public sealed class PlanDb(DbContextOptions<PlanDb> options) : DbContext(options)
{
    public DbSet<WeddingTable> Tables => Set<WeddingTable>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<DanceFloor> DanceFloors => Set<DanceFloor>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<WeddingTable>().HasIndex(table => table.NameKey).IsUnique();
        builder.Entity<Guest>().HasIndex(guest => new { guest.TableId, guest.Seat }).IsUnique();
        builder.Entity<Guest>().HasOne<WeddingTable>().WithMany()
            .HasForeignKey(guest => guest.TableId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WeddingTable>().ToTable(table => table.HasCheckConstraint(
            "CK_Table_Capacity", "(Capacity BETWEEN 1 AND 20) OR (Capacity = 0 AND Shape = 2)"));
        builder.Entity<Guest>().ToTable(table => table.HasCheckConstraint(
            "CK_Guest_Seat", "(TableId IS NULL AND Seat IS NULL) OR (TableId IS NOT NULL AND Seat IS NOT NULL AND Seat BETWEEN 1 AND 20)"));
    }
}

public sealed record SeatingPlan(List<WeddingTable> Tables, List<Guest> Guests, DanceFloor DanceFloor);

public sealed class PlanException(string message) : Exception(message);

public sealed class PlanStore(IDbContextFactory<PlanDb> factory)
{
    private readonly SemaphoreSlim gate = new(1);
    private bool initialized;

    private async Task EnsureSchema(PlanDb db)
    {
        if (initialized) return;
        await db.Database.EnsureCreatedAsync();
        await db.Database.OpenConnectionAsync();
        try
        {
            // SQLite requires rebuilding a table to change a check constraint.
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");
            await using var transaction = await db.Database.BeginTransactionAsync();
            if (!await HasColumn(db, "Tables", "ChairPositions"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "ChairPositions" TEXT NOT NULL DEFAULT '{{}}'""");
            if (!await HasColumn(db, "Guests", "Gender"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "Gender" INTEGER NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Guests", "Role"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "Role" INTEGER NOT NULL DEFAULT 0""");
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "DanceFloors" (
                    "Id" INTEGER NOT NULL PRIMARY KEY, "X" REAL NOT NULL, "Y" REAL NOT NULL,
                    "Width" REAL NOT NULL, "Height" REAL NOT NULL)
                """);
            if (!await HasColumn(db, "Tables", "UseCurrentChairLayout"))
                await UpgradeTables(db);
            if (!await HasColumn(db, "DanceFloors", "Rotation"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "DanceFloors" ADD COLUMN "Rotation" REAL NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Tables", "BuffetWidth"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "BuffetWidth" REAL NOT NULL DEFAULT 112.84""");
            if (!await HasColumn(db, "Tables", "BuffetHeight"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "BuffetHeight" REAL NOT NULL DEFAULT 59.52""");
            await db.Database.ExecuteSqlRawAsync("""DROP INDEX IF EXISTS "IX_Guests_NameKey" """);
            if (await db.Database.SqlQueryRaw<int>("SELECT 1 AS Value FROM pragma_foreign_key_check").AnyAsync())
                throw new InvalidOperationException("Bordplanens gemte referencer er ugyldige.");
            await transaction.CommitAsync();
            initialized = true;
        }
        finally
        {
            try { await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON"); }
            finally { await db.Database.CloseConnectionAsync(); }
        }
    }

    private static async Task UpgradeTables(PlanDb db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE "Tables_New" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL, "NameKey" TEXT NOT NULL,
                "Shape" INTEGER NOT NULL, "Capacity" INTEGER NOT NULL,
                "X" REAL NOT NULL, "Y" REAL NOT NULL, "Rotation" REAL NOT NULL,
                "ChairPositions" TEXT NOT NULL, "UseCurrentChairLayout" INTEGER NOT NULL,
                CONSTRAINT "CK_Table_Capacity" CHECK ((Capacity BETWEEN 1 AND 20) OR (Capacity = 0 AND Shape = 2))
            );
            INSERT INTO "Tables_New" ("Id", "Name", "NameKey", "Shape", "Capacity", "X", "Y", "Rotation", "ChairPositions", "UseCurrentChairLayout")
                SELECT "Id", "Name", "NameKey", "Shape", "Capacity", "X", "Y", "Rotation", "ChairPositions", 0 FROM "Tables";
            INSERT INTO sqlite_sequence (name, seq)
                SELECT 'Tables_New', seq FROM sqlite_sequence WHERE name = 'Tables'
                    AND NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = 'Tables_New');
            UPDATE sqlite_sequence SET seq = MAX(seq, COALESCE((SELECT seq FROM sqlite_sequence WHERE name = 'Tables'), 0))
                WHERE name = 'Tables_New';
            DROP TABLE "Tables";
            ALTER TABLE "Tables_New" RENAME TO "Tables";
            CREATE UNIQUE INDEX "IX_Tables_NameKey" ON "Tables" ("NameKey");
            """);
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
        await db.Guests.AsNoTracking().OrderBy(guest => guest.Id).ToListAsync(),
        await db.DanceFloors.AsNoTracking().SingleOrDefaultAsync() ?? new DanceFloor());

    private async Task<SeatingPlan> Change(Func<PlanDb, Task> edit)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await EnsureSchema(db);
            await using var transaction = await db.Database.BeginTransactionAsync();
            await edit(db);
            await db.SaveChangesAsync();
            var updated = await Read(db);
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
            table = await AddTable(db);
        }
        else
        {
            table = await FindTable(db, id.Value);
            if (table.IsBuffet) throw new PlanException("Buffetborde har fast form og ingen stole.");
            if (await db.Guests.AnyAsync(guest => guest.TableId == id && guest.Seat > capacity))
                throw new PlanException($"Flyt gæsterne fra de optagede stole med numre over {capacity}, før du fjerner stolene.");
        }

        foreach (var seat in table.CustomChairs.Keys.Where(seat => seat > capacity).ToArray())
            table.CustomChairs.Remove(seat);
        table.SaveChairs();
        if (table.Shape != shape || table.Capacity != capacity) table.UseCurrentChairLayout = true;
        table.Shape = shape;
        table.Capacity = capacity;
        Room.Clamp(table);
    });

    public Task<SeatingPlan> AddBuffet() => Change(async db =>
    {
        var table = await AddTable(db);
        table.Name = "Buffet";
        table.Shape = Shape.Rectangle;
        Room.Clamp(table);
    });

    private static async Task<WeddingTable> AddTable(PlanDb db)
    {
        var tables = await db.Tables.ToListAsync();
        if (tables.Count >= 20) throw new PlanException("Der kan højst være 20 borde i lokalet.");
        var position = Room.NewPosition(tables);
        var table = new WeddingTable
        {
            X = position.X, Y = position.Y, NameKey = Guid.NewGuid().ToString("N"), UseCurrentChairLayout = true
        };
        db.Tables.Add(table);
        return table;
    }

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
        if (seat < 1 || seat > table.Capacity || !double.IsFinite(x) || !double.IsFinite(y))
            throw new PlanException("Vælg en gyldig placering til stolen.");
        var home = Room.StartingChair(table, seat);
        if (Math.Abs(x - home.X) < 0.01 && Math.Abs(y - home.Y) < 0.01)
        {
            table.CustomChairs.Remove(seat);
            Room.Clamp(table);
        }
        else
        {
            var position = Room.ToRoom(table, x, y);
            const double margin = Room.ChairRadius * Room.TableScale;
            var clamped = new ChairPosition(Math.Clamp(position.X, margin, Room.Width - margin),
                Math.Clamp(position.Y, margin, Room.Height - margin), FixedInRoom: true);
            // Nearby chairs travel with the table. Dropping farther away anchors the chair in the room.
            table.CustomChairs[seat] = Math.Sqrt(x * x + y * y) <= 165 && position.X == clamped.X && position.Y == clamped.Y
                ? new ChairPosition(x, y) : clamped;
        }
        table.SaveChairs();
    });

    public Task<SeatingPlan> ReturnChair(int id, int seat) => Change(async db =>
    {
        var table = await FindTable(db, id);
        if (seat < 1 || seat > table.Capacity) throw new PlanException("Stolen findes ikke længere.");
        table.CustomChairs.Remove(seat);
        table.SaveChairs();
        Room.Clamp(table);
    });

    public Task<SeatingPlan> SaveRegion(int? tableId, RoomRectangle position) => Change(async db =>
    {
        if (tableId is int id)
        {
            var table = await FindTable(db, id);
            if (!table.IsBuffet) throw new PlanException("Kun buffetborde kan ændre størrelse.");
            var rectangle = position.Fit(55, 30);
            table.X = rectangle.X;
            table.Y = rectangle.Y;
            table.Rotation = rectangle.Rotation;
            table.BuffetWidth = rectangle.Width;
            table.BuffetHeight = rectangle.Height;
            return;
        }

        var floor = await db.DanceFloors.SingleOrDefaultAsync();
        if (floor is null)
        {
            floor = new DanceFloor();
            db.DanceFloors.Add(floor);
        }
        var fit = position.Fit(DanceFloor.MinimumWidth, DanceFloor.MinimumHeight);
        floor.X = fit.X - fit.Width / 2;
        floor.Y = fit.Y - fit.Height / 2;
        floor.Width = fit.Width;
        floor.Height = fit.Height;
        floor.Rotation = fit.Rotation;
    });

    public Task<SeatingPlan> ResetChairs(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        table.CustomChairs.Clear();
        table.UseCurrentChairLayout = true;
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
            Name = source.IsBuffet ? "Buffet" : "", NameKey = Guid.NewGuid().ToString("N"),
            Shape = source.Shape, Capacity = source.Capacity, UseCurrentChairLayout = source.UseCurrentChairLayout,
            Rotation = source.Rotation, BuffetWidth = source.BuffetWidth, BuffetHeight = source.BuffetHeight, X = x, Y = y
        };
        foreach (var (seat, chair) in source.CustomChairs)
            if (!chair.FixedInRoom) copy.CustomChairs[seat] = chair;
        copy.SaveChairs();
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

    public Task<SeatingPlan> SaveGuest(int? id, string name, GuestGender gender, WeddingRole role = WeddingRole.None) => Change(async db =>
    {
        var clean = CleanName(name, 100, "Gæstenavnet");
        var key = clean.ToUpperInvariant();
        var guest = id is int guestId ? await FindGuest(db, guestId) : new Guest();
        if (!Enum.IsDefined(gender)) throw new PlanException("Vælg mand eller kvinde.");
        if (!Enum.IsDefined(role)) throw new PlanException("Vælg en gyldig bryllupsrolle.");
        guest.Gender = gender;
        guest.Role = role;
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
        await db.DanceFloors.ExecuteDeleteAsync();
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
