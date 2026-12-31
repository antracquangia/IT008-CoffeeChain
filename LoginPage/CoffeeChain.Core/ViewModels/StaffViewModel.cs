using LoginPage.Data;
using LoginPage.Models;

namespace LoginPage.ViewModels;

public sealed record MenuItemModel(Product Product, int Quantity)
{
    public bool Available => Product.Available > Quantity;
    public string Stock => Available ? $"Còn {Product.Available - Quantity} món" : "Hết món";
    public string Amount => Display.Money(Product.Price * Quantity);
}

public sealed class StaffViewModel : WorkModel
{
    private readonly IStore store;
    private readonly IDialogs dialogs;
    private readonly Dictionary<int, int> basket = [];
    private readonly Dictionary<DateOnly, (int Last, string People, string[] Costs, string Note)> edits = [];
    private Shift? shift;
    private string page = "sales", search = "", people = "3", note = "", notice = "";
    private int period;
    public event Action? LoggedOut;
    public string User => store.User.Username;
    public string Branch => shift?.Branch.Name ?? "";
    public bool Sales => page == "sales";
    public bool Send => page == "send";
    public bool Log => page == "history";
    public string Heading => Sales ? "Bán hàng" : Send ? "Báo cáo ca" : "Lịch sử báo cáo";
    public string Subtitle => $"{Branch}   ·   {(Send ? shift?.Day : Period.VietnamToday):dd/MM/yyyy}";
    public string Notice { get => notice; private set => Set(ref notice, value); }
    public ReportList History { get; }
    public int PeriodIndex
    {
        get => period;
        set
        {
            if (value is < 0 or > 5 || !Set(ref period, value) || Busy) return;
            _ = RunAsync(RefreshHistory);
        }
    }
    public string Search
    {
        get => search;
        set { if (Set(ref search, value)) Notify(nameof(Menu), nameof(NoMatches)); }
    }
    private IEnumerable<MenuItemModel> Products => (shift?.Menu ?? []).Select(p => new MenuItemModel(p, basket.GetValueOrDefault(p.Id)));
    public MenuItemModel[] Menu => Products.Where(x => Display.Key(x.Product.Name).Contains(Display.Key(search))).ToArray();
    public bool NoMatches => Menu.Length == 0;
    public MenuItemModel[] Cart => Products.Where(x => x.Quantity > 0).ToArray();
    public bool Empty => Cart.Length == 0;
    public bool CanPay => !Empty;
    public string Total => Display.Money(Cart.Sum(x => x.Quantity * x.Product.Price));
    public string CartLabel => $"Đơn hiện tại ({Cart.Sum(x => x.Quantity)})";
    public PaidOrder[] Pending => shift?.Pending ?? [];
    public string Queue => $"Đơn chờ gửi ({Pending.Length})";
    public string Revenue => Display.Money(shift?.Sales ?? 0);
    public DateOnly[] Days => shift?.Days ?? [];
    public DateOnly? SelectedDay => shift?.Day;
    public bool Multiple => Days.Length > 1;
    public string People
    {
        get => people;
        set { if (Set(ref people, value)) Recalculate(); }
    }
    public string Note { get => note; set => Set(ref note, value); }
    public CostField[] Costs { get; }
    public string Rate => $"{Display.Money(Charges.Rate)} / người / ca";
    public string Payroll { get; private set; } = "";
    public string Cost { get; private set; } = "";
    public string Profit { get; private set; } = "";
    public string Warning { get; private set; } = "";
    public bool CanSend { get; private set; }
    public Command ChangeDay { get; }
    public Command Navigate { get; }
    public Command Retry { get; }
    public Command Logout { get; }
    public Command Add { get; }
    public Command Subtract { get; }
    public Command Clear { get; }
    public Command Pay { get; }
    public Command Defaults { get; }
    public Command Zero { get; }
    public Command Submit { get; }

    public StaffViewModel(IStore store, IDialogs dialogs)
    {
        this.store = store;
        this.dialogs = dialogs;
        History = new(store, dialogs);
        Costs = [new("RENT","Mặt bằng","#71A38E",Recalculate),new("ELECTRICITY","Tiền điện","#D39A56",Recalculate),
                 new("WATER","Tiền nước","#8BA5B8",Recalculate)];
        Retry = Work(_ => Refresh());
        Logout = new(_ => { if (!Busy) LoggedOut?.Invoke(); });
        Navigate = Work(async p =>
        {
            if (p is not ("sales" or "send" or "history")) return;
            Notice = "";
            page = (string)p;
            Notify(nameof(Sales), nameof(Send), nameof(Log), nameof(Heading), nameof(Subtitle));
            await Refresh();
        });
        ChangeDay = Work(async p => { if (p is DateOnly day) await Load(day); });
        Add = new(p => Adjust(p, 1));
        Subtract = new(p => Adjust(p, -1));
        Clear = new(_ => { basket.Clear(); CartChanged(); });
        Defaults = new(_ => Assign(Charges.Default));
        Zero = new(_ => Assign(Charges.Zero));
        Pay = Work(async _ =>
        {
            if (Empty || !Sales) return;
            var lines = Cart.Select(x => new OrderItem(x.Product.Id, x.Product.Name, x.Quantity, x.Product.Price)).ToArray();
            if (!dialogs.Show(new Confirmation("Xác nhận thanh toán", string.Join("\n", lines.Select(i => i.Label)) +
                $"\n\nTổng thu   {Total}\nĐơn sẽ được đưa vào báo cáo ca.", "Đã thu tiền"))) return;
            var id = await store.PayAsync(new(Period.VietnamToday, lines));
            basket.Clear();
            CartChanged();
            Notice = $"Đã thanh toán đơn #{id}. Vào Báo cáo ca để gửi cho Admin.";
            await Load(Period.VietnamToday);
        });
        Submit = Work(async _ =>
        {
            if (shift == null || !CanSend || !Send) return;
            var value = ReadCosts();
            if (!dialogs.Show(new Confirmation("Gửi báo cáo ca?", $"{Subtitle}\n{Queue}   ·   {Revenue}\nChi phí   {Cost}\nLợi nhuận   {Profit}", "Gửi báo cáo"))) return;
            await store.SubmitAsync(shift, value, Note);
            var date = shift.Day;
            edits.Remove(date);
            shift = null;
            Notice = "Đã gửi báo cáo cho Admin.";
            await Load(null);
            page = "history";
            period = date < Period.VietnamToday.AddDays(-6) ? 5 : 0;
            Notify(nameof(Sales), nameof(Send), nameof(Log), nameof(Heading), nameof(Subtitle), nameof(PeriodIndex));
            await RefreshHistory(date);
        });
    }

