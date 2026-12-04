using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace JacobBryllupsbordplan.Components.Pages;

public partial class Planner
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static SeatingPlan EmptyPlan() => new([], [], [], [], []);
    private SeatingPlan plan = EmptyPlan();
    private PlanEntry[] planEntries = [];
    private PlanEntry? activePlan;
    private PlanStore Store = null!;
    private string ActivePlanId => activePlan?.Id.ToString() ?? "";
    private string editPlanName = "";
    private Dictionary<(int Table, int Seat), Guest> Seats = [];
    private ElementReference root;
    private IJSObjectReference? module;
    private DotNetObjectReference<Planner>? reference;
    private bool loaded, interactive, busy, loadFailed, saveFailed, showTables, noticeError;
    private bool ready => loaded && interactive;
    private int zoom = 100;
    private int? selectedGuest, activeTable, copyTable;
    private GuestGender newGender, editGender;
    private bool newBartender, editBartender;
    private List<int> editConflicts = [];

    private IEnumerable<Guest> ConflictingGuests(int guestId) => plan.GuestConflicts
        .Where(conflict => conflict.FirstId == guestId || conflict.SecondId == guestId)
        .Join(Guests, conflict => conflict.FirstId == guestId ? conflict.SecondId : conflict.FirstId,
            guest => guest.Id, (_, guest) => guest);

    private IEnumerable<(int Id, string Name)> ConflictChoices(int? excluded = null) => Guests
        .Where(guest => guest.Id != excluded)
        .OrderBy(guest => guest.Name, StringComparer.Create(Danish, true))
        .Select(guest => (guest.Id, GuestLabel(guest)));

    private List<string> editNeeds = [];
    private string editNeedDraft = "";
    private GuestFilter guestFilter;
    private bool editGuestUnseated;

    private static string NeedsLabel(Guest guest) => string.Join(", ", guest.Needs);
    private IEnumerable<string> TableNeeds(int id) => Guests
        .Where(guest => guest.TableId == id || guest.BarId == id)
        .SelectMany(guest => guest.Needs)
        .GroupBy(label => label)
        .OrderBy(group => group.Key, StringComparer.Create(Danish, true))
        .Select(group => $"{group.Key} ({group.Count()})");
    private WeddingRole editRole;
    private HashSet<string> duplicateNames = [];
    private bool showGuestNames = true;
    private List<DanceFloor> DanceFloors => plan.DanceFloors;
    private int? selectedDanceFloor;
    private DanceFloor? ActiveDanceFloor => DanceFloors.FirstOrDefault(floor => floor.Id == selectedDanceFloor);
    private bool CanReset => Tables.Count > 0 || Guests.Count > 0 || DanceFloors.Count > 0;
    private WeddingTable? ActiveTable => Tables.FirstOrDefault(table => table.Id == activeTable);
    private string guestName = "", query = "", editName = "", editCapacity = "8";
    private string? guestError, dialogError, notice;
    private Shape editShape;
    private int swapFirst, swapSecond;
    private Dialog? dialog;
    private List<WeddingTable> Tables => plan.Tables;
    private List<Guest> Guests => plan.Guests;
    private int Capacity => Tables.Sum(table => table.Capacity);
    private int BartendersPlaced => Guests.Count(guest => guest.BarId is not null);
    private int Placed => Seats.Count + BartendersPlaced;
    private int Unplaced => Guests.Count - Placed;
    private bool IsComplete => Guests.Count > 0 && Unplaced == 0;
    private IEnumerable<Guest> PlacedGuests => Guests.Where(guest => guest.TableId is not null).OrderBy(guest => guest.Name, StringComparer.Create(Danish, true));
    private string SaveStatus => loadFailed ? "Ikke indlæst" : !ready ? "Indlæser…" : busy ? "Gemmer…" : saveFailed ? "Ændring ikke gemt" : "Gemt automatisk";
    private string PlanStatus => Capacity < Guests.Count - BartendersPlaced
        ? $"Mangler {Guests.Count - BartendersPlaced - Capacity} stole · {Unplaced} ikke placeret"
        : IsComplete ? "Bordplanen er færdig" : Guests.Count == 0 ? "Ingen gæster tilføjet" : $"{Unplaced} gæster uden plads";

    protected override Task OnInitializedAsync() => Load();

    private async Task Load()
    {
        loadFailed = false;
        try
        {
            Apply(await LoadPlanView(activePlan?.Id));
            loaded = true;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Bordplanen kunne ikke indlæses");
            loadFailed = true;
        }
    }

    private async Task<SeatingPlan> LoadPlanView(Guid? preferred)
    {
        var entries = await Library.List();
        var next = entries.FirstOrDefault(entry => entry.Id == preferred) ?? entries.FirstOrDefault();
        var store = next is null ? null : await Library.Open(next.Id);
        var updated = store is null ? EmptyPlan() : await store.Load();

        if (next?.Id != activePlan?.Id)
        {
            ClearTable();
            selectedGuest = null;
            zoom = 100;
            query = guestName = "";
            guestFilter = GuestFilter.All;
            guestError = null;
            newGender = GuestGender.Unspecified;
            newBartender = false;
            showTables = false;
        }
        activePlan = next;
        planEntries = entries;
        Store = store!;
        return updated;
    }

    private Task SwitchPlan(string value) => Guid.TryParse(value, out var id)
        ? Commit(() => LoadPlanView(id), ErrorNotice)
        : Task.CompletedTask;

    private void OpenPlanDialog(string kind)
    {
        if (!ready || busy) return;
        editPlanName = kind switch
        {
            "rename-plan" => activePlan!.Name,
            "copy-plan" => activePlan!.Name.Length < 92 ? $"{activePlan.Name} (kopi)" : "",
            _ => ""
        };
        Open(kind switch
        {
            "rename-plan" => new(kind, "Omdøb bordplan", "Gem navn"),
            "copy-plan" => new(kind, "Kopiér bordplan", "Opret kopi"),
            "delete-plan" => new(kind, $"Slet {activePlan!.Name}?", "Slet bordplan",
                Description: "Bordplanen og alle dens gæster, borde og placeringer slettes permanent.", Destructive: true),
            _ => new(kind, "Ny bordplan", "Opret bordplan")
        });
    }

    private async Task<SeatingPlan> SavePlanDialog(string kind)
    {
        var id = activePlan?.Id;
        switch (kind)
        {
            case "new-plan":
            case "copy-plan":
                id = (await Library.Create(editPlanName, kind == "copy-plan" ? id : null)).Id;
                break;
            case "rename-plan":
                await Library.Rename(id!.Value, editPlanName);
                break;
            case "delete-plan":
                await Library.Delete(id!.Value);
                id = null;
                break;
        }
        return await LoadPlanView(id);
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
        duplicateNames = Guests.GroupBy(guest => guest.NameKey)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        Seats = Guests.Where(guest => guest.TableId is not null && guest.Seat is not null)
            .ToDictionary(guest => (guest.TableId!.Value, guest.Seat!.Value));
        if (!Guests.Any(guest => guest.Id == selectedGuest)) selectedGuest = null;
        if (ActiveTable is null)
        {
            activeTable = null;
            copyTable = null;
        }
        if (ActiveDanceFloor is null) selectedDanceFloor = null;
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
        if (guestFilter != GuestFilter.Placed)
            yield return new("Ikke placeret", false, filtered.Where(guest => !guest.HasPlacement).ToList());
        if (guestFilter == GuestFilter.Placed || (guestFilter == GuestFilter.All && Placed > 0))
            yield return new("Placeret", true, filtered.Where(guest => guest.HasPlacement).ToList());
    }

    private string TableName(int id)
    {
        var table = Tables.FirstOrDefault(table => table.Id == id);
        return !string.IsNullOrWhiteSpace(table?.Name) ? table.Name : table?.IsServiceTable == true ? (table.IsBar ? "Bar" : "Buffet") : $"Bord {id}";
    }
    private static string Ratio(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private string GuestLabel(Guest guest)
        => duplicateNames.Contains(guest.NameKey) ? $"{guest.Name} (gæst {guest.Id})" : guest.Name;

    private string GuestLabelOnPlan(Guest guest)
    {
        var name = new StringInfo(guest.Name);
        var shortName = name.LengthInTextElements > 22 ? $"{name.SubstringByTextElements(0, 21)}…" : guest.Name;
        return duplicateNames.Contains(guest.NameKey) ? $"{shortName} · {guest.Id}" : shortName;
    }

    private static (int Y, string Anchor) SeatLabelPosition(WeddingTable table, int seat, (double X, double Y) chair, string name)
    {
        var radians = table.Rotation * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var vertical = chair.X * sin + chair.Y * cos;
        var x = table.X + chair.X * cos - chair.Y * sin;
        var y = table.Y + vertical;
        var distance = 24 + (seat % 2) * 17;
        var above = (vertical < 0 && y > (distance + 19) * Room.ChairScale) ||
            y > Room.Height - (distance + 11) * Room.ChairScale;
        var halfLabelWidth = new StringInfo(name).LengthInTextElements * 5.3 * Room.ChairScale + 5;
        var anchor = x < halfLabelWidth ? "start" : x > Room.Width - halfLabelWidth ? "end" : "middle";
        return (above ? -distance : distance, anchor);
    }

    private static string GuestColor(GuestGender gender, WeddingRole role = WeddingRole.None) => (role, gender) switch
    {
        (WeddingRole.Groom, _) => "color-groom",
        (WeddingRole.Bride, _) => "color-bride",
        (_, GuestGender.Man) => "color-2",
        (_, GuestGender.Woman) => "color-woman",
        _ => "color-0"
    };
    private static string ShapeClass(Shape shape) => shape.ToString().ToLowerInvariant();

    private async Task AddGuest()
    {
        guestError = null;
        if (await Commit(() => Store.SaveGuest(null, guestName, newGender, isBartender: newBartender), message => guestError = message))
        {
            guestName = "";
            newGender = GuestGender.Unspecified;
            newBartender = false;
        }
    }

    private void NewTable()
    {
        if (!ready || busy) return;
        editName = "";
        editCapacity = "8";
        editShape = Shape.Round;
        Open(new("table", "Tilføj et bord", "Opret bord"));
    }

    private void ChooseShape(Shape shape)
    {
        if (dialog?.Id is null && shape != editShape)
            editCapacity = shape == Shape.Square ? "4" : "8";
        editShape = shape;
    }

    private async Task AddServiceTable(bool isBar)
    {
        dialogError = null;
        if (await Commit(() => Store.AddServiceTable(editName, isBar), message => dialogError = message)) dialog = null;
    }

    private Task ResetTableSize(int id) => Commit(() => Store.ResetTableSize(id), ErrorNotice);

    private void EditTable(WeddingTable table)
    {
        if (!ready || busy) return;
        editCapacity = table.Capacity.ToString(Danish);
        editName = table.Name;
        editShape = table.Shape;
        Open(new("table", "Rediger bord", "Gem ændringer", table.Id));
    }

    private void EditGuest(Guest guest)
    {
        editName = guest.Name;
        editGender = guest.Gender;
        editRole = guest.Role;
        editBartender = guest.IsBartender;
        editNeeds = [.. guest.Needs];
        editConflicts = ConflictingGuests(guest.Id).Select(other => other.Id).ToList();
        editNeedDraft = "";
        editGuestUnseated = false;
        Open(new("guest", $"Rediger {GuestLabel(guest)}", "Gem gæst", guest.Id));
    }

    private async Task AddDanceFloor()
    {
        if (await Commit(Store.AddDanceFloor, ErrorNotice)) SelectDanceFloor(DanceFloors.Last().Id);
    }

    private async Task RotateDanceFloor(DanceFloor floor)
    {
        if (await Commit(() => Store.RotateDanceFloor(floor.Id), ErrorNotice)) SelectDanceFloor(floor.Id);
    }

    private void SelectDanceFloor(int id)
    {
        if (!ready || busy || copyTable is not null) return;
        ClearTable();
        selectedGuest = null;
        selectedDanceFloor = id;
    }

    private void ConfirmDanceFloorDelete(DanceFloor floor) => Open(new(
        "delete-floor", "Slet dansegulv?", "Slet dansegulv", floor.Id,
        "Dansegulvet fjernes fra lokalet.", true));

    private void ConfirmGuestDelete(Guest guest) => Open(new("delete-guest", $"Slet {guest.Name}?", "Slet gæst", guest.Id,
        guest.HasPlacement ? "Gæsten fjernes permanent fra gæstelisten, og pladsen bliver ledig." : "Gæsten fjernes permanent fra gæstelisten.", true));

    private void ConfirmTableDelete(WeddingTable table)
    {
        var count = Guests.Count(guest => guest.TableId == table.Id || guest.BarId == table.Id);
        Open(new("delete-table", $"Slet {TableName(table.Id)}?", "Slet bord", table.Id,
            count == 0 ? "Bordet fjernes fra lokalet."
                : $"Bordet fjernes. {count} gæster bliver markeret som ikke placeret og bliver på gæstelisten.", true));
    }

    private void ConfirmReset() => Open(new("reset", "Nulstil bordplanen?", "Slet hele bordplanen", Description:
        "Alle borde, gæster og placeringer slettes permanent. Dansegulve fjernes fra lokalet.", Destructive: true));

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
        if (current.Placement is PlacementRequest placement)
        {
            await ResolvePlacement(placement, approved: true);
            return;
        }

        Func<Task<SeatingPlan>> change;
        switch (current.Kind)
        {
            case "new-plan":
            case "copy-plan":
            case "rename-plan":
            case "delete-plan":
                change = () => SavePlanDialog(current.Kind);
                break;
            case "table":
                if (!int.TryParse(editCapacity, out var capacity))
                {
                    dialogError = "Indtast et helt tal mellem 1 og 20.";
                    return;
                }
                change = () => Store.SaveTable(current.Id, editName, editShape, capacity);
                break;
            case "guest":
                if (!string.IsNullOrWhiteSpace(editNeedDraft))
                {
                    dialogError = "Tilføj eller opdatér det indtastede behov, før du gemmer gæsten.";
                    return;
                }
                change = () => Store.SaveGuest(current.Id, editName, editGender, editRole, editBartender, editNeeds, editConflicts);
                break;
            case "delete-floor": change = () => Store.DeleteDanceFloor(current.Id!.Value); break;
            case "delete-table": change = () => Store.DeleteTable(current.Id!.Value); break;
            case "delete-guest": change = () => Store.DeleteGuest(current.Id!.Value); break;
            case "reset": change = Store.Reset; break;
            case "swap":
                if (swapFirst == 0 || swapSecond == 0 || swapFirst == swapSecond)
                {
                    dialogError = "Vælg to forskellige gæster.";
                    return;
                }
                await SwapGuests();
                return;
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
                guestFilter = GuestFilter.All;
            }
        }
    }

    private void SelectTable(int id)
    {
        if (!ready || busy || copyTable is not null) return;
        selectedGuest = null;
        activeTable = id;
        selectedDanceFloor = null;
    }

    private void ClearTable()
    {
        activeTable = null;
        copyTable = null;
        selectedDanceFloor = null;
    }

    private void StartCopy()
    {
        copyTable = copyTable is null ? activeTable : null;
        selectedGuest = null;
    }

    private void FloorClick()
    {
        if (copyTable is null) ClearTable();
    }

    [JSInvokable]
    public Task EndRegionDrag(string planId, int? tableId, int? floorId, double x, double y, double width, double height, double rotation)
    {
        var position = new RoomRectangle(x, y, width, height, rotation);
        if (tableId is int table) return DragChange(() => Store.SaveTableGeometry(table, position), planId);
        if (floorId is int floor) return DragChange(() => Store.SaveDanceFloorGeometry(floor, position), planId);
        return Task.CompletedTask;
    }

    [JSInvokable]
    public Task PlaceCopy(string planId, double x, double y) => InvokeAsync(async () =>
    {
        if (planId != ActivePlanId || copyTable is not int id) return;
        if (await Commit(() => Store.CopyTable(id, x, y), ErrorNotice))
        {
            copyTable = null;
            activeTable = Tables.Last().Id;
        }
        StateHasChanged();
    });

    [JSInvokable]
    public Task CancelCopy(string planId) => InvokeAsync(() =>
    {
        if (planId != ActivePlanId) return;
        copyTable = null;
        StateHasChanged();
    });

    private Task DragChange(Func<Task<SeatingPlan>> edit, string planId) => InvokeAsync(async () =>
    {
        if (planId != ActivePlanId || activePlan is null || dialog is not null) return;
        var change = Commit(edit, ErrorNotice);
        StateHasChanged();
        await change;
        StateHasChanged();
    });

    private void SelectGuest(int id)
    {
        if (ready && !busy)
        {
            ClearTable();
            selectedGuest = selectedGuest == id ? null : id;
        }
    }

    private async Task ClickSeat(int table, int seat, Guest? guest)
    {
        if (!ready || busy || copyTable is not null) return;
        if (selectedGuest is int id && id != guest?.Id)
            await PlaceGuest(id, table, seat);
        else if (guest is not null)
            EditGuest(guest);
    }

    private Task SeatKey(KeyboardEventArgs args, int table, int seat, Guest? guest)
        => args.Key switch
        {
            "Enter" or " " => ClickSeat(table, seat, guest),
            _ => Task.CompletedTask
        };

    private void ErrorNotice(string message)
    {
        notice = message;
        noticeError = true;
    }

    private string DescribeConflict(Guest guest, IReadOnlyCollection<int> conflicts, int tableId)
    {
        var names = string.Join(", ", Guests.Where(other => conflicts.Contains(other.Id)).Select(GuestLabel));
        return $"{GuestLabel(guest)} har en konflikt med {names} ved {TableName(tableId)}.";
    }

    private string DescribePlacement(Guest guest)
        => guest.TableId is int tableId
            ? $"{GuestLabel(guest)} sidder ved {TableName(tableId)}, stol {guest.Seat}."
            : guest.BarId is int barId
                ? $"{GuestLabel(guest)} beholder sin bartenderplads ved {TableName(barId)}."
                : $"{GuestLabel(guest)} står under Ikke placeret.";

    private async Task SwapGuests()
    {
        var firstBefore = Guests.SingleOrDefault(guest => guest.Id == swapFirst)?.TableId;
        var secondBefore = Guests.SingleOrDefault(guest => guest.Id == swapSecond)?.TableId;
        SwapResult? result = null;
        if (!await Commit(async () => (result = await Store.Swap(swapFirst, swapSecond)).Plan,
                message => dialogError = message)) return;
        dialog = null;

        var first = Guests.Single(guest => guest.Id == swapFirst);
        var second = Guests.Single(guest => guest.Id == swapSecond);
        var reasons = new List<string>();
        if (result!.FirstConflicts.Length > 0 && secondBefore is int secondTable)
            reasons.Add(DescribeConflict(first, result.FirstConflicts, secondTable));
        if (result.SecondConflicts.Length > 0 && firstBefore is int firstTable)
            reasons.Add(DescribeConflict(second, result.SecondConflicts, firstTable));
        if (reasons.Count == 0) return;

        reasons.Add(DescribePlacement(first));
        reasons.Add(DescribePlacement(second));
        ShowPlacementMessage("Gæsterne beholder deres pladser", string.Join(" ", reasons));
    }

    private Task PlaceGuest(int guestId, int? tableId, int? seat) =>
        tableId is int table && seat is int number
            ? ResolvePlacement(new PlacementRequest(guestId, table, number))
            : Unseat(guestId);

    private async Task ResolvePlacement(PlacementRequest request, bool approved = false)
    {
        PlacementResult? result = null;
        if (!await Commit(async () =>
            (result = await Store.Place(request.GuestId, request.TableId, request.Seat, approved)).Plan,
            message =>
            {
                if (approved) dialogError = message;
                else ErrorNotice(message);
            })) return;

        if (approved) dialog = null;
        selectedGuest = null;
        var guest = Guests.Single(person => person.Id == request.GuestId);
        if (guest.HasPlacement)
        {
            if (result!.ConflictingGuestIds.Length > 0 && !approved)
            {
                ShowPlacementMessage("Gæsten beholder sin plads",
                    $"{DescribeConflict(guest, result.ConflictingGuestIds, request.TableId)} {DescribePlacement(guest)}");
            }
            else if (result.CreatedTable)
            {
                notice = $"Det rektangulære bord med 6 pladser er oprettet. {DescribePlacement(guest)}";
                noticeError = false;
            }
            return;
        }

        ShowGuestList();
        var reason = approved ? "" : result!.ConflictingGuestIds.Length > 0
            ? DescribeConflict(guest, result.ConflictingGuestIds, request.TableId)
            : $"Stol {request.Seat} ved {TableName(request.TableId)} er optaget.";
        var availability = result!.HasAvailableSeat
            ? "Du kan selv vælge en ledig stol ved et bord uden konflikt."
            : "Der er ingen ledig plads ved de eksisterende borde, hvor gæsten kan sidde.";
        if (!result.HasAvailableSeat && !result.CanCreateTable) availability += " Der er allerede 20 borde i lokalet.";
        ShowPlacementMessage("Gæsten kunne ikke placeres", $"{reason} {DescribePlacement(guest)} {availability}".Trim(),
            result.CanCreateTable ? request : null);
    }

    private void ShowGuestList()
    {
        showTables = false;
        query = "";
        if (guestFilter == GuestFilter.Placed) guestFilter = GuestFilter.Unplaced;
    }

    private void ShowPlacementMessage(string title, string description, PlacementRequest? request = null)
        => Open(new("conflict-placement", title, "Opret bord og placér gæst", Description: description, Placement: request));

    private async Task ClickBar(int barId, Guest? guest)
    {
        if (!ready || busy || copyTable is not null) return;
        if (selectedGuest is int id && id != guest?.Id)
            await PlaceBartender(id, barId);
        else if (guest is not null)
            EditGuest(guest);
    }

    private Task BarKey(KeyboardEventArgs args, int barId, Guest? guest)
        => args.Key is "Enter" or " " ? ClickBar(barId, guest) : Task.CompletedTask;

    private async Task PlaceBartender(int guestId, int barId)
    {
        if (await Commit(() => Store.PlaceBartender(guestId, barId), ErrorNotice))
            selectedGuest = null;
    }

    private async Task UnseatEditedGuest(int guestId)
    {
        dialogError = null;
        if (!await Commit(() => Store.Unseat(guestId), message => dialogError = message)) return;
        selectedGuest = null;
        ShowGuestList();
        editGuestUnseated = true;
    }

    private async Task Unseat(int guestId)
    {
        if (!await Commit(() => Store.Unseat(guestId), ErrorNotice)) return;
        selectedGuest = null;
        ShowGuestList();
    }

    [JSInvokable]
    public Task EndGuestDrag(string planId, int id, string target, int? table, int? seat) => InvokeAsync(async () =>
    {
        if (planId != ActivePlanId || activePlan is null || busy || !ready || dialog is not null) return;
        switch (target)
        {
            case "seat" when table is not null && seat is not null:
            case "unseat":
                var change = PlaceGuest(id, table, seat);
                StateHasChanged();
                await change;
                break;
            case "bar" when table is int barId:
                var barChange = PlaceBartender(id, barId);
                StateHasChanged();
                await barChange;
                break;
            case "trash" when Guests.FirstOrDefault(guest => guest.Id == id) is Guest guest:
                ConfirmGuestDelete(guest);
                break;
            default:
                ErrorNotice("Slip gæsten på en ledig stol, en bartenderplads eller i området »Ikke placeret«.");
                break;
        }
        StateHasChanged();
    });

    private enum GuestFilter { All, Placed, Unplaced }

    private sealed record GuestGroup(string Label, bool Placed, List<Guest> Guests);
    private sealed record PlacementRequest(int GuestId, int TableId, int Seat);
    private sealed record Dialog(string Kind, string Title, string Action, int? Id = null, string? Description = null,
        bool Destructive = false, PlacementRequest? Placement = null);
}
