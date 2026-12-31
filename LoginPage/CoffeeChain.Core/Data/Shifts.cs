using LoginPage.Models;

namespace LoginPage.Data;

public sealed partial class SqlStore
{
    private const string StockQuery = """
        SELECT p.Id,p.Name,p.CurrentPrice,p.Photo,p.Illustration,
            p.DailyLimit + CASE WHEN p.Illustration IS NULL THEN 0 ELSE (@id-1)%4 END - COALESCE(s.Sold,0)
        FROM dbo.Products p LEFT JOIN (
            SELECT i.ProductId,SUM(i.Quantity) Sold
            FROM dbo.Orders o JOIN dbo.OrderItems i ON o.Id=i.OrderId
            WHERE o.BranchId=@id AND o.PaidBy IS NOT NULL AND o.PaidAt>=@today AND o.PaidAt<DATEADD(day,1,@today)
            GROUP BY i.ProductId
        ) s ON s.ProductId=p.Id
        WHERE p.IsActivate=1 ORDER BY p.Id;
        """;

    private static async Task<Product[]> Menu(Session db, int id, DateOnly today)
    {
        using var query = db.Query(StockQuery, ("@id", id), ("@today", today));
        await using var r = await query.ExecuteReaderAsync();
        var items = new List<Product>();
        while (await r.ReadAsync())
            items.Add(new(r.GetInt32(0), r.GetString(1), r.GetDecimal(2), true, 0,
                r.IsDBNull(3) ? null : (byte[])r[3], r.IsDBNull(4) ? null : r.GetByte(4), Math.Max(0, r.GetInt32(5))));
        return items.ToArray();
    }

