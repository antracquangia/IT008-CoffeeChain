using System.Data;
using LoginPage.Models;
using Microsoft.Data.SqlClient;

namespace LoginPage.Data;

public sealed partial class SqlStore(string connectionString) : ICoffeeStore
{
    public static string Connection(string instance)
    {
        var configured = Environment.GetEnvironmentVariable("COFFEECHAIN_SQL");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        return new SqlConnectionStringBuilder
        {
            DataSource = instance,
            InitialCatalog = "CoffeeChainDb",
            IntegratedSecurity = true,
            TrustServerCertificate = true,
            ConnectTimeout = 15,
            ApplicationName = "CoffeeChain"
        }.ConnectionString;
    }

    private sealed class Session(SqlConnection connection, SqlTransaction transaction)
    {
        public SqlConnection Connection => connection;
        public SqlTransaction Transaction => transaction;
        public SqlCommand Query(string sql, params (string Name, object Value)[] parameters)
        {
            var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 90 };
            foreach (var (key, value) in parameters)
            {
                if (value is DateOnly date) command.Parameters.Add(key, SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
                else if (value is byte[] bytes)
                    command.Parameters.Add(key, SqlDbType.VarBinary, -1).Value = bytes.Length == 0 ? DBNull.Value : bytes;
                else if (value is decimal amount)
                {
                    var param = command.Parameters.Add(key, SqlDbType.Decimal);
                    param.Precision = 18;
                    param.Scale = 2;
                    param.Value = amount;
                }
                else command.Parameters.AddWithValue(key, value);
            }
            return command;
        }
        public async Task Execute(string sql, params (string Name, object Value)[] parameters)
        {
            using var command = Query(sql, parameters);
            await command.ExecuteNonQueryAsync();
        }
        public async Task<object?> Scalar(string sql, params (string Name, object Value)[] parameters)
        {
            using var command = Query(sql, parameters);
            return await command.ExecuteScalarAsync();
        }
    }

