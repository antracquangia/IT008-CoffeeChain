using LoginPage.Data;

namespace LoginPage.ViewModels;

public interface IPasswordInput
{
    string ReadAndClear();
    string ReadStaff();
}

public sealed class LoginViewModel : WorkModel
{
    private bool setup;
    public bool Setup => setup;
    private string username = "admin";
    private readonly Func<string, ICoffeeStore> factory;
    public event Action<IStore, string>? Authenticated;
    public string Username { get => username; set => Set(ref username, value); }
    public bool CanChooseServer => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COFFEECHAIN_SQL"));
    public string[] Instances { get; } = [@"(localdb)\MSSQLLocalDB", @".\SQLEXPRESS", "localhost"];
    public string Server { get; set; } = @"(localdb)\MSSQLLocalDB";
    public string Heading => setup ? "Tạo quản trị viên" : "Chào mừng trở lại";
    public string Hint => setup ? "Tạo CoffeeChainDb và dữ liệu mẫu trên máy chủ trống. Đặt mật khẩu từ 8 ký tự." : "Dùng tài khoản Admin hoặc Staff của chi nhánh.";
    public string ButtonLabel => setup ? "Khởi tạo và đăng nhập" : "Đăng nhập";
    public string SwitchLabel => setup ? "Đã có tài khoản? Đăng nhập" : "Thiết lập lần đầu";
    public Command Login { get; }
    public Command Switch { get; }

    public LoginViewModel(Func<string, ICoffeeStore> factory)
    {
        this.factory = factory;
        Login = Work(async input =>
        {
            if (input is not IPasswordInput box) return;
            var password = box.ReadAndClear();
            var name = Username.Trim();
            if (name.Length is 0 or > 50 || string.IsNullOrWhiteSpace(password))
                throw new ArgumentException("Nhập tên đăng nhập và mật khẩu.");
            var store = this.factory(Server);
            if (setup) await store.InitializeAsync(name, password, box.ReadStaff());
            if (!await store.AuthenticateAsync(name, password))
                throw new ArgumentException("Tên đăng nhập hoặc mật khẩu không đúng.");
            SetSetup(false);
            Authenticated?.Invoke(store, name);
        });
        Switch = new Command(input =>
        {
            (input as IPasswordInput)?.ReadAndClear();
            (input as IPasswordInput)?.ReadStaff();
            SetSetup(!setup);
        });
    }

    private void SetSetup(bool value)
    {
        setup = value;
        Error = "";
        Notify(nameof(Setup), nameof(Heading), nameof(Hint), nameof(ButtonLabel), nameof(SwitchLabel));
    }
}
