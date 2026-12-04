using System.Text;
using System.Text.RegularExpressions;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JacobBryllupsbordplan;

public enum WeddingRole { None, Bride, Groom }

public enum GuestGender { Unspecified, Man, Woman }

public enum Shape { Round, Square, Rectangle, Oval }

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
    public bool IsServiceTable => Capacity == 0;
    public bool IsBar { get; set; }
    public double StartWidth { get; set; }
    public double StartHeight { get; set; }
    public string ChairPositions { get; set; } = "{}";
    public double TableWidth { get; set; }
    public double TableHeight { get; set; }

    public static string Label(Shape shape) => shape switch
    {
        Shape.Round => "Rundt",
        Shape.Square => "Firkantet",
        Shape.Oval => "Ovalt",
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
    public bool IsBartender { get; set; }
    public int? BarId { get; set; }
    [NotMapped]
    public bool HasPlacement => TableId is not null || BarId is not null;
    public int? Seat { get; set; }
    public List<string> Needs { get; set; } = [];
}

public sealed class SpecialNeed
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
}

public sealed class GuestConflict
{
    public int FirstId { get; set; }
    public int SecondId { get; set; }
    public Guest First { get; set; } = null!;
    public Guest Second { get; set; } = null!;
}

public sealed class PlanDb(DbContextOptions<PlanDb> options) : DbContext(options)
{
    public DbSet<WeddingTable> Tables => Set<WeddingTable>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<GuestConflict> GuestConflicts => Set<GuestConflict>();
    public DbSet<SpecialNeed> SpecialNeeds => Set<SpecialNeed>();
    public DbSet<DanceFloor> DanceFloors => Set<DanceFloor>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var conflicts = builder.Entity<GuestConflict>();
        conflicts.HasKey(conflict => new { conflict.FirstId, conflict.SecondId });
        conflicts.HasOne(conflict => conflict.First).WithMany().HasForeignKey(conflict => conflict.FirstId).OnDelete(DeleteBehavior.Cascade);
        conflicts.HasOne(conflict => conflict.Second).WithMany().HasForeignKey(conflict => conflict.SecondId).OnDelete(DeleteBehavior.Cascade);
        conflicts.ToTable(table => table.HasCheckConstraint("CK_GuestConflict_Order", "FirstId < SecondId"));
        builder.Entity<WeddingTable>().HasIndex(table => table.NameKey).IsUnique();
        builder.Entity<Guest>().HasIndex(guest => new { guest.TableId, guest.Seat }).IsUnique();
        builder.Entity<Guest>().HasOne<WeddingTable>().WithMany()
            .HasForeignKey(guest => guest.TableId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Guest>().HasIndex(guest => guest.BarId).IsUnique();
        builder.Entity<Guest>().HasOne<WeddingTable>().WithMany()
            .HasForeignKey(guest => guest.BarId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WeddingTable>().ToTable(table => table.HasCheckConstraint(
            "CK_Table_Capacity", "(Capacity BETWEEN 1 AND 20) OR (Capacity = 0 AND Shape = 2)"));
        builder.Entity<Guest>().ToTable(table => table.HasCheckConstraint(
            "CK_Guest_Seat", "(TableId IS NULL AND Seat IS NULL) OR (TableId IS NOT NULL AND Seat IS NOT NULL AND Seat BETWEEN 1 AND 20)"));
    }
}

public sealed record SeatingPlan(List<WeddingTable> Tables, List<Guest> Guests, DanceFloor DanceFloor, List<SpecialNeed> SpecialNeeds, List<GuestConflict> GuestConflicts);

public sealed record PlacementResult(SeatingPlan Plan, int[] ConflictingGuestIds, bool CreatedTable, bool CanCreateTable, bool RejectedOccupiedSeat);

public sealed record SwapResult(SeatingPlan Plan, int[] FirstConflicts, int[] SecondConflicts);

public sealed class PlanException(string message) : Exception(message);

public sealed class PlanStore(IDbContextFactory<PlanDb> factory)
{
    private const int MaximumTables = 20;
    private readonly SemaphoreSlim gate = new(1);
    private bool initialized, retired;

