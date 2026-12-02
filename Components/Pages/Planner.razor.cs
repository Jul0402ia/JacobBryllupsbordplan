using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace JacobBryllupsbordplan.Components.Pages;

public partial class Planner
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private SeatingPlan plan = new([], []);
    private Dictionary<(int Table, int Seat), Guest> Seats = [];
    private ElementReference root;
    private IJSObjectReference? module;
    private DotNetObjectReference<Planner>? reference;
    private bool loaded, interactive, busy, loadFailed, saveFailed, showTables, noticeError;
    private bool ready => loaded && interactive;
    private int zoom = 100;
    private int? selectedGuest;
    private string guestName = "", query = "", editName = "", editCapacity = "8";
    private string? guestError, dialogError, notice;
    private Shape editShape;
    private int swapFirst, swapSecond;
    private Dialog? dialog;
    private List<WeddingTable> Tables => plan.Tables;
    private List<Guest> Guests => plan.Guests;
    private int Capacity => Tables.Sum(table => table.Capacity);
    private int Placed => Seats.Count;
    private int Unplaced => Guests.Count - Placed;
    private bool IsComplete => Guests.Count > 0 && Unplaced == 0;
    private IEnumerable<Guest> PlacedGuests => Guests.Where(guest => guest.TableId is not null).OrderBy(guest => guest.Name, StringComparer.Create(Danish, true));
    private string SaveStatus => loadFailed ? "Ikke indlæst" : !ready ? "Indlæser…" : busy ? "Gemmer…" : saveFailed ? "Ændring ikke gemt" : "Gemt automatisk";
    private string PlanStatus => Capacity < Guests.Count
        ? $"Mangler {Guests.Count - Capacity} stole · {Unplaced} ikke placeret"
        : IsComplete ? "Bordplanen er færdig" : Guests.Count == 0 ? "Ingen gæster tilføjet" : $"{Unplaced} gæster uden plads";

    protected override Task OnInitializedAsync() => Load();

    private async Task Load()
    {
        loadFailed = false;
        try
        {
            Apply(await Store.Load());
            loaded = true;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Bordplanen kunne ikke indlæses");
            loadFailed = true;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = await JS.InvokeAsync<IJSObjectReference>("import", "./planner.js");
            reference = DotNetObjectReference.Create(this);
            await module.InvokeVoidAsync("connect", root, reference);
            interactive = true;
            StateHasChanged();
        }
        if (module is not null) await module.InvokeVoidAsync("syncDialog", root);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (module is not null)
            {
                await module.InvokeVoidAsync("disconnect", root);
                await module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException) { }
        finally { reference?.Dispose(); }
    }

    private void Apply(SeatingPlan updated)
    {
        plan = updated;
        Seats = Guests.Where(guest => guest.TableId is not null && guest.Seat is not null)
            .ToDictionary(guest => (guest.TableId!.Value, guest.Seat!.Value));
        if (!Guests.Any(guest => guest.Id == selectedGuest)) selectedGuest = null;
    }

    private async Task<bool> Commit(Func<Task<SeatingPlan>> change, Action<string> error)
    {
        if (!ready || busy) return false;
        busy = true;
        notice = null;
        try
        {
            Apply(await change());
            saveFailed = false;
            return true;
        }
        catch (PlanException exception)
        {
            error(exception.Message);
            return false;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Ændringen kunne ikke gemmes");
            saveFailed = true;
            error("Ændringen kunne ikke gemmes. Kontrollér bordplanen, og prøv igen.");
            return false;
        }
        finally { busy = false; }
    }

    private IEnumerable<GuestGroup> GuestGroups()
    {
        var filtered = Guests.Where(guest => Danish.CompareInfo.IndexOf(guest.Name, query.Trim(), CompareOptions.IgnoreCase) >= 0)
            .OrderBy(guest => guest.Name, StringComparer.Create(Danish, true)).ToList();
        yield return new("Ikke placeret", false, filtered.Where(guest => guest.TableId is null).ToList());
        if (Guests.Any(guest => guest.TableId is not null))
            yield return new("Placeret", true, filtered.Where(guest => guest.TableId is not null).ToList());
    }

    private string TableName(int id) => Tables.FirstOrDefault(table => table.Id == id)?.Name ?? "";
    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string ShortName(string name) => name.Length <= 13 ? name : string.Concat(name.AsSpan(0, 12), "…");
    private static string GuestColor(int id) => $"color-{id % 4}";
    private static string ShapeClass(Shape shape) => shape.ToString().ToLowerInvariant();

    private async Task AddGuest()
    {
        guestError = null;
        if (await Commit(() => Store.SaveGuest(null, guestName), message => guestError = message))
            guestName = "";
    }

    private void NewTable()
    {
        if (!ready || busy) return;
        editName = "";
        editCapacity = "8";
        editShape = Shape.Round;
        Open(new("table", "Tilføj et bord", "Opret bord"));
    }

    private void EditTable(WeddingTable table)
    {
        if (!ready || busy) return;
        editName = table.Name;
        editCapacity = table.Capacity.ToString(Danish);
        editShape = table.Shape;
        Open(new("table", "Rediger bord", "Gem ændringer", table.Id));
    }

    private void EditGuest(Guest guest)
    {
        editName = guest.Name;
        Open(new("guest", "Rediger gæst", "Gem navn", guest.Id));
    }

    private void ConfirmGuestDelete(Guest guest) => Open(new("delete-guest", $"Slet {guest.Name}?", "Slet gæst", guest.Id,
        guest.TableId is null ? "Gæsten fjernes permanent fra gæstelisten." : "Gæsten fjernes permanent fra gæstelisten, og stolen bliver ledig.", true));

    private void ConfirmTableDelete(WeddingTable table)
    {
        var count = Guests.Count(guest => guest.TableId == table.Id);
        Open(new("delete-table", $"Slet {table.Name}?", "Slet bord", table.Id,
            count == 0 ? "Bordet og dets stole fjernes fra lokalet."
                : $"Bordet og dets stole fjernes. {count} gæster bliver markeret som ikke placeret og bliver på gæstelisten.", true));
    }

    private void ConfirmReset() => Open(new("reset", "Nulstil bordplanen?", "Slet hele bordplanen", Description:
        "Alle borde, gæster og placeringer slettes permanent.", Destructive: true));

    private void OpenSwap()
    {
        swapFirst = 0;
        swapSecond = 0;
        Open(new("swap", "Byt siddepladser", "Byt pladser"));
    }

    private void Open(Dialog next)
    {
        if (busy) return;
        dialog = next;
        dialogError = null;
    }

    private void CloseDialog()
    {
        if (!busy) dialog = null;
    }

    private void DialogKey(KeyboardEventArgs args)
    {
        if (args.Key == "Escape") CloseDialog();
    }

    private async Task SubmitDialog()
    {
        if (dialog is not Dialog current || busy) return;
        dialogError = null;
        Func<Task<SeatingPlan>> change;
        switch (current.Kind)
        {
            case "table":
                if (!int.TryParse(editCapacity, out var capacity))
                {
                    dialogError = "Indtast et helt tal mellem 1 og 20.";
                    return;
                }
                change = () => Store.SaveTable(current.Id, editName, editShape, capacity);
                break;
            case "guest": change = () => Store.SaveGuest(current.Id, editName); break;
            case "delete-table": change = () => Store.DeleteTable(current.Id!.Value); break;
            case "delete-guest": change = () => Store.DeleteGuest(current.Id!.Value); break;
            case "reset": change = Store.Reset; break;
            case "swap":
                if (swapFirst == 0 || swapSecond == 0 || swapFirst == swapSecond)
                {
                    dialogError = "Vælg to forskellige gæster.";
                    return;
                }
                change = () => Store.Swap(swapFirst, swapSecond);
                break;
            default: return;
        }

        if (await Commit(change, message => dialogError = message))
        {
            dialog = null;
            if (current.Kind == "reset")
            {
                zoom = 100;
                query = "";
                guestName = "";
                guestError = null;
                showTables = false;
            }
        }
    }

    private async Task RotateTable(int id)
    {
        dialogError = null;
        if (await Commit(() => Store.Rotate(id), message => dialogError = message)) dialog = null;
    }

    private void SelectGuest(int id)
    {
        if (ready && !busy)
            selectedGuest = selectedGuest == id ? null : id;
    }

    private async Task ClickSeat(int table, int seat, Guest? guest)
    {
        if (selectedGuest is int id && id != guest?.Id)
            await PlaceGuest(id, table, seat);
        else if (guest is not null)
            SelectGuest(guest.Id);
    }

    private Task SeatKey(KeyboardEventArgs args, int table, int seat, Guest? guest)
        => args.Key is "Enter" or " " ? ClickSeat(table, seat, guest) : Task.CompletedTask;

    private async Task TableKey(KeyboardEventArgs args, WeddingTable table)
    {
        if (args.Key is "Enter" or " ")
        {
            EditTable(table);
            return;
        }
        var (dx, dy) = args.Key switch
        {
            "ArrowLeft" => (-12, 0), "ArrowRight" => (12, 0),
            "ArrowUp" => (0, -12), "ArrowDown" => (0, 12), _ => (0, 0)
        };
        if ((dx, dy) != (0, 0))
            await Commit(() => Store.MoveTable(table.Id, table.X + dx, table.Y + dy), ErrorNotice);
    }

    private void ErrorNotice(string message)
    {
        notice = message;
        noticeError = true;
    }

    private async Task PlaceGuest(int guestId, int? tableId, int? seat)
    {
        if (await Commit(() => Store.Place(guestId, tableId, seat), ErrorNotice))
            selectedGuest = null;
    }

    private Task Unseat(int guestId) => PlaceGuest(guestId, null, null);

    [JSInvokable]
    public Task EndTableDrag(int id, double x, double y) => InvokeAsync(async () =>
    {
        var change = Commit(() => Store.MoveTable(id, x, y), ErrorNotice);
        StateHasChanged();
        await change;
        StateHasChanged();
    });

    [JSInvokable]
    public Task EndGuestDrag(int id, string target, int? table, int? seat) => InvokeAsync(async () =>
    {
        if (busy || !ready || dialog is not null) return;
        switch (target)
        {
            case "seat" when table is not null && seat is not null:
            case "unseat":
                var change = PlaceGuest(id, table, seat);
                StateHasChanged();
                await change;
                break;
            case "trash" when Guests.FirstOrDefault(guest => guest.Id == id) is Guest guest:
                ConfirmGuestDelete(guest);
                break;
            default:
                ErrorNotice("Slip gæsten på en ledig stol eller i området »Ikke placeret«.");
                break;
        }
        StateHasChanged();
    });

    private sealed record GuestGroup(string Label, bool Placed, List<Guest> Guests);
    private sealed record Dialog(string Kind, string Title, string Action, int? Id = null, string? Description = null, bool Destructive = false);
}
