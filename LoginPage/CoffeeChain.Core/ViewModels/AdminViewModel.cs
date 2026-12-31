using LoginPage.Data;
using LoginPage.Models;

namespace LoginPage.ViewModels;

public sealed record RankingItem(int Rank, Product Product, double Fraction)
{
    public string Quantity => Display.Number(Product.Sold) + " món";
}

public sealed class AdminViewModel : WorkModel
{
    private readonly IStore store;
    private readonly IDialogs dialogs;
    private string page = "overview", search = "", foodQuery = "", orderBy = "Id";
    private bool descending;
    private int periodIndex;
    private Period range = Period.Create(0, Period.VietnamToday);
    private IReadOnlyList<Product> products = [];
    public event Action? LoggedOut;
    public event Action<string>? Saved;
    public Command Logout { get; }
    public Command Retry { get; }
    public Command Navigate { get; }
    public Command Sort { get; }
    public Command Details { get; }
    public Command Edit { get; }
    public Command Delete { get; }
    public Command Customize { get; }
    public Command ChangeProduct { get; }
    public Command Toggle { get; }
    public Command RemoveProduct { get; }
    public ReportList History { get; }
    public bool OnReports => page == "reports";
    public Report Report { get; private set; }
    public bool OnBranches => page == "branches";
    public bool OnProducts => page == "products";
    public bool OnOverview => page == "overview";
    public bool Ready { get; private set; }
    public bool Failed => !Ready;
    public string User { get; }
    public string PageName => OnReports ? "Báo cáo đã nhận" : OnBranches ? "Chi nhánh" : OnProducts ? "Sản phẩm & thực đơn" : "Tổng quan";
    public string Heading => OnOverview ? "Tổng quan toàn chuỗi" : PageName;
    public string Subtitle => (OnReports ? "Báo cáo từ các chi nhánh" : OnOverview ? "Kết quả kinh doanh" : OnBranches ? "Số liệu theo chi nhánh" : "Thực đơn toàn chuỗi") + " · " + range.Label;
    public bool Custom => periodIndex == -1;
    public int PeriodIndex
    {
        get => periodIndex;
        set
        {
            if (value == periodIndex || value is < 0 or > 5 || Busy) return;
            periodIndex = value;
            range = Period.Create(value, Period.VietnamToday);
            Notify(nameof(PeriodIndex), nameof(Custom));
            _ = RefreshAsync();
        }
    }

    public AdminViewModel(IStore store, IDialogs dialogs, string username)
    {
        History = new(store, dialogs);
        User = username;
        this.store = store;
        this.dialogs = dialogs;
        Report = new Report(range, [], []);
        Logout = new Command(_ => { if (!Busy) LoggedOut?.Invoke(); });
        Retry = Work(_ => Load());
        Navigate = Work(async p =>
        {
            if (p is not ("overview" or "branches" or "products" or "reports")) return;
            page = (string)p;
            Search = FoodQuery = "";
            Notify(nameof(OnReports), nameof(OnBranches), nameof(OnProducts), nameof(OnOverview), nameof(Heading), nameof(Subtitle), nameof(PageName));
            await Load();
        });
        Sort = new Command(p => SortRows(p as string ?? "Id"));
        Customize = Work(async _ =>
        {
            var form = new PeriodEditor(range);
            if (!dialogs.Show(form)) return;
            ChangeRange(form.Range);
            await Load();
        });
        Details = Work(async p =>
        {
            if (p is BranchRow row && dialogs.Show(new BranchDetails(store, row, range))) await EditBranch(row);
        });
        Edit = Work(p => EditBranch(p as BranchRow));
        Delete = Work(async p =>
        {
            if (p is not BranchRow row) return;
            var history = await store.HistoryAsync(row.Branch.Id);
            var all = history.Totals;
            var message = $"Xóa vĩnh viễn {history.Branch.Name} tại {history.Branch.Address}?\n\n" +
                $"Bao gồm tài khoản Staff, báo cáo và đơn chờ gửi trong mọi kỳ\n{all.OrdersText} đơn và toàn bộ chi tiết · {all.SalesText}\n" +
                $"{Display.Number(history.Expenses.Length)} khoản chi · {all.CostText}\n\nThao tác này không thể hoàn tác.";
            if (history.HasPending) message += "\nChi nhánh có đơn chờ gửi. Xóa chi nhánh sẽ xóa cả các đơn này.";
            if (!dialogs.Show(new Confirmation("Xóa chi nhánh?", message, "Xác nhận xóa", true))) return;
            await store.DeleteAsync(history);
            await Load("Đã xóa chi nhánh và các giao dịch liên quan.");
        });
        ChangeProduct = Work(async p =>
        {
            if (!dialogs.Show(new ProductEditor(store, p as Product))) return;
            FoodQuery = "";
            await Load("Đã lưu sản phẩm.");
        });
        Toggle = Work(async p =>
        {
            if (p is not Product item) return;
            if (!dialogs.Show(new Confirmation(item.ToggleLabel + " sản phẩm?", item.Name + " · Giá và đơn cũ được giữ nguyên.", "Xác nhận"))) return;
            await store.SaveProductAsync(item, item with { IsActivate = !item.IsActivate });
            await Load("Đã cập nhật trạng thái bán.");
        });
        RemoveProduct = Work(async p =>
        {
            if (p is not Product item) return;
            if (!dialogs.Show(new Confirmation("Xóa sản phẩm?", $"Xóa {item.Name} khỏi thực đơn? Chỉ xóa được món chưa từng bán.", "Xóa sản phẩm", true))) return;
            await store.DeleteProductAsync(item);
            await Load("Đã xóa sản phẩm.");
        });
    }

