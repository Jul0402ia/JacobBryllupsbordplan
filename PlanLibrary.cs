using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JacobBryllupsbordplan;

public sealed record PlanEntry(Guid Id, string Name);

public sealed class PlanLibrary(string directory, ILogger<PlanLibrary> logger)
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<Guid, PlanStore> stores = [];
    private List<PlanEntry>? catalog;
    private string CatalogPath => Path.Combine(directory, "bordplaner.json");
    private string DatabasePath(Guid id) => Path.Combine(directory, id == Guid.Empty ? "bordplan.db" : $"bordplan-{id:N}.db");

    public async Task<PlanEntry[]> List() => await WithCatalog(entries => Task.FromResult(entries.ToArray()));

    public Task<PlanStore> Open(Guid id) => WithCatalog(entries =>
    {
        Find(entries, id);
        return Task.FromResult(GetStore(id));
    });

    public Task<PlanEntry> Create(string name, Guid? copyFrom = null) => WithCatalog(async entries =>
    {
        var entry = new PlanEntry(Guid.NewGuid(), CleanName(name));
        var path = DatabasePath(entry.Id);
        var store = GetStore(entry.Id);
        try
        {
            if (copyFrom is Guid source)
            {
                Find(entries, source);
                await GetStore(source).CopyDatabase(path);
            }
            await store.Load();
            await SaveCatalog([.. entries, entry]);
            return entry;
        }
        catch
        {
            stores.Remove(entry.Id);
            RemoveDatabase(path);
            throw;
        }
    });

    public Task Rename(Guid id, string name) => WithCatalog(async entries =>
    {
        var entry = Find(entries, id);
        await SaveCatalog(entries.Select(item => item == entry ? entry with { Name = CleanName(name) } : item).ToList());
        return true;
    });

    public Task Delete(Guid id) => WithCatalog(async entries =>
    {
        var entry = Find(entries, id);
        await GetStore(id).Retire(() => SaveCatalog(entries.Where(item => item != entry).ToList()));
        stores.Remove(id);
        RemoveDatabase(DatabasePath(id));
        return true;
    });

    private async Task<T> WithCatalog<T>(Func<List<PlanEntry>, Task<T>> action)
    {
        await gate.WaitAsync();
        try
        {
            if (catalog is null)
            {
                Directory.CreateDirectory(directory);
                if (File.Exists(CatalogPath))
                {
                    await using var file = File.OpenRead(CatalogPath);
                    catalog = await JsonSerializer.DeserializeAsync<List<PlanEntry>>(file)
                        ?? throw new InvalidDataException("Bordplansoversigten kunne ikke læses.");
                }
                else
                {
                    // The original plan keeps its database and is registered only on first use.
                    await SaveCatalog([new PlanEntry(Guid.Empty, "Bordplan")]);
                }
            }
            return await action(catalog!);
        }
        finally { gate.Release(); }
    }

    private async Task SaveCatalog(List<PlanEntry> entries)
    {
        var temporary = CatalogPath + ".tmp";
        await using (var file = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(file, entries);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, CatalogPath, overwrite: true);
        catalog = entries;
    }

    private PlanStore GetStore(Guid id)
    {
        if (!stores.TryGetValue(id, out var store))
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath(id),
                ForeignKeys = true,
                Pooling = false
            }.ToString();
            var options = new DbContextOptionsBuilder<PlanDb>().UseSqlite(connectionString).Options;
            stores.Add(id, store = new PlanStore(new DatabaseFactory(options)));
        }
        return store;
    }

    private void RemoveDatabase(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
            File.Delete(path + "-journal");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Databasen for en fjernet bordplan kunne ikke ryddes op");
        }
    }

    private static PlanEntry Find(List<PlanEntry> entries, Guid id)
        => entries.Find(entry => entry.Id == id) ?? throw new PlanException("Bordplanen findes ikke længere.");

    private static string CleanName(string name)
    {
        var clean = name.Trim();
        if (clean.Length is < 1 or > 100)
            throw new PlanException("Bordplanens navn skal være mellem 1 og 100 tegn.");
        return clean;
    }

    private sealed class DatabaseFactory(DbContextOptions<PlanDb> options) : IDbContextFactory<PlanDb>
    {
        public PlanDb CreateDbContext() => new(options);
    }
}