    private void Adjust(object? item, int delta)
    {
        if (item is not MenuItemModel row || Busy) return;
        var p = row.Product;
        basket[p.Id] = Math.Clamp(basket.GetValueOrDefault(p.Id) + delta, 0, p.Available);
        Notice = "";
        CartChanged();
    }

    private void CartChanged() => Notify(nameof(Menu), nameof(NoMatches), nameof(Cart), nameof(Empty),
        nameof(Total), nameof(CanPay), nameof(CartLabel));

    private Charges ReadCosts()
    {
        if (!int.TryParse(People, out var n) || n is < 0 or > 999)
            throw new ArgumentException("Số nhân viên phải là số nguyên từ 0 đến 999.");
        return new(n, Costs[0].Amount, Costs[1].Amount, Costs[2].Amount);
    }

    private void Assign(Charges value)
    {
        people = value.StaffCount.ToString();
        Costs[0].Assign(value.Rent);
        Costs[1].Assign(value.Electricity);
        Costs[2].Assign(value.Water);
        Notify(nameof(People));
        Recalculate();
    }

    private void Recalculate()
    {
        try
        {
            var costs = ReadCosts();
            Payroll = Display.Money(costs.Staff);
            Cost = Display.Money(costs.Cost);
            Profit = Display.Money((shift?.Sales ?? 0) - costs.Cost);
            CanSend = shift != null && (Pending.Length > 0 || costs.Cost > 0);
            Warning = CanSend ? "" : "Chưa có đơn hoặc chi phí mới.";
        }
        catch (ArgumentException e)
        {
            CanSend = false;
            Payroll = Cost = Profit = "—";
            Warning = e.Message;
        }
        Notify(nameof(Payroll), nameof(Cost), nameof(Profit), nameof(CanSend), nameof(Warning));
    }

    private bool polling;
    public async Task RefreshCatalogAsync()
    {
        if (polling || Busy || shift == null) return;
        polling = true;
        var old = shift;
        try
        {
            var next = await store.ShiftAsync(old.Day);
            if (Busy || shift != old || !Sales) return;
            if (old.Menu.Length != next.Menu.Length || old.Menu.Zip(next.Menu).Any(pair =>
                pair.First with { Photo = null } != pair.Second with { Photo = null } ||
                !(pair.First.Photo ?? []).SequenceEqual(pair.Second.Photo ?? [])) ||
                old.Branch != next.Branch || old.Day != next.Day ||
                old.LastReport != next.LastReport || old.Pending.Length != next.Pending.Length)
                Apply(next);
        }
        catch (Exception e) { if (!Busy && shift == old) Error = Failure.Describe(e); }
        finally { polling = false; }
    }

    public Task RefreshAsync() => RunAsync(Refresh);
    private Task RefreshHistory() => RefreshHistory(null);
    private async Task RefreshHistory(DateOnly? include)
    {
        var range = Period.Create(period, Period.VietnamToday);
        if (include < range.First) range = range with { First = include.Value };
        History.Populate(await store.ReportsAsync(range));
    }
    private async Task Refresh()
    {
        await Load(shift?.Day);
        if (Log) await RefreshHistory();
    }
    private async Task Load(DateOnly? day)
    {
        Apply(await store.ShiftAsync(day));
    }
    private void Apply(Shift next)
    {
        if (shift != null)
            edits[shift.Day] = (shift.LastReport, People, Costs.Select(x => x.Input).ToArray(), Note);
        bool changed = false;
        foreach (var id in basket.Keys.ToArray())
        {
            var p = next.Menu.FirstOrDefault(x => x.Id == id);
            var old = shift?.Menu.FirstOrDefault(x => x.Id == id);
            if (basket[id] > 0 && (p == null || p.Price != old?.Price || p.Name != old?.Name || p.Available < basket[id]))
                changed = true;
            if (p == null) basket.Remove(id);
            else basket[id] = Math.Min(basket[id], p.Available);
        }
        if (changed) Notice = "Thực đơn đã thay đổi. Kiểm tra lại đơn hàng trước khi thanh toán.";
        shift = next;
        if (edits.TryGetValue(next.Day, out var edit) && edit.Last == next.LastReport)
        {
            People = edit.People;
            for (int i = 0; i < Costs.Length; i++) Costs[i].Input = edit.Costs[i];
            Note = edit.Note;
        }
        else { Assign(next.Initial); Note = ""; }
        Recalculate();
        CartChanged();
        Notify(nameof(Branch), nameof(Subtitle), nameof(Queue), nameof(Pending), nameof(Revenue),
            nameof(Days), nameof(Multiple), nameof(SelectedDay));
    }
}