    public Task<int> PayAsync(NewOrder order) => Authorized(false, async db =>
    {
        var branch = User.BranchId!.Value;
        var now = DateTime.UtcNow.AddHours(7);
        Require(order.Day == DateOnly.FromDateTime(now) && order.Lines.Length > 0 &&
            order.Lines.Select(x => x.ProductId).Distinct().Count() == order.Lines.Length);
        await db.Scalar("SELECT Id FROM dbo.Branches WITH(UPDLOCK) WHERE Id=@id", ("@id", branch));
        var menu = (await Menu(db, branch, order.Day)).ToDictionary(x => x.Id);
        foreach (var line in order.Lines)
            if (!menu.TryGetValue(line.ProductId, out var p) || line.Name != p.Name || line.UnitPrice != p.Price ||
                line.Quantity < 1 || line.Quantity > p.Available)
                throw new InvalidOperationException("Giá, thực đơn hoặc số lượng đã thay đổi. Nhấn F5 và kiểm tra giỏ hàng.");
        int id = (int)(await db.Scalar("""
            INSERT dbo.Orders(BranchId,PaidAt,TotalAmount,PaidBy)
            OUTPUT inserted.Id VALUES(@id,@time,@total,@user)
            """, ("@id", branch), ("@time", new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond)),
            ("@total", order.Total), ("@user", User.Id)))!;
        foreach (var line in order.Lines)
            await db.Execute("""
                INSERT dbo.OrderItems(OrderId,ProductId,ProductName,Quantity,UnitPrice)
                VALUES(@id,@pid,@name,@qty,@price)
                """, ("@id", id), ("@pid", line.ProductId), ("@name", line.Name),
                ("@qty", line.Quantity), ("@price", line.UnitPrice));
        return id;
    });

    private static async Task<PaidOrder[]> Pending(Session db, int id, DateOnly day)
    {
        using var cmd = db.Query("""
            SELECT o.Id,o.PaidAt,o.TotalAmount,i.ProductId,i.ProductName,i.Quantity,i.UnitPrice
            FROM dbo.Orders o JOIN dbo.OrderItems i ON o.Id=i.OrderId
            WHERE o.BranchId=@id AND o.ReportId IS NULL AND o.PaidAt>=@day AND o.PaidAt<DATEADD(day,1,@day)
            ORDER BY o.Id DESC,i.Id
            """, ("@id", id), ("@day", day));
        return await ReadOrders(cmd);
    }

    private static async Task<int> LastReport(Session db, int id, DateOnly day) =>
        (int)(await db.Scalar("""
            SELECT ISNULL(MAX(Id),0) FROM dbo.ShiftReports WHERE BranchId=@id AND WorkDate=@day AND SentBy IS NOT NULL
            """, ("@id", id), ("@day", day)))!;

    public Task<Shift> ShiftAsync(DateOnly? day = null) => Authorized(false, async db =>
    {
        var today = Period.VietnamToday;
        var id = User.BranchId!.Value;
        var dates = new SortedSet<DateOnly> { today };
        Branch branch;
        using var cmd = db.Query("""
            SELECT Name,Address FROM dbo.Branches WHERE Id=@id;
            SELECT DISTINCT CAST(PaidAt AS date) FROM dbo.Orders WHERE BranchId=@id AND ReportId IS NULL
            """, ("@id", id));
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            Require(await r.ReadAsync());
            branch = new(id, r.GetString(0), r.GetString(1));
            await r.NextResultAsync();
            while (await r.ReadAsync()) dates.Add(DateOnly.FromDateTime(r.GetDateTime(0)));
        }
        var date = day.HasValue && dates.Contains(day.Value) ? day.Value : dates.Min;
        return new Shift(branch, date, await Menu(db, id, today), await Pending(db, id, date),
            await LastReport(db, id, date), dates.ToArray());
    });

    public Task SubmitAsync(Shift expected, Charges costs, string note) => Authorized(false, async db =>
    {
        var id = User.BranchId!.Value;
        var day = expected.Day;
        costs.Validate();
        Require(expected.Branch.Id == id && day <= Period.VietnamToday && note.Length <= 255);
        await db.Scalar("SELECT Id FROM dbo.Branches WITH(UPDLOCK) WHERE Id=@id", ("@id", id));
        Require(await LastReport(db, id, day) == expected.LastReport);
        var rows = await Pending(db, id, day);
        Require(rows.Select(x => x.Id).SequenceEqual(expected.Pending.Select(x => x.Id)));
        if (rows.Length == 0 && (costs.Cost == 0 || day != Period.VietnamToday))
            throw new ArgumentException("Chưa có đơn hoặc chi phí mới.");
        var report = (int)(await db.Scalar("""
            INSERT dbo.ShiftReports(BranchId,WorkDate,SentBy,StaffCount,Wage,Note)
            OUTPUT inserted.Id VALUES(@id,@day,@uid,@count,@rate,@note)
            """, ("@id", id), ("@day", day), ("@uid", User.Id), ("@count", costs.StaffCount),
            ("@rate", Charges.Rate), ("@note", note.Trim())))!;
        await db.Execute("""
            UPDATE dbo.Orders SET ReportId=@report
            WHERE BranchId=@id AND ReportId IS NULL AND PaidAt>=@day AND PaidAt<DATEADD(day,1,@day);
            INSERT dbo.Expenses(BranchId,ReportId,Category,Amount,ExpenseDate)
            SELECT @id,@report,category,amount,@day FROM
              (VALUES ('STAFF',@staff),('RENT',@rent),('ELECTRICITY',@power),('WATER',@water)) x(category,amount)
            WHERE amount>0
            """, ("@id", id), ("@day", day), ("@report", report), ("@staff", costs.Staff),
            ("@rent", costs.Rent), ("@power", costs.Electricity), ("@water", costs.Water));
        return true;
    });

    public Task<Submission[]> ReportsAsync(Period range) => Authorized(null, async db =>
    {
        using var cmd = db.Query("""
            SELECT s.Id,b.Name,s.WorkDate,s.SentAt,COALESCE(u.Username,N'Lịch sử'),s.StaffCount,s.Wage,
                ISNULL(s.Note,N''),o.n,ISNULL(o.sales,0),ISNULL(e.staff,0),ISNULL(e.rent,0),ISNULL(e.power,0),ISNULL(e.water,0)
            FROM dbo.ShiftReports s JOIN dbo.Branches b ON b.Id=s.BranchId
            LEFT JOIN dbo.Users u ON u.Id=s.SentBy
            CROSS APPLY (SELECT COUNT_BIG(*) n,SUM(TotalAmount) sales FROM dbo.Orders WHERE ReportId=s.Id) o
            CROSS APPLY (SELECT SUM(CASE WHEN Category='STAFF' THEN Amount ELSE 0 END) staff,
                SUM(CASE WHEN Category='RENT' THEN Amount ELSE 0 END) rent,
                SUM(CASE WHEN Category='ELECTRICITY' THEN Amount ELSE 0 END) power,
                SUM(CASE WHEN Category='WATER' THEN Amount ELSE 0 END) water
                FROM dbo.Expenses WHERE ReportId=s.Id) e
            WHERE s.WorkDate BETWEEN @first AND @last AND (@id=0 OR s.BranchId=@id)
            ORDER BY s.WorkDate DESC,CASE WHEN s.SentBy IS NULL THEN 1 ELSE 0 END,s.SentAt DESC,s.Id DESC
            """, ("@id", User.BranchId ?? 0), ("@first", range.First), ("@last", range.Last));
        await using var r = await cmd.ExecuteReaderAsync();
        var rows = new List<Submission>();
        while (await r.ReadAsync())
            rows.Add(new(r.GetInt32(0), r.GetString(1), DateOnly.FromDateTime(r.GetDateTime(2)), r.GetDateTime(3),
                r.GetString(4), r.IsDBNull(5) ? null : r.GetInt32(5), r.IsDBNull(6) ? null : r.GetDecimal(6),
                r.GetString(7), new Totals(r.GetInt64(8), r.GetDecimal(9), r.GetDecimal(10),
                    r.GetDecimal(11), r.GetDecimal(12), r.GetDecimal(13))));
        return rows.ToArray();
    });

    public Task<PaidOrder[]> ReceiptsAsync(int reportId) => Authorized(null, async db =>
    {
        using var cmd = db.Query("""
            SELECT o.Id,o.PaidAt,o.TotalAmount,i.ProductId,i.ProductName,i.Quantity,i.UnitPrice
            FROM dbo.Orders o LEFT JOIN dbo.OrderItems i ON i.OrderId=o.Id
            WHERE o.ReportId=@report AND (@id=0 OR o.BranchId=@id)
            ORDER BY o.PaidAt DESC,o.Id DESC,i.Id
            """, ("@id", User.BranchId ?? 0), ("@report", reportId));
        return await ReadOrders(cmd);
    });
}
