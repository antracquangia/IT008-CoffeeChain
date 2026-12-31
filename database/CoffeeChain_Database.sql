IF DB_ID(N'CoffeeChainDb') IS NULL
BEGIN
    CREATE DATABASE CoffeeChainDb;
END
GO

USE CoffeeChainDb;
GO
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID('dbo.Branches','U') IS NULL
CREATE TABLE dbo.Branches
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_Branches PRIMARY KEY,
    Name NVARCHAR(120) NOT NULL,
    Address NVARCHAR(255) NOT NULL
);
GO

IF OBJECT_ID('dbo.Users','U') IS NULL
CREATE TABLE dbo.Users
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_Users PRIMARY KEY,
    Username NVARCHAR(50) NOT NULL UNIQUE,
    PasswordHash NVARCHAR(255) NOT NULL
);
GO

IF OBJECT_ID('dbo.Products','U') IS NULL
CREATE TABLE dbo.Products
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_Products PRIMARY KEY,

    Name NVARCHAR(120) NOT NULL,

    CurrentPrice DECIMAL(18,2) NOT NULL,

    IsActivate BIT NOT NULL CONSTRAINT DF_Products_IsActivate DEFAULT (1),

    CONSTRAINT CK_Products_CurrentPrice
        CHECK (CurrentPrice >= 0)
);
GO

IF OBJECT_ID('dbo.Orders','U') IS NULL
CREATE TABLE dbo.Orders
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_Orders PRIMARY KEY,
    BranchId INT NOT NULL,
    TotalAmount DECIMAL(18,2) NOT NULL
        CONSTRAINT DF_Orders_TotalAmount DEFAULT (0),
    PaidAt DATETIME2(0) NOT NULL,

    CONSTRAINT CK_Orders_TotalAmount CHECK (TotalAmount >= 0),
    CONSTRAINT FK_Orders_Branches
        FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Orders') AND name='IX_Orders_Branch_PaidAt')
CREATE INDEX IX_Orders_Branch_PaidAt ON dbo.Orders(BranchId, PaidAt);
GO

IF OBJECT_ID('dbo.OrderItems','U') IS NULL
CREATE TABLE dbo.OrderItems
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_OrderItems PRIMARY KEY,
    OrderId INT NOT NULL,
    ProductId INT NOT NULL,
    Quantity INT NOT NULL,
    UnitPrice DECIMAL(18,2) NOT NULL,

    CONSTRAINT CK_OrderItems_Quantity CHECK (Quantity > 0),
    CONSTRAINT CK_OrderItems_UnitPrice CHECK (UnitPrice >= 0),
    CONSTRAINT FK_OrderItems_Orders
        FOREIGN KEY (OrderId) REFERENCES dbo.Orders(Id),
    CONSTRAINT FK_OrderItems_Products
        FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.OrderItems') AND name='IX_OrderItems_OrderId')