    internal async Task CopyDatabase(string destinationPath)
    {
        await gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await EnsureSchema(db);
            await db.Database.OpenConnectionAsync();
            await using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = destinationPath,
                Pooling = false
            }.ToString());
            await destination.OpenAsync();
            ((SqliteConnection)db.Database.GetDbConnection()).BackupDatabase(destination);
        }
        finally { gate.Release(); }
    }

    internal async Task Retire(Func<Task> removeFromCatalog)
    {
        await gate.WaitAsync();
        try
        {
            await removeFromCatalog();
            retired = true;
        }
        finally { gate.Release(); }
    }

    private async Task EnsureSchema(PlanDb db)
    {
        if (retired) throw new PlanException("Bordplanen er blevet slettet. Vælg en anden bordplan.");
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
            if (!await HasColumn(db, "Tables", "TableWidth"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "TableWidth" REAL NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Tables", "TableHeight"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "TableHeight" REAL NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Tables", "IsBar"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "IsBar" INTEGER NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Tables", "StartWidth"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "StartWidth" REAL NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Tables", "StartHeight"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Tables" ADD COLUMN "StartHeight" REAL NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Guests", "IsBartender"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "IsBartender" INTEGER NOT NULL DEFAULT 0""");
            if (!await HasColumn(db, "Guests", "BarId"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "BarId" INTEGER REFERENCES "Tables" ("Id") ON DELETE RESTRICT""");
            await db.Database.ExecuteSqlRawAsync("""CREATE UNIQUE INDEX IF NOT EXISTS "IX_Guests_BarId" ON "Guests" ("BarId")""");
            if (!await HasColumn(db, "Guests", "Needs"))
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "Guests" ADD COLUMN "Needs" TEXT NOT NULL DEFAULT '[]'""");
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "SpecialNeeds" ("Id" TEXT NOT NULL PRIMARY KEY, "Label" TEXT NOT NULL)
                """);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "GuestConflicts" (
                    "FirstId" INTEGER NOT NULL REFERENCES "Guests" ("Id") ON DELETE CASCADE,
                    "SecondId" INTEGER NOT NULL REFERENCES "Guests" ("Id") ON DELETE CASCADE,
                    PRIMARY KEY ("FirstId", "SecondId"),
                    CONSTRAINT "CK_GuestConflict_Order" CHECK ("FirstId" < "SecondId"))
                """);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE INDEX IF NOT EXISTS "IX_GuestConflicts_SecondId" ON "GuestConflicts" ("SecondId")
                """);
            await db.Database.ExecuteSqlRawAsync("""DROP INDEX IF EXISTS "IX_Guests_NameKey" """);
            if (await db.Database.SqlQueryRaw<int>("SELECT 1 AS Value FROM pragma_foreign_key_check").AnyAsync())
                throw new InvalidOperationException("Bordplanens gemte referencer er ugyldige.");
            await UpdateStandardTableSizes(db);
            await transaction.CommitAsync();
            initialized = true;
        }
        finally
        {
            try { await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON"); }
            finally { await db.Database.CloseConnectionAsync(); }
        }
    }

    private static async Task UpdateStandardTableSizes(PlanDb db)
    {
        const double previousScale = .62;
        var tables = await db.Tables.Where(table => table.Capacity > 0 && table.TableWidth == 0 && table.TableHeight == 0)
            .ToListAsync();
        foreach (var table in tables)
        {
            var (halfWidth, halfHeight) = Room.Size(table.Shape);
            if ((table.StartWidth == 0 && table.StartHeight == 0) ||
                (Math.Abs(table.StartWidth - 2 * halfWidth * previousScale) < .001 &&
                 Math.Abs(table.StartHeight - 2 * halfHeight * previousScale) < .001))
            {
                var size = Room.TableRectangle(table);
                (table.StartWidth, table.StartHeight) = (size.Width, size.Height);
            }
            Room.Clamp(table);
        }
        await db.SaveChangesAsync();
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
        await db.DanceFloors.AsNoTracking().SingleOrDefaultAsync() ?? new DanceFloor(),
        await db.SpecialNeeds.AsNoTracking().ToListAsync(),
        await db.GuestConflicts.AsNoTracking().ToListAsync());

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

    public Task<SeatingPlan> SaveTable(int? id, string name, Shape shape, int capacity) => Change(async db =>
    {
        var clean = OptionalTableName(name);
        WeddingTable table;
        if (id is null)
        {
            table = await AddTable(db);
        }
        else
        {
            table = await FindTable(db, id.Value);
            if (table.IsServiceTable)
            {
                table.Name = clean;
                return;
            }
            if (await db.Guests.AnyAsync(guest => guest.TableId == id && guest.Seat > capacity))
                throw new PlanException($"Flyt gæsterne fra de optagede stole med numre over {capacity}, før du fjerner stolene.");
        }

        if (!Enum.IsDefined(shape)) throw new PlanException("Vælg en bordform.");
        if (capacity is < 1 or > 20) throw new PlanException("Vælg mellem 1 og 20 siddepladser.");
        table.Name = clean;
        ConfigureDiningTable(table, shape, capacity, id is null);
    });

    private static void ConfigureDiningTable(WeddingTable table, Shape shape, int capacity, bool isNew)
    {
        if (table.Shape != shape || table.Capacity != capacity) table.UseCurrentChairLayout = true;
        table.Shape = shape;
        table.Capacity = capacity;
        Room.Clamp(table);
        if (isNew)
        {
            var size = Room.TableRectangle(table);
            (table.StartWidth, table.StartHeight) = (size.Width, size.Height);
        }
    }

    public Task<SeatingPlan> AddServiceTable(string name, bool isBar) => Change(async db =>
    {
        var table = await AddTable(db);
        table.Name = OptionalTableName(name);
        table.Shape = Shape.Rectangle;
        table.IsBar = isBar;
        if (isBar)
            (table.BuffetWidth, table.BuffetHeight) = Room.BarSize;
        (table.StartWidth, table.StartHeight) = (table.BuffetWidth, table.BuffetHeight);
        Room.Clamp(table);
    });

    private static string OptionalTableName(string name) =>
        string.IsNullOrWhiteSpace(name) ? "" : CleanName(name, 50, "Bordnavnet");

    private static async Task<WeddingTable> AddTable(PlanDb db)
    {
        var tables = await db.Tables.ToListAsync();
        if (tables.Count >= MaximumTables) throw new PlanException("Der kan højst være 20 borde i lokalet.");
        var position = Room.NewPosition(tables);
        var table = new WeddingTable
        {
            X = position.X, Y = position.Y, NameKey = Guid.NewGuid().ToString("N"), UseCurrentChairLayout = true
        };
        db.Tables.Add(table);
        return table;
    }

    public Task<SeatingPlan> SaveRegion(int? tableId, RoomRectangle position) => Change(async db =>
    {
        if (tableId is int id)
        {
            var table = await FindTable(db, id);
            ApplyTableGeometry(table, position);
            return;
        }

        var floor = await db.DanceFloors.SingleOrDefaultAsync();
        if (floor is null)
        {
            floor = new DanceFloor();
            db.DanceFloors.Add(floor);
        }
        var fit = position.Fit(Room.DanceLimits);
        floor.X = fit.X - fit.Width / 2;
        floor.Y = fit.Y - fit.Height / 2;
        floor.Width = fit.Width;
        floor.Height = fit.Height;
        floor.Rotation = fit.Rotation;
    });

    public Task<SeatingPlan> ResetTableSize(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        var (width, height) = Room.StartingSize(table);
        ApplyTableGeometry(table, Room.TableRectangle(table) with { Width = width, Height = height });
    });

    private static void ApplyTableGeometry(WeddingTable table, RoomRectangle position)
    {
        var rectangle = position.Fit(Room.TableLimits(table));
        table.X = rectangle.X;
        table.Y = rectangle.Y;
        table.Rotation = rectangle.Rotation;
        if (table.IsServiceTable)
            (table.BuffetWidth, table.BuffetHeight) = (rectangle.Width, rectangle.Height);
        else
            (table.TableWidth, table.TableHeight) = (rectangle.Width, rectangle.Height);
    }

    public Task<SeatingPlan> CopyTable(int id, double x, double y) => Change(async db =>
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new PlanException("Vælg en position i lokalet.");
        if (await db.Tables.CountAsync() >= MaximumTables) throw new PlanException("Der kan højst være 20 borde i lokalet.");
        var source = await FindTable(db, id);
        var copy = new WeddingTable
        {
            Name = source.Name, IsBar = source.IsBar, NameKey = Guid.NewGuid().ToString("N"),
            Shape = source.Shape, Capacity = source.Capacity, UseCurrentChairLayout = source.UseCurrentChairLayout,
            Rotation = source.Rotation, TableWidth = source.TableWidth, TableHeight = source.TableHeight, BuffetWidth = source.BuffetWidth, BuffetHeight = source.BuffetHeight, X = x, Y = y
        };
        Room.Clamp(copy);
        var size = Room.TableRectangle(copy);
        (copy.StartWidth, copy.StartHeight) = (size.Width, size.Height);
        db.Tables.Add(copy);
    });

    public Task<SeatingPlan> DeleteTable(int id) => Change(async db =>
    {
        var table = await FindTable(db, id);
        foreach (var guest in await db.Guests.Where(guest => guest.TableId == id || guest.BarId == id).ToListAsync())
            SetSeat(guest, null, null);
        await db.SaveChangesAsync();
        db.Tables.Remove(table);
    });

    public Task<SeatingPlan> SaveGuest(int? id, string name, GuestGender gender, WeddingRole role = WeddingRole.None, bool isBartender = false, IEnumerable<string>? needs = null, IEnumerable<int>? conflicts = null) => Change(async db =>
    {
        var clean = CleanName(name, 100, "Gæstenavnet");
        var key = clean.ToUpperInvariant();
        var guest = id is int guestId ? await FindGuest(db, guestId) : new Guest();
        if (!Enum.IsDefined(gender) || (id is null && gender == GuestGender.Unspecified))
            throw new PlanException("Vælg mand eller kvinde.");
        if (!Enum.IsDefined(role)) throw new PlanException("Vælg en gyldig bryllupsrolle.");
        guest.Gender = gender;
        guest.Role = role;
        guest.IsBartender = isBartender;
        if (!isBartender) guest.BarId = null;
        guest.Name = clean;
        guest.NameKey = key;
        if (needs is not null)
        {
            var catalog = await db.SpecialNeeds.ToDictionaryAsync(need => need.Id);
            var labels = new List<string>();
            foreach (var value in needs)
            {
                var label = CleanName(value, 100, "Det særlige behov");
                var needKey = label.ToUpperInvariant();
                if (!catalog.TryGetValue(needKey, out var need))
                {
                    need = new SpecialNeed { Id = needKey, Label = label };
                    catalog.Add(needKey, need);
                    db.SpecialNeeds.Add(need);
                }
                if (!labels.Contains(need.Label)) labels.Add(need.Label);
            }
            guest.Needs = labels;
        }
        if (id is null) db.Guests.Add(guest);
        if (conflicts is not null) await UpdateConflicts(db, guest, id, conflicts);
    });

    private static IQueryable<GuestConflict> ConflictsFor(PlanDb db, int guestId) =>
        db.GuestConflicts.Where(conflict => conflict.FirstId == guestId || conflict.SecondId == guestId);

    private static async Task UpdateConflicts(PlanDb db, Guest guest, int? id, IEnumerable<int> conflicts)
    {
        var requested = conflicts.ToHashSet();
        if (id is int guestId && requested.Contains(guestId))
            throw new PlanException("En gæst kan ikke have en konflikt med sig selv.");

        var existing = id is int savedId ? await ConflictsFor(db, savedId).ToListAsync() : [];
        foreach (var conflict in existing)
        {
            var otherId = conflict.FirstId == id ? conflict.SecondId : conflict.FirstId;
            if (!requested.Remove(otherId)) db.GuestConflicts.Remove(conflict);
        }

        foreach (var otherId in requested)
        {
            var other = await FindGuest(db, otherId);
            if (guest.TableId is int tableId && other.TableId == tableId)
                throw new PlanException($"Flyt {guest.Name} eller {other.Name} til et andet bord, før du registrerer konflikten.");
            // A new guest receives a larger ID than the existing guest in SQLite.
            db.GuestConflicts.Add(id is null || otherId < id
                ? new GuestConflict { First = other, Second = guest }
                : new GuestConflict { First = guest, Second = other });
        }
    }

    private static IQueryable<Guest> ConflictingGuests(PlanDb db, int guestId) => ConflictsFor(db, guestId)
        .Select(conflict => conflict.FirstId == guestId ? conflict.Second : conflict.First);

    private static IEnumerable<(int TableId, int Seat)> AvailableSeats(IEnumerable<WeddingTable> tables,
        WeddingTable requested, HashSet<int> blockedTables, HashSet<(int TableId, int Seat)> occupied)
        => tables.Where(table => table.Capacity > 0 && !blockedTables.Contains(table.Id))
            .OrderBy(table => Math.Pow(table.X - requested.X, 2) + Math.Pow(table.Y - requested.Y, 2))
            .ThenBy(table => table.Id)
            .SelectMany(table => Enumerable.Range(1, table.Capacity).Select(number => (TableId: table.Id, Seat: number)))
            .Where(candidate => !occupied.Contains(candidate));

    public Task<SeatingPlan> DeleteGuest(int id) => Change(async db => db.Guests.Remove(await FindGuest(db, id)));

    public Task<SeatingPlan> Unseat(int guestId) => Change(async db => SetSeat(await FindGuest(db, guestId), null, null));

    public async Task<PlacementResult> Place(int guestId, int tableId, int seat, bool approveNewTable = false)
    {
        int[] conflicts = [];
        var createdTable = false;
        var canCreateTable = false;
        var rejectedOccupiedSeat = false;
        var updated = await Change(async db =>
        {
            var guest = await FindGuest(db, guestId);
            var requested = await FindTable(db, tableId);
            var validSeat = seat >= 1 && seat <= requested.Capacity;
            if (!validSeat && !approveNewTable) throw new PlanException("Vælg en ledig stol i lokalet.");

            var occupants = await db.Guests.Where(other => other.Id != guestId && other.TableId != null)
                .Select(other => new { other.Id, TableId = other.TableId!.Value, Seat = other.Seat!.Value })
                .ToListAsync();
            var occupied = occupants.Select(other => (other.TableId, other.Seat)).ToHashSet();
            var requestedSeatAvailable = validSeat && !occupied.Contains((tableId, seat));
            var conflictingIds = await ConflictingGuests(db, guestId).Select(other => other.Id).ToListAsync();
            var conflictingOccupants = occupants.Where(other => conflictingIds.Contains(other.Id)).ToList();
            conflicts = conflictingOccupants.Where(other => other.TableId == tableId).Select(other => other.Id).Order().ToArray();
            if (conflicts.Length == 0 && requestedSeatAvailable)
            {
                SetSeat(guest, tableId, seat);
                return;
            }

            var blockedTables = conflictingOccupants.Select(other => other.TableId).ToHashSet();
            var tables = await db.Tables.ToListAsync();
            var alternatives = AvailableSeats(tables, requested, blockedTables, occupied);
            var alternative = alternatives
                .OrderBy(candidate => candidate.TableId == guest.TableId)
                .ThenBy(candidate => candidate.TableId == guest.TableId && candidate.Seat != guest.Seat)
                .FirstOrDefault();
            if (alternative.TableId != 0)
            {
                if (conflicts.Length == 0 && !approveNewTable)
                {
                    rejectedOccupiedSeat = true;
                    return;
                }
                SetSeat(guest, alternative.TableId, alternative.Seat);
                return;
            }

            canCreateTable = tables.Count < MaximumTables;
            if (approveNewTable && canCreateTable)
            {
                var table = await AddTable(db);
                ConfigureDiningTable(table, Shape.Rectangle, 6, isNew: true);
                await db.SaveChangesAsync();
                SetSeat(guest, table.Id, 1);
                createdTable = true;
                return;
            }

            SetSeat(guest, null, null);
        });
        return new PlacementResult(updated, conflicts, createdTable, canCreateTable, rejectedOccupiedSeat);
    }

    public Task<SeatingPlan> PlaceBartender(int guestId, int barId) => Change(async db =>
    {
        var guest = await FindGuest(db, guestId);
        var bar = await FindTable(db, barId);
        if (!bar.IsBar) throw new PlanException("Vælg en bar.");
        if (!guest.IsBartender) throw new PlanException("Markér gæsten som bartender, før du placerer vedkommende bag baren.");
        if (await db.Guests.AnyAsync(other => other.Id != guestId && other.BarId == barId))
            throw new PlanException("Der står allerede en bartender bag denne bar.");
        SetSeat(guest, null, null);
        guest.BarId = barId;
    });

    public async Task<SwapResult> Swap(int firstId, int secondId)
    {
        int[] firstConflicts = [], secondConflicts = [];
        var updated = await Change(async db =>
        {
            var first = await FindGuest(db, firstId);
            var second = await FindGuest(db, secondId);
            if (firstId == secondId || first.TableId is not int firstTableId || first.Seat is not int firstSeat ||
                second.TableId is not int secondTableId || second.Seat is not int secondSeat)
                throw new PlanException("Vælg to forskellige gæster, der begge sidder ved et bord.");

            var firstPlace = (TableId: firstTableId, Seat: firstSeat);
            var secondPlace = (TableId: secondTableId, Seat: secondSeat);
            var firstConflictingGuests = await ConflictingGuests(db, firstId)
                .Where(other => other.Id != secondId && other.TableId != null).ToListAsync();
            var secondConflictingGuests = await ConflictingGuests(db, secondId)
                .Where(other => other.Id != firstId && other.TableId != null).ToListAsync();
            firstConflicts = firstConflictingGuests.Where(other => other.TableId == secondTableId).Select(other => other.Id).ToArray();
            secondConflicts = secondConflictingGuests.Where(other => other.TableId == firstTableId).Select(other => other.Id).ToArray();

            var firstDestination = secondPlace;
            var secondDestination = firstPlace;
            if (firstConflicts.Length > 0 || secondConflicts.Length > 0)
            {
                var mutualConflict = await ConflictingGuests(db, firstId).AnyAsync(other => other.Id == secondId);
                var tables = await db.Tables.ToListAsync();
                var occupants = await db.Guests.Where(other => other.Id != firstId && other.Id != secondId && other.TableId != null)
                    .Select(other => new { TableId = other.TableId!.Value, Seat = other.Seat!.Value }).ToListAsync();
                var occupied = occupants.Select(other => (other.TableId, other.Seat)).ToHashSet();
                var choicesForFirst = AvailableSeats(tables, tables.Single(table => table.Id == secondTableId),
                    firstConflictingGuests.Select(other => other.TableId!.Value).ToHashSet(), occupied).ToList();
                var choicesForSecond = AvailableSeats(tables, tables.Single(table => table.Id == firstTableId),
                    secondConflictingGuests.Select(other => other.TableId!.Value).ToHashSet(), occupied).ToList();

                // Prefer the requested swap where possible while keeping seats for both guests.
                // Their original valid placements remain available as a fallback.
                var destinations = (from a in choicesForFirst
                                    from b in choicesForSecond
                                    where a != b && (!mutualConflict || a.TableId != b.TableId)
                                    let requested = (a == secondPlace ? 1 : 0) + (b == firstPlace ? 1 : 0)
                                    let moved = (a.TableId != firstTableId ? 1 : 0) + (b.TableId != secondTableId ? 1 : 0)
                                    let extraMoves = (a != firstPlace && a != secondPlace ? 1 : 0) +
                                        (b != secondPlace && b != firstPlace ? 1 : 0)
                                    orderby requested descending, moved descending, extraMoves
                                    select (First: a, Second: b)).First();
                (firstDestination, secondDestination) = destinations;
            }

            if (firstDestination == firstPlace && secondDestination == secondPlace) return;
            SetSeat(first, null, null);
            SetSeat(second, null, null);
            await db.SaveChangesAsync();
            SetSeat(first, firstDestination.TableId, firstDestination.Seat);
            SetSeat(second, secondDestination.TableId, secondDestination.Seat);
        });
        return new SwapResult(updated, firstConflicts, secondConflicts);
    }

    public Task<SeatingPlan> Reset() => Change(async db =>
    {
        await db.Guests.ExecuteDeleteAsync();
        await db.SpecialNeeds.ExecuteDeleteAsync();
        await db.Tables.ExecuteDeleteAsync();
        await db.DanceFloors.ExecuteDeleteAsync();
    });

    private static void SetSeat(Guest guest, int? table, int? seat)
        => (guest.TableId, guest.Seat, guest.BarId) = (table, seat, null);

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
