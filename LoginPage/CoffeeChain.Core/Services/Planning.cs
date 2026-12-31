using LoginPage.Models;

namespace LoginPage.Services;

public static class Planning
{
    public static readonly string[] Keys = ["STAFF", "RENT", "ELECTRICITY", "WATER"];
    public static Period Range(DateTime? from, DateTime? to)
    {
        if (from == null || to == null || from.Value.Date > to.Value.Date)
            throw new ArgumentException("Chọn đủ ngày và kiểm tra thứ tự bắt đầu, kết thúc.");
        var first = DateOnly.FromDateTime(from.Value);
        var last = DateOnly.FromDateTime(to.Value);
        if (last > Period.VietnamToday || first.Year < 1900)
            throw new ArgumentException("Chọn ngày từ năm 1900 đến hôm nay.");
        return new Period(first, last, Period.VietnamToday);
    }
}
