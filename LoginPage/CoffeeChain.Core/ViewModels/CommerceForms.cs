using LoginPage.Data;
using LoginPage.Models;
using LoginPage.Services;

namespace LoginPage.ViewModels;

public sealed class PeriodEditor(Period range) : FormModel("Chọn khoảng thời gian", "Áp dụng")
{
    public DateTime? Start { get; set; } = range.First.ToDateTime(TimeOnly.MinValue);
    public DateTime? End { get; set; } = range.Last.ToDateTime(TimeOnly.MinValue);
    public DateTime Today => Period.VietnamToday.ToDateTime(TimeOnly.MinValue);
    public Period Range { get; private set; } = range;
    protected override Task<bool> CommitAsync()
    {
        Range = Planning.Range(Start, End);
        return Task.FromResult(true);
    }
}

public sealed class ProductEditor(IStore store, Product? product)
    : FormModel(product == null ? "Thêm sản phẩm" : "Chỉnh sửa sản phẩm", product == null ? "Thêm sản phẩm" : "Lưu thay đổi")
{
    public string Name { get; set; } = product?.Name ?? "";
    public Product Preview { get; private set; } = product ?? new Product(0, "", 0, true);
    public void Photo(byte[]? data)
    {
        Preview = Preview with { Photo = data ?? product?.Photo };
        Notify(nameof(Preview));
        Error = "";
    }
    public void PhotoError() => Error = "Chọn ảnh JPG, PNG hoặc BMP hợp lệ, tối đa 10 MB.";
    public string Price { get; set; } = product?.Price.ToString("#,##0.##", Display.Vi) ?? "";
    protected override async Task<bool> CommitAsync()
    {
        var item = new Product(product?.Id ?? 0, Name, CostField.Parse(Price), product?.IsActivate ?? true, Photo: Preview.Photo);
        await store.SaveProductAsync(product, item.Validate());
        return true;
    }
}

public sealed class BranchDetails : FormModel
{
    private int offset;
    private readonly IStore store;
    private readonly Period range;
    public BranchRow Selected { get; }
    public string Label => range.Label;
    public bool HasOrders => Selected.Values.Count > 0;
    public IReadOnlyList<PaidOrder> Receipts { get; private set; } = [];
    public bool Expanded { get; private set; }
    public string PageText => $"{offset + 1}–{offset + Receipts.Count} / {Selected.Values.OrdersText}";
    public bool More => offset + 8 < Selected.Values.Count;
    public bool Previous => offset > 0;
    public Command Page { get; }
    public BranchDetails(IStore store, BranchRow row, Period range) : base(row.Branch.Name, "Chỉnh sửa")
    {
        Selected = row;
        this.store = store;
        this.range = range;
        Page = Work(async p =>
        {
            var target = Math.Max(0, offset + ((p as string) switch { "next" => 8, "back" => -8, _ => 0 }));
            if (target >= Selected.Values.Count) return;
            var list = await this.store.OrdersAsync(Selected.Branch.Id, this.range, target);
            if (list.Count == 0) throw new ArgumentException("Dữ liệu đã thay đổi. Nhấn F5 để tải lại.");
            Receipts = list;
            Expanded = true;
            offset = target;
            Notify(nameof(Receipts), nameof(PageText), nameof(More), nameof(Previous), nameof(Expanded));
        });
    }
    protected override Task<bool> CommitAsync() => Task.FromResult(true);
}