    private async Task<T> Run<T>(Func<Session, Task<T>> action)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable).ConfigureAwait(false);
        var result = await action(new Session(connection, transaction));
        await transaction.CommitAsync();
        return result;
    }

    private Task<T> Authorized<T>(bool? admin, Func<Session, Task<T>> work)
    {
        var account = User;
        if (admin.HasValue && account.Admin != admin)
            throw new InvalidOperationException("Tài khoản không có quyền thực hiện thao tác này.");
        return Run(async db =>
        {
            var valid = await db.Scalar("""
                SELECT 1 FROM dbo.Users WHERE Id=@uid AND Username=@name AND
                    ((Role='ADMIN' AND @branch=0) OR (Role='STAFF' AND BranchId=@branch))
                """, ("@uid", account.Id), ("@name", account.Username), ("@branch", account.BranchId ?? 0));
            if (valid == null) throw new InvalidOperationException("Tài khoản không còn hoạt động. Hãy đăng xuất.");
            return await work(db);
        });
    }

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Dữ liệu đã thay đổi. Đóng hộp thoại và nhấn F5 để tải lại.");
    }

    public Task<Dashboard> LoadAsync(Period range) => Authorized(true, async db =>
    {
        using var cmd = db.Query("""
            SELECT Id,Name,Address FROM dbo.Branches ORDER BY Id;
            SELECT BranchId,CONVERT(date,PaidAt),COUNT_BIG(*),SUM(TotalAmount)
            FROM dbo.Orders WHERE ReportId IS NOT NULL AND PaidAt>=@start AND PaidAt<@end
            GROUP BY BranchId,CONVERT(date,PaidAt);
            SELECT BranchId,ExpenseDate,
                SUM(CASE WHEN Category='STAFF' THEN Amount ELSE 0 END),
                SUM(CASE WHEN Category='RENT' THEN Amount ELSE 0 END),
                SUM(CASE WHEN Category='ELECTRICITY' THEN Amount ELSE 0 END),
                SUM(CASE WHEN Category='WATER' THEN Amount ELSE 0 END)
            FROM dbo.Expenses WHERE ExpenseDate>=@start AND ExpenseDate<@end
            GROUP BY BranchId,ExpenseDate;
            SELECT p.Id,p.Name,p.CurrentPrice,p.IsActivate,COALESCE(t.Sold,0),p.Photo,p.Illustration
            FROM dbo.Products p LEFT JOIN (
                SELECT i.ProductId,SUM(CONVERT(bigint,i.Quantity)) Sold FROM dbo.OrderItems i
                JOIN dbo.Orders o ON o.Id=i.OrderId WHERE o.ReportId IS NOT NULL AND o.PaidAt>=@start AND o.PaidAt<@end
                GROUP BY i.ProductId
            ) t ON p.Id=t.ProductId ORDER BY p.Id;
            """, ("@start", range.First), ("@end", range.Last.AddDays(1)));
        var branches = new List<Branch>();
        var entries = new List<LedgerEntry>();
        var products = new List<Product>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) branches.Add(new(r.GetInt32(0), r.GetString(1), r.GetString(2)));
        await r.NextResultAsync();
        while (await r.ReadAsync()) entries.Add(new(r.GetInt32(0), DateOnly.FromDateTime(r.GetDateTime(1)),
            new Totals(r.GetInt64(2), r.GetDecimal(3), 0, 0, 0, 0)));
        await r.NextResultAsync();
        while (await r.ReadAsync()) entries.Add(new(r.GetInt32(0), DateOnly.FromDateTime(r.GetDateTime(1)),
            new Totals(0, 0, r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5))));
        await r.NextResultAsync();
        while (await r.ReadAsync()) products.Add(new(r.GetInt32(0), r.GetString(1), r.GetDecimal(2), r.GetBoolean(3), r.GetInt64(4),
            r.IsDBNull(5) ? null : (byte[])r[5], r.IsDBNull(6) ? null : r.GetByte(6)));
        return new Dashboard(new Report(range, branches, entries), products);
    });

    public Task<BranchHistory> HistoryAsync(int branchId) => Authorized(true, db => ReadHistory(db, branchId));

    private static async Task<BranchHistory> ReadHistory(Session db, int id)
    {
        using var command = db.Query("""
            SELECT Name,Address FROM dbo.Branches WHERE Id=@id;
            SELECT Id,PaidAt,TotalAmount FROM dbo.Orders WHERE BranchId=@id AND ReportId IS NOT NULL ORDER BY Id;
            SELECT Id,ExpenseDate,Category,Amount FROM dbo.Expenses WHERE BranchId=@id ORDER BY Id;
            SELECT Id FROM dbo.Orders WHERE BranchId=@id AND ReportId IS NULL ORDER BY Id;
            """, ("@id", id));
        await using var r = await command.ExecuteReaderAsync();
        Require(await r.ReadAsync());
        var branch = new Branch(id, r.GetString(0), r.GetString(1));
        var orders = new List<Receipt>();
        var expenses = new List<Expense>();
        await r.NextResultAsync();
        while (await r.ReadAsync()) orders.Add(new(r.GetInt32(0), DateOnly.FromDateTime(r.GetDateTime(1)), r.GetDecimal(2)));
        await r.NextResultAsync();
        while (await r.ReadAsync()) expenses.Add(new(r.GetInt32(0), DateOnly.FromDateTime(r.GetDateTime(1)), r.GetString(2), r.GetDecimal(3)));
        var pending = new List<int>();
        await r.NextResultAsync();
        while (await r.ReadAsync()) pending.Add(r.GetInt32(0));
        return new(branch, orders.ToArray(), expenses.ToArray(), pending.ToArray());
    }

    public Task<IReadOnlyList<PaidOrder>> OrdersAsync(int branchId, Period range, int offset) =>
        Authorized<IReadOnlyList<PaidOrder>>(true, async db =>
    {
        using var command = db.Query("""
            WITH page AS (
                SELECT Id,PaidAt,TotalAmount FROM dbo.Orders
                WHERE BranchId=@id AND ReportId IS NOT NULL AND PaidAt>=@start AND PaidAt<@end
                ORDER BY PaidAt DESC, Id DESC OFFSET @offset ROWS FETCH NEXT 8 ROWS ONLY
            )
            SELECT o.Id,o.PaidAt,o.TotalAmount,i.ProductId,i.ProductName,i.Quantity,i.UnitPrice
            FROM page o LEFT JOIN dbo.OrderItems i ON i.OrderId=o.Id
            ORDER BY o.PaidAt DESC,o.Id DESC,i.Id
            """, ("@id", branchId), ("@start", range.First), ("@end", range.Last.AddDays(1)), ("@offset", offset));
        return await ReadOrders(command);
    });

    private static async Task<PaidOrder[]> ReadOrders(SqlCommand command)
    {
        await using var r = await command.ExecuteReaderAsync();
        var orders = new List<PaidOrder>();
        var lines = new List<OrderItem>();
        while (await r.ReadAsync())
        {
            if (orders.Count == 0 || orders[^1].Id != r.GetInt32(0))
            {
                lines = [];
                orders.Add(new(r.GetInt32(0), r.GetDateTime(1), r.GetDecimal(2), lines));
            }
            if (!r.IsDBNull(3)) lines.Add(new(r.GetInt32(3), r.GetString(4), r.GetInt32(5), r.GetDecimal(6)));
        }
        return orders.ToArray();
    }
}
