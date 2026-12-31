namespace LoginPage.Models;

public sealed record Product(int Id, string Name, decimal Price, bool IsActivate, long Sold = 0,
    byte[]? Photo = null, byte? Illustration = null, int Available = 0)
{
    public string PriceText => Display.Money(Price);
    public string Status => IsActivate ? "Đang bán" : "Ngừng bán";
    public string ToggleLabel => IsActivate ? "Ngừng bán" : "Mở bán";
    public Product Validate()
    {
        if (Name.Trim().Length is 0 or > 120 || Price is < 1 or > 999999999 || decimal.Round(Price, 2) != Price)
            throw new ArgumentException("Nhập tên sản phẩm và giá từ 1 đến 999.999.999 ₫.");
        return this with { Name = Name.Trim() };
    }
}

public sealed record Dashboard(Report Report, IReadOnlyList<Product> Products);
public sealed record Receipt(int Id, DateOnly Day, decimal Total);
public sealed record Expense(int Id, DateOnly Day, string Category, decimal Amount);
public sealed record BranchHistory(Branch Branch, Receipt[] Orders, Expense[] Expenses, int[] Pending)
{
    public bool HasPending => Pending.Length > 0;
    public decimal Cost(string key) => Expenses.Where(e => e.Category == key).Sum(e => e.Amount);
    public Totals Totals => new(Orders.Length, Orders.Sum(o => o.Total),
        Cost("STAFF"), Cost("RENT"), Cost("ELECTRICITY"), Cost("WATER"));
}

public sealed record OrderItem(int ProductId, string Name, int Quantity, decimal UnitPrice)
{
    public decimal Total => Quantity * UnitPrice;
    public string Label => $"{Name} × {Quantity} · {Display.Money(UnitPrice)}/món";
}
public sealed record NewOrder(DateOnly Day, OrderItem[] Lines)
{
    public decimal Total => Lines.Sum(i => i.Total);
}
public sealed record PaidOrder(int Id, DateTime PaidAt, decimal Total, IReadOnlyList<OrderItem> Lines)
{
    public string Stamp => $"#{Id} · {PaidAt:dd'/'MM'/'yyyy HH:mm}";
    public string Amount => Display.Money(Total);
    public string Description => string.Join(Environment.NewLine, Lines.Select(i => i.Label));
}

public sealed record Account(int Id, string Username, int? BranchId)
{
    public bool Admin => BranchId == null;
}

public sealed record Charges(int StaffCount, decimal Rent, decimal Electricity, decimal Water)
{
    public const decimal Rate = 150000m;
    public static readonly Charges Default = new(3, 250000, 60000, 20000);
    public static readonly Charges Zero = new(0, 0, 0, 0);
    public decimal Staff => Rate * StaffCount;
    public decimal Cost => Staff + Rent + Electricity + Water;
    public void Validate()
    {
        if (StaffCount is < 0 or > 999 || new[] { Rent, Electricity, Water }.Any(x =>
            x < 0 || x > 99999999999999m || decimal.Round(x, 2) != x))
            throw new ArgumentException("Kiểm tra số nhân viên và các khoản chi.");
    }
}

public sealed record Shift(Branch Branch, DateOnly Day, Product[] Menu, PaidOrder[] Pending,
    int LastReport, DateOnly[] Days)
{
    public decimal Sales => Pending.Sum(p => p.Total);
    public Charges Initial => LastReport == 0 ? Charges.Default : Charges.Zero;
}

public sealed record Submission(int Id, string BranchName, DateOnly Day, DateTime SentAt, string Sender,
    int? StaffCount, decimal? Wage, string Note, Totals Values)
{
    public string Stamp => $"#{Id}   ·   {Day:dd/MM/yyyy}   ·   {Sender}";
    public string Time => $"Gửi lúc {SentAt:HH:mm dd/MM/yyyy}";
    public string Payroll => StaffCount == null ? "Dữ liệu lịch sử" :
        $"{StaffCount} người × {Display.Money(Wage!.Value)} = {Display.Money(Values.Staff)}";
}
