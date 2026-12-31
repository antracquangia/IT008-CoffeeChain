using LoginPage.Models;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace LoginPage.Data;

public sealed partial class SqlStore
{
    private static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 600000, HashAlgorithmName.SHA256, 32);
        return string.Join('$', "PBKDF2-SHA256", "600000", Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    private static bool Verify(string password, string? encoded)
    {
        var parts = encoded?.Split('$');
        var valid = parts is ["PBKDF2-SHA256", "600000", _, _];
        try
        {
            var salt = valid ? Convert.FromBase64String(parts![2]) : new byte[16];
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 600000, HashAlgorithmName.SHA256, 32);
            return valid && CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts![3]));
        }
        catch (FormatException) { return false; }
    }

    private Account? user;
    public Account User => user ?? throw new InvalidOperationException("Vui lòng đăng nhập.");

    public async Task<bool> AuthenticateAsync(string username, string password)
    {
        user = null;
        var name = username.Trim();
        var value = await Run(db => db.Scalar("SELECT PasswordHash FROM dbo.Users WHERE Username=@name", ("@name", name)));
        if (!await Task.Run(() => Verify(password, value as string))) return false;
        user = await Run(async db =>
        {
            if (await db.Scalar("SELECT COL_LENGTH('dbo.Orders','ReportId')") is DBNull)
                foreach (var batch in Script("Schema.sql").Skip(1)) await db.Execute(batch);
            using var cmd = db.Query("SELECT Id,Username,BranchId FROM dbo.Users WHERE Username=@name AND PasswordHash=@hash",
                ("@name", name), ("@hash", value!));
            await using var r = await cmd.ExecuteReaderAsync();
            Require(await r.ReadAsync());
            return new Account(r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt32(2));
        });
        return true;
    }

    private static void CheckPassword(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length is < 8 or > 128)
            throw new ArgumentException("Mật khẩu phải có từ 8 đến 128 ký tự.");
    }

    private static string[] Script(string name)
    {
        using var stream = typeof(SqlStore).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return Regex.Split(reader.ReadToEnd(), @"(?im)^\s*GO\s*$")
            .Select(b => b.Trim()).Where(b => b.Length > 0 && !b.StartsWith("USE ", StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public async Task InitializeAsync(string username, string password, string staffPassword)
    {
        username = username.Trim();
        if (username.Length is 0 or > 50 || password.Length is < 8 or > 128 || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Nhập tên quản trị viên và mật khẩu từ 8 đến 128 ký tự.");
        CheckPassword(staffPassword);
        if (password == staffPassword) throw new ArgumentException("Dùng mật khẩu riêng cho nhân viên.");
        if (Regex.IsMatch(username, @"^staff[0-9]+$", RegexOptions.IgnoreCase))
            throw new ArgumentException("Tên dạng staff01 dành cho nhân viên.");
        var settings = new SqlConnectionStringBuilder(connectionString);
        if (!settings.InitialCatalog.Equals("CoffeeChainDb", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Chức năng khởi tạo chỉ áp dụng cho CoffeeChainDb.");
        var schema = Script("Schema.sql");
        settings.InitialCatalog = "master";
        await using (var connection = new SqlConnection(settings.ConnectionString))
        {
            await connection.OpenAsync();
            using var create = new SqlCommand(schema[0], connection);
            await create.ExecuteNonQueryAsync();
        }
        using var pool = new SqlConnection(connectionString);
        SqlConnection.ClearPool(pool);
        var hash = await Task.Run(() => Hash(password));
        await Run(async db =>
        {
            foreach (var batch in schema.Skip(1)) await db.Execute(batch);
            if (await db.Scalar("SELECT TOP 1 1 FROM dbo.Users WITH(UPDLOCK,HOLDLOCK)") != null)
                throw new InvalidOperationException("Đã có quản trị viên. Hãy chọn Đăng nhập.");
            if (await db.Scalar("SELECT COL_LENGTH('dbo.Products','IsActivate')") is DBNull)
                throw new InvalidOperationException("Database thiếu Products.IsActivate. Kiểm tra phiên bản SQL của repo.");
            foreach (var batch in Script("Seed.sql")) await db.Execute(batch);
            await db.Execute("INSERT dbo.Users(Username,PasswordHash) VALUES(@name,@hash)", ("@name", username), ("@hash", hash));
            var ids = new List<int>();
            using var list = db.Query("SELECT Id FROM dbo.Branches");
            await using (var r = await list.ExecuteReaderAsync())
                while (await r.ReadAsync()) ids.Add(r.GetInt32(0));
            foreach (var id in ids) await SetStaff(db, id, staffPassword);
            return true;
        });
    }

    private static async Task SetStaff(Session db, int id, string password)
    {
        CheckPassword(password);
        var hash = await Task.Run(() => Hash(password));
        await db.Execute("""
            UPDATE dbo.Users SET PasswordHash=@hash WHERE BranchId=@id;
            IF @@ROWCOUNT=0 INSERT dbo.Users(Username,PasswordHash,Role,BranchId)
                VALUES(@name,@hash,'STAFF',@id);
            """, ("@name", $"staff{id:00}"), ("@hash", hash), ("@id", id));
    }
}
