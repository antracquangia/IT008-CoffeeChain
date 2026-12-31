using System.Globalization;
using LoginPage.Data;
using LoginPage.Models;

namespace LoginPage.ViewModels;

public sealed class CostField(string key, string name, string color, Action update) : Observable
{
    private string input = "0";
    public string Key => key;
    public string Name => name;
    public string Color => color;
    public string Input
    {
        get => input;
        set
        {
            if (!Set(ref input, value)) return;
            update();
        }
    }
    public void Assign(decimal n)
    {
        input = n.ToString("#,##0.##", Display.Vi);
        Notify(nameof(Input));
    }
    public decimal Amount => Parse(Input);
    public static decimal Parse(string text)
    {
        var s = text.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, @"^([0-9]+|[0-9]{1,3}(\.[0-9]{3})+)(,[0-9]{1,2})?$") ||
           !decimal.TryParse(s, NumberStyles.Number, Display.Vi, out var amount) || amount > 99999999999999)
            throw new ArgumentException("Nhập số tiền không âm, ví dụ 150000 hoặc 150.000.");
        return amount;
    }
}

public sealed class BranchEditor(IStore store, Branch? original)
    : FormModel(original == null ? "Thêm chi nhánh" : "Chỉnh sửa chi nhánh", "Lưu chi nhánh")
{
    public string BranchName { get; set; } = original?.Name ?? "";
    public string Address { get; set; } = original?.Address ?? "";
    public string StaffPassword { private get; set; } = "";
    public string Hint => original == null ? "Tạo tài khoản Staff cùng chi nhánh mới. Chi nhánh bắt đầu với 0 đơn." :
        $"Tài khoản {original.StaffName} · Nhập mật khẩu để kích hoạt hoặc đổi mật khẩu. Để trống để giữ nguyên.";
    public string Login { get; private set; } = "";
    protected override async Task<bool> CommitAsync()
    {
        var branch = new Branch(original?.Id ?? 0, BranchName, Address).Validate();
        var id = await store.SaveBranchAsync(original, branch, StaffPassword);
        Login = $"staff{id:00}";
        StaffPassword = "";
        return true;
    }
}
