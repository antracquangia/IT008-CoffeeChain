USE CoffeeChainDb;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    IF EXISTS (SELECT 1 FROM dbo.Branches WITH (UPDLOCK,HOLDLOCK))
       OR EXISTS (SELECT 1 FROM dbo.Products WITH (UPDLOCK,HOLDLOCK))
    BEGIN
        COMMIT;
        RETURN;
    END;

    DECLARE @today date = CONVERT(date,DATEADD(hour,7,SYSUTCDATETIME()));
    DECLARE @b TABLE (n int PRIMARY KEY, Name nvarchar(120), Address nvarchar(255), volume int);
    INSERT @b VALUES
        (1,N'Quận 1',N'12 Nguyễn Huệ, Quận 1',114),
        (2,N'Thảo Điền',N'28 Xuân Thủy, TP. Thủ Đức',97),
        (3,N'Bình Thạnh',N'105 Điện Biên Phủ, Bình Thạnh',86),
        (4,N'Phú Nhuận',N'44 Phan Xích Long, Phú Nhuận',72),
        (5,N'Bình Dương',N'Tân Lập/9/10 ĐT 743 Đông Hòa',60),
        (6,N'Quận 10',N'11 Sư Vạn Hạnh, Hòa Hưng',79);

    INSERT dbo.Branches(Name,Address) SELECT Name,Address FROM @b ORDER BY n;

    DECLARE @p TABLE (n int PRIMARY KEY, Name nvarchar(120), Price int, Available bit);
    INSERT @p VALUES
        (1,N'Americano',39000,1),(2,N'Cappuccino',49000,1),(3,N'Latte',49000,1),
        (4,N'Cold Brew',45000,1),(5,N'Trà đào',42000,1),(6,N'Mocha',52000,1),
        (7,N'Espresso',35000,1),(8,N'Bạc xỉu',42000,0);
    INSERT dbo.Products(Name,CurrentPrice,IsActivate,Illustration,DailyLimit)
        SELECT Name,Price,Available,n,CHOOSE(n,24,18,18,16,22,12,20,16) FROM @p ORDER BY n;

    DECLARE @numbers TABLE (n int PRIMARY KEY);
    WITH numbers AS (SELECT 0 n UNION ALL SELECT n+1 FROM numbers WHERE n<220)
    INSERT @numbers SELECT n FROM numbers OPTION (MAXRECURSION 221);

    SELECT b.Id BranchId, s.n site, s.volume, a.n age, DATEADD(day,-a.n,@today) d,
        CAST(ROUND(s.volume *
          CASE a.n WHEN 6 THEN 0.968 WHEN 5 THEN 1.203 WHEN 4 THEN 1.029
            WHEN 3 THEN 1.130 WHEN 2 THEN 1.105 WHEN 1 THEN 1.135 WHEN 0 THEN 1.122
            ELSE 1.09 + 0.09*SIN(a.n*0.91)+0.06*COS(s.n*2+a.n) END
          * (1+0.018*SIN(a.n+2*s.n)),0) AS int) num,
        CASE a.n WHEN 6 THEN 1.395 WHEN 5 THEN 1.325 WHEN 4 THEN 1.208
          WHEN 3 THEN 1.07 WHEN 2 THEN 0.884 WHEN 1 THEN 0.659 WHEN 0 THEN 0.461
          ELSE 1.0+0.065*COS(a.n*0.91+s.n) END costScale
    INTO #days FROM @b s JOIN dbo.Branches b ON s.Name=b.Name
    CROSS JOIN @numbers a WHERE a.n<90;

    INSERT dbo.ShiftReports(BranchId,WorkDate,SentAt,Note)
        SELECT BranchId,d,DATEADD(hour,22,CAST(d AS datetime2)),N'Dữ liệu mẫu' FROM #days;
    INSERT dbo.Expenses(BranchId,Category,Amount,ExpenseDate,ReportId)
        SELECT d.BranchId,c.category,ROUND(c.rate*d.volume*d.costScale,-3),d.d,r.Id
        FROM #days d JOIN dbo.ShiftReports r ON d.BranchId=r.BranchId AND r.WorkDate=d.d CROSS JOIN (VALUES ('STAFF',15800),('RENT',11200),('ELECTRICITY',2600),('WATER',980)) c(category,rate);

    SELECT d.BranchId, DATEADD(second,25200+o.n*249,CONVERT(datetime2(0),d.d)) PaidAt,
           d.age, o.n + d.site*257+d.age*1337 code
    INTO #tickets FROM #days d JOIN @numbers o ON o.n<d.num;

    WITH parts AS (
        SELECT t.*,j.n positionIdx, CONVERT(bigint,ABS(SIN(t.code*12.9898))*1000003)%100 mix,
            CONVERT(bigint,ABS(SIN(t.code*9.134+83))*1000013)%100 basket
        FROM #tickets t CROSS JOIN (VALUES(0),(1),(2)) j(n)
    ), choices AS (
        SELECT *, CASE WHEN mix<22 THEN 0 WHEN mix<41 THEN 1 WHEN mix<57 THEN 2
            WHEN mix<71 THEN 3 WHEN mix<83 THEN 4 WHEN mix<92 THEN 5
            WHEN mix<96 OR age<7 THEN 6 ELSE 7 END firstChoice
        FROM parts WHERE positionIdx=0 OR (positionIdx=1 AND basket<17) OR (positionIdx=2 AND basket<3)
    )
    SELECT c.BranchId,c.PaidAt, p.Id ProductId, p.CurrentPrice UnitPrice,
        CASE WHEN CONVERT(bigint,ABS(COS(c.code*3.823+c.positionIdx*21))*1000031)%20=0 THEN 2 ELSE 1 END Quantity
    INTO #lines FROM choices c JOIN @p m ON m.n=1+(firstChoice+positionIdx)%CASE WHEN age<7 THEN 7 ELSE 8 END
    JOIN dbo.Products p ON p.Name=m.Name;

    INSERT dbo.Orders(BranchId,TotalAmount,PaidAt,ReportId)
        SELECT l.BranchId,SUM(Quantity*UnitPrice),PaidAt,r.Id FROM #lines l JOIN dbo.ShiftReports r
            ON l.BranchId=r.BranchId AND r.WorkDate=CAST(l.PaidAt AS date) GROUP BY l.BranchId,PaidAt,r.Id;
    INSERT dbo.OrderItems(OrderId,ProductId,Quantity,UnitPrice,ProductName)
        SELECT o.Id,l.ProductId,l.Quantity,l.UnitPrice,p.Name FROM #lines l JOIN dbo.Products p ON p.Id=l.ProductId
        JOIN dbo.Orders o ON o.BranchId=l.BranchId AND o.PaidAt=l.PaidAt;

    DROP TABLE #lines,#tickets,#days;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
