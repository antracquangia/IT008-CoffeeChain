using System.Globalization;
using System.Text;

namespace LoginPage.Models;

public sealed record Branch(int Id, string Name, string Address)
{
    public string StaffName => $"staff{Id:00}";
    public Branch Validate()
    {
        var name = Name?.Trim() ?? "";
        var address = Address?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Tên chi nhánh phải có từ 1 đến 120 ký tự.");
        if (address.Length is 0 or > 255)
            throw new ArgumentException("Địa chỉ phải có từ 1 đến 255 ký tự.");
        return new Branch(Id, name, address);
    }
}

public readonly record struct Period(DateOnly First, DateOnly Last, DateOnly Today)
{
    public static DateOnly VietnamToday => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
    public static Period Create(int index, DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        return index switch
        {
            0 => new(today.AddDays(-6), today, today),
            1 => new(today.AddDays(-29), today, today),
            2 => new(first, today, today),
            3 => new(first.AddMonths(-1), first.AddDays(-1), today),
            4 => new(today, today, today),
            5 => new(today.AddDays(-89), today, today),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
    }

    public string Label => $"{First:dd'/'MM'/'yyyy} – {Last:dd'/'MM'/'yyyy}";
    public IEnumerable<DateOnly> Dates => Enumerable.Range(First.DayNumber, Last.DayNumber - First.DayNumber + 1)
        .Select(DateOnly.FromDayNumber);
}

public static class Display
{
    public static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    public static string Number(long n) => n.ToString("N0", Vi);
    public static string Money(decimal n) => n.ToString("#,##0.##", Vi) + " ₫";
    public static string Percent(decimal n, decimal total) =>
        (total == 0 ? 0m : 100m * n / total).ToString("0.#", Vi) + "%";

    public static string Key(string value)
    {
        var chars = value.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        return string.Concat(chars.Where(ch => !char.IsWhiteSpace(ch) &&
            CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark));
    }
}

public readonly record struct Totals(long Count, decimal Sales, decimal Staff, decimal Rent,
    decimal Electricity, decimal Water)
{
    public decimal Cost => Staff + Rent + Electricity + Water;
    public decimal Profit => Sales - Cost;
    public string OrdersText => Display.Number(Count);
    public string SalesText => Display.Money(Sales);
    public string CostText => Display.Money(Cost);
    public bool IsLoss => Profit < 0;
    public string ProfitText => Display.Money(Profit);
    public string PaidText => $"{OrdersText} đơn đã thanh toán";
    public string MarginText => "Biên lợi nhuận " + Display.Percent(Profit, Sales);
    public static Totals operator +(Totals a, Totals b) => new(a.Count + b.Count, a.Sales + b.Sales,
        a.Staff + b.Staff, a.Rent + b.Rent, a.Electricity + b.Electricity, a.Water + b.Water);

    public IReadOnlyList<ExpensePart> Parts => [
        new("Nhân viên", Staff, Cost, "#185B46"), new("Mặt bằng", Rent, Cost, "#71A38E"),
        new("Tiền điện", Electricity, Cost, "#D39A56"), new("Tiền nước", Water, Cost, "#8BA5B8")
    ];
}

public sealed record ExpensePart(string Name, decimal Amount, decimal Total, string Color)
{
    public string AmountText => Display.Money(Amount);
    public string Share => Display.Percent(Amount, Total);
}

public sealed record LedgerEntry(int BranchId, DateOnly Day, Totals Values);
public sealed record DailyPoint(DateOnly Day, Totals Values);
public sealed record BranchRow(Branch Branch, Totals Values, decimal ChainSales)
{
    public string ShareText => Display.Percent(Values.Sales, ChainSales);
    public double Share => ChainSales > 0 ? (double)(Values.Sales / ChainSales) : 0;
    private readonly string searchName = Display.Key(Branch.Name);
    private readonly string searchAddress = Display.Key(Branch.Address);
    public bool Matches(string key) => searchName.Contains(key) || searchAddress.Contains(key);
}

public sealed class Report
{
    public Period Range { get; }
    public Totals Total { get; }
    public IReadOnlyList<DailyPoint> Days { get; }
    public IReadOnlyList<BranchRow> Rows { get; }
    public IReadOnlyList<BranchRow> Ranking { get; }

    public Report(Period period, IReadOnlyList<Branch> branches, IEnumerable<LedgerEntry> entries)
    {
        Range = period;
        var calendar = period.Dates.ToDictionary(d => d, _ => default(Totals));
        var values = branches.ToDictionary(b => b.Id, _ => default(Totals));
        foreach (var entry in entries)
        {
            if (!calendar.ContainsKey(entry.Day) || !values.ContainsKey(entry.BranchId)) continue;
            calendar[entry.Day] += entry.Values;
            values[entry.BranchId] += entry.Values;
        }
        Days = period.Dates.Select(d => new DailyPoint(d, calendar[d])).ToArray();
        Total = values.Values.Aggregate(default(Totals), (a, b) => a + b);
        Rows = branches.Select(b => new BranchRow(b, values[b.Id], Total.Sales)).ToArray();
        Ranking = Rows.OrderByDescending(r => r.Values.Sales).ThenBy(r => r.Branch.Id).ToArray();
    }
}
