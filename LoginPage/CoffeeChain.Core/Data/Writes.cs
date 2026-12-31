using LoginPage.Models;

namespace LoginPage.Data;

public sealed partial class SqlStore
{
    private static async Task CheckProduct(Session db, Product product)
    {
        using var cmd = db.Query("SELECT Name,CurrentPrice,IsActivate,Photo FROM dbo.Products WITH(UPDLOCK) WHERE Id=@id", ("@id", product.Id));
        await using var reader = await cmd.ExecuteReaderAsync();
        Require(await reader.ReadAsync() && reader.GetString(0) == product.Name &&
                reader.GetDecimal(1) == product.Price && reader.GetBoolean(2) == product.IsActivate &&
                (reader.IsDBNull(3) ? product.Photo == null : ((byte[])reader[3]).SequenceEqual(product.Photo ?? [])));
    }

    public Task SaveProductAsync(Product? original, Product product) => Authorized(true, async db =>
    {
        product = product.Validate();
        if (product.Photo?.Length > 10485760) throw new ArgumentException("Ảnh tối đa 10 MB.");
        if (original != null) await CheckProduct(db, original);
        Require((original?.Id ?? 0) == product.Id);
        if (await db.Scalar("SELECT 1 FROM dbo.Products WHERE Name=@name AND Id<>@id",
            ("@name", product.Name), ("@id", product.Id)) != null)
            throw new ArgumentException("Tên sản phẩm này đã được sử dụng.");
        await db.Execute(original == null ?
            "INSERT dbo.Products(Name,CurrentPrice,IsActivate,Photo) VALUES(@name,@price,@active,@photo)" :
            "UPDATE dbo.Products SET Name=@name,CurrentPrice=@price,IsActivate=@active,Photo=@photo WHERE Id=@id",
            ("@name", product.Name), ("@price", product.Price), ("@active", product.IsActivate), ("@photo", product.Photo ?? Array.Empty<byte>()), ("@id", product.Id));
        return true;
    });

    public Task DeleteProductAsync(Product product) => Authorized(true, async db =>
    {
        await CheckProduct(db, product);
        if (await db.Scalar("SELECT TOP 1 1 FROM dbo.OrderItems WHERE ProductId=@id", ("@id", product.Id)) != null)
            throw new InvalidOperationException("Món đã xuất hiện trong đơn hàng. Chọn Ngừng bán để giữ lịch sử.");
        await db.Execute("DELETE dbo.Products WHERE Id=@id", ("@id", product.Id));
        return true;
    });

    private static async Task CheckBranch(Session db, BranchHistory original)
    {
        var latest = await ReadHistory(db, original.Branch.Id);
        Require(latest.Branch == original.Branch && latest.Orders.SequenceEqual(original.Orders)
            && latest.Expenses.SequenceEqual(original.Expenses) && latest.Pending.SequenceEqual(original.Pending));
    }

    public Task DeleteAsync(BranchHistory original) => Authorized(true, async db =>
    {
        await CheckBranch(db, original);
        await db.Execute("""
            DELETE i FROM dbo.OrderItems i JOIN dbo.Orders o ON i.OrderId=o.Id WHERE o.BranchId=@id;
            DELETE dbo.Orders WHERE BranchId=@id;
            DELETE dbo.Expenses WHERE BranchId=@id;
            DELETE dbo.ShiftReports WHERE BranchId=@id;
            DELETE dbo.Users WHERE BranchId=@id;
            DELETE dbo.Branches WHERE Id=@id;
            """, ("@id", original.Branch.Id));
        return true;
    });

    public Task<int> SaveBranchAsync(Branch? original, Branch branch, string password) => Authorized(true, async db =>
    {
        var b = branch.Validate();
        Require((original?.Id ?? 0) == b.Id);
        if (await db.Scalar("SELECT 1 FROM dbo.Branches WHERE Name=@name AND Id<>@id",
            ("@name", b.Name), ("@id", b.Id)) != null)
            throw new ArgumentException("Tên chi nhánh đã tồn tại.");
        int id;
        if (original == null)
        {
            id = (int)(await db.Scalar("INSERT dbo.Branches(Name,Address) OUTPUT inserted.Id VALUES(@name,@address)",
                ("@name", b.Name), ("@address", b.Address)))!;
        }
        else
        {
            id = original.Id;
            Require(await db.Scalar("""
                UPDATE dbo.Branches SET Name=@name,Address=@address OUTPUT inserted.Id
                WHERE Id=@id AND Name=@old AND Address=@was
                """, ("@name", b.Name), ("@address", b.Address), ("@old", original.Name),
                ("@was", original.Address), ("@id", id)) != null);
        }
        if (password.Length > 0 || original == null) await SetStaff(db, id, password);
        return id;
    });
}