    private async Task EditBranch(BranchRow? row)
    {
        var editor = new BranchEditor(store, row?.Branch);
        if (!dialogs.Show(editor)) return;
        Search = "";
        await Load(row == null ? $"Đã thêm chi nhánh · {editor.Login}" : "Đã cập nhật chi nhánh.");
    }

    private void ChangeRange(Period selected)
    {
        range = selected;
        periodIndex = Enumerable.Range(0, 6).FirstOrDefault(i => Period.Create(i, Period.VietnamToday) == selected, -1);
        Notify(nameof(PeriodIndex), nameof(Custom));
    }

    public Task RefreshAsync() => RunAsync(() => Load());
    private async Task Load(string? message = null)
    {
        try
        {
            if (periodIndex >= 0) range = Period.Create(periodIndex, Period.VietnamToday);
            var data = await store.LoadAsync(range);
            History.Populate(await store.ReportsAsync(range));
            Report = data.Report;
            products = data.Products;
            var sorted = products.Where(p => p.Sold > 0).OrderByDescending(p => p.Sold).Take(5).ToArray();
            Top = sorted.Select((p, i) => new RankingItem(i + 1, p, (double)p.Sold / sorted[0].Sold)).ToArray();
            Notify(nameof(Report), nameof(Subtitle), nameof(Top), nameof(NoSales), nameof(Menu), nameof(NoItems));
            Filter();
            Ready = true;
            if (message != null) Saved?.Invoke(message);
        }
        catch { Ready = false; throw; }
        finally { Notify(nameof(Ready), nameof(Failed)); }
    }

    public RankingItem[] Top { get; private set; } = [];
    public bool NoSales => Top.Length == 0;
    public string FoodQuery
    {
        get => foodQuery;
        set { if (Set(ref foodQuery, value)) Notify(nameof(Menu), nameof(NoItems)); }
    }
    public Product[] Menu => products.Where(p => Display.Key(p.Name).Contains(Display.Key(foodQuery))).ToArray();
    public bool NoItems => Menu.Length == 0;
    public string Search
    {
        get => search;
        set
        {
            search = value;
            Notify(nameof(Search));
            Filter();
        }
    }

    public IReadOnlyList<BranchRow> Matches { get; private set; } = [];
    public bool Empty => Matches.Count == 0;
    public string Results => $"Hiển thị {Matches.Count} / {Report.Rows.Count} chi nhánh";
    public string Summary { get; private set; } = "";
    public string SortName => Indicator("Name");
    public string SortAddress => Indicator("Address");
    public string SortCount => Indicator("Count");
    public string SortSales => Indicator("Sales");
    public string SortProfit => Indicator("Profit");
    private string Indicator(string key) => orderBy == key ? descending ? "↓" : "↑" : "↕";

    private void SortRows(string key)
    {
        descending = key == orderBy ? !descending : key is "Count" or "Sales" or "Profit";
        orderBy = key;
        Notify(nameof(SortName), nameof(SortAddress), nameof(SortCount), nameof(SortSales), nameof(SortProfit));
        Filter();
    }

    private void Filter()
    {
        var key = Display.Key(Search);
        var filtered = Report.Rows.Where(row => row.Matches(key));
        var comparer = StringComparer.Create(Display.Vi, true);
        IOrderedEnumerable<BranchRow> Ordered<T>(Func<BranchRow, T> select, IComparer<T>? by = null) =>
            descending ? filtered.OrderByDescending(select, by) : filtered.OrderBy(select, by);
        var sorted = orderBy switch
        {
            "Name" => Ordered(r => r.Branch.Name, comparer),
            "Address" => Ordered(r => r.Branch.Address, comparer),
            "Count" => Ordered(r => r.Values.Count),
            "Sales" => Ordered(r => r.Values.Sales),
            "Profit" => Ordered(r => r.Values.Profit),
            _ => Ordered(r => r.Branch.Id)
        };
        Matches = sorted.ThenBy(r => r.Branch.Id).ToArray();
        Summary = $"{Display.Number(Matches.Sum(r => r.Values.Count))} đơn   ·   {Display.Money(Matches.Sum(r => r.Values.Sales))}";
        Notify(nameof(Matches), nameof(Empty), nameof(Results), nameof(Summary));
    }

}