CREATE INDEX IX_OrderItems_OrderId ON dbo.OrderItems(OrderId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.OrderItems') AND name='IX_OrderItems_ProductId')
CREATE INDEX IX_OrderItems_ProductId ON dbo.OrderItems(ProductId);
GO

IF OBJECT_ID('dbo.Expenses','U') IS NULL
CREATE TABLE dbo.Expenses
(
    Id INT IDENTITY(1,1) NOT NULL
        CONSTRAINT PK_Expenses PRIMARY KEY,
    BranchId INT NOT NULL,
    Category VARCHAR(20) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    ExpenseDate DATE NOT NULL,
    Note NVARCHAR(255) NULL,
    UpdatedAt DATETIME2(0) NULL,

    CONSTRAINT CK_Expenses_Category
        CHECK (Category IN ('ELECTRICITY', 'WATER', 'RENT', 'STAFF')),
    CONSTRAINT CK_Expenses_Amount CHECK (Amount > 0),
    CONSTRAINT FK_Expenses_Branches
        FOREIGN KEY (BranchId) REFERENCES dbo.Branches(Id)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Expenses') AND name='IX_Expenses_Branch_ExpenseDate')
CREATE INDEX IX_Expenses_Branch_ExpenseDate ON dbo.Expenses(BranchId, ExpenseDate);
GO


IF COL_LENGTH('dbo.Users','Role') IS NULL
    ALTER TABLE dbo.Users ADD Role varchar(8) NOT NULL CONSTRAINT DF_Users_Role DEFAULT 'ADMIN',
        BranchId int NULL CONSTRAINT FK_Users_Branch REFERENCES dbo.Branches(Id);
IF COL_LENGTH('dbo.Products','IsActivate') IS NULL
    ALTER TABLE dbo.Products ADD IsActivate bit NOT NULL CONSTRAINT DF_Products_IsActivate DEFAULT 1;
IF COL_LENGTH('dbo.Products','Photo') IS NULL
    ALTER TABLE dbo.Products ADD Photo varbinary(max) NULL, Illustration tinyint NULL,
        DailyLimit int NOT NULL CONSTRAINT DF_Products_Limit DEFAULT 20 CHECK (DailyLimit BETWEEN 1 AND 999);
IF COL_LENGTH('dbo.OrderItems','ProductName') IS NULL
    ALTER TABLE dbo.OrderItems ADD ProductName nvarchar(120) NULL;
GO
IF OBJECT_ID('dbo.CK_Users_Role') IS NULL
    ALTER TABLE dbo.Users ADD CONSTRAINT CK_Users_Role CHECK
        ((Role='ADMIN' AND BranchId IS NULL) OR (Role='STAFF' AND BranchId IS NOT NULL));
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Users') AND name='UX_Staff_Branch')
    CREATE UNIQUE INDEX UX_Staff_Branch ON dbo.Users(BranchId) WHERE BranchId IS NOT NULL;

UPDATE i SET ProductName=p.Name FROM dbo.OrderItems i JOIN dbo.Products p ON p.Id=i.ProductId
    WHERE i.ProductName IS NULL;
IF COLUMNPROPERTY(OBJECT_ID('dbo.OrderItems'),'ProductName','AllowsNull')=1
    ALTER TABLE dbo.OrderItems ALTER COLUMN ProductName nvarchar(120) NOT NULL;
GO
IF OBJECT_ID('dbo.ShiftReports','U') IS NULL
BEGIN
    CREATE TABLE dbo.ShiftReports(
        Id int IDENTITY PRIMARY KEY,
        BranchId int NOT NULL REFERENCES dbo.Branches(Id),
        WorkDate date NOT NULL,
        SentAt datetime2(0) NOT NULL DEFAULT DATEADD(hour,7,SYSUTCDATETIME()),
        SentBy int NULL REFERENCES dbo.Users(Id),
        StaffCount int NULL CHECK (StaffCount BETWEEN 0 AND 999),
        Wage decimal(18,2) NULL CHECK (Wage>0),
        Note nvarchar(255) NULL,
        CONSTRAINT UQ_ReportBranch UNIQUE(Id,BranchId),
        CONSTRAINT CK_ReportSender CHECK (
            (SentBy IS NULL AND StaffCount IS NULL AND Wage IS NULL) OR
            (SentBy IS NOT NULL AND StaffCount IS NOT NULL AND Wage IS NOT NULL))
    );
    CREATE INDEX IX_Reports_ByDate ON dbo.ShiftReports(BranchId,WorkDate,Id);
    CREATE UNIQUE INDEX UX_Report_Imported ON dbo.ShiftReports(BranchId,WorkDate) WHERE SentBy IS NULL;
END
GO
IF COL_LENGTH('dbo.Orders','ReportId') IS NULL
BEGIN
    ALTER TABLE dbo.Orders ADD ReportId int NULL, PaidBy int NULL REFERENCES dbo.Users(Id);
    ALTER TABLE dbo.Expenses ADD ReportId int NULL;
END
GO
IF OBJECT_ID('dbo.FK_Orders_Report') IS NULL
BEGIN
    UPDATE p SET Illustration=s.n,DailyLimit=s.lim
    FROM dbo.Products p JOIN (VALUES (1,N'Americano',24),(2,N'Cappuccino',18),(3,N'Latte',18),
        (4,N'Cold Brew',16),(5,N'Trà đào',22),(6,N'Mocha',12),(7,N'Espresso',20),(8,N'Bạc xỉu',16))
        s(n,label,lim) ON s.label=p.Name;

    INSERT dbo.ShiftReports(BranchId,WorkDate,SentAt,Note)
        SELECT BranchId,d,DATEADD(hour,22,CAST(d AS datetime2)),N'Dữ liệu trước nâng cấp'
        FROM (SELECT BranchId,CAST(PaidAt AS date) d FROM dbo.Orders
              UNION SELECT BranchId,ExpenseDate FROM dbo.Expenses) days;
    UPDATE o SET ReportId=r.Id FROM dbo.Orders o JOIN dbo.ShiftReports r
        ON r.BranchId=o.BranchId AND r.WorkDate=CAST(o.PaidAt AS date);
    UPDATE e SET ReportId=r.Id FROM dbo.Expenses e JOIN dbo.ShiftReports r
        ON r.BranchId=e.BranchId AND r.WorkDate=e.ExpenseDate;
    ALTER TABLE dbo.Expenses ALTER COLUMN ReportId int NOT NULL;
    ALTER TABLE dbo.Orders ADD CONSTRAINT FK_Orders_Report FOREIGN KEY(ReportId,BranchId)
        REFERENCES dbo.ShiftReports(Id,BranchId);
    ALTER TABLE dbo.Expenses ADD CONSTRAINT FK_Expenses_Report FOREIGN KEY(ReportId,BranchId)
        REFERENCES dbo.ShiftReports(Id,BranchId);
    ALTER TABLE dbo.Orders ADD CONSTRAINT CK_Orders_Source CHECK (ReportId IS NOT NULL OR PaidBy IS NOT NULL);
    CREATE INDEX IX_Orders_Report ON dbo.Orders(ReportId,BranchId,PaidAt);
    CREATE INDEX IX_Expenses_Report ON dbo.Expenses(ReportId);
END
GO
COMMIT;
GO
