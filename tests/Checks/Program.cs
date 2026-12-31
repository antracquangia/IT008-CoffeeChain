using LoginPage.Data;
using LoginPage.Models;
using LoginPage.ViewModels;
using Microsoft.Data.SqlClient;

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
static async Task Refuses(Func<Task> action, string name)
{
    try { await action(); }
    catch (Exception e) when (e is InvalidOperationException or ArgumentException)
    {
        Check(true, name);
        return;
    }
    throw new Exception(name);
}

var today = Period.VietnamToday;
var period = Period.Create(0, today);
Check(Charges.Default.Cost == 780000 && (Charges.Default with { StaffCount = 4 }).Cost == 930000, "payroll");
Check(CostField.Parse("250.000") == 250000 && Display.Key("Quận 1") == "quan1", "Vietnamese amounts and search");
var summary = new Report(period, [new(1, "Test", "Test")],
    [new(1, today, new(1, 45000, 150000, 0, 0, 0)),new(2, today, new(1, 1, 0, 0, 0, 0))]);
Check(summary.Days.Count == 7 && summary.Total.Profit == -105000, "period, branch isolation and profit");
var sql = Environment.GetEnvironmentVariable("COFFEECHAIN_TEST_SQL");
if (string.IsNullOrEmpty(sql))
{
    Console.WriteLine("SQL integration skipped. Use an empty, disposable instance.");
    return;
}
var master = new SqlConnectionStringBuilder(sql) { InitialCatalog = "master" };
if (new SqlConnectionStringBuilder(sql).InitialCatalog != "CoffeeChainDb") throw new Exception("Use CoffeeChainDb");
await using (var db = new SqlConnection(master.ConnectionString))
{
    await db.OpenAsync();
    using var cmd = new SqlCommand("SELECT DB_ID('CoffeeChainDb')", db);
    if (await cmd.ExecuteScalarAsync() is not DBNull) throw new Exception("Use a fresh test instance only.");
}
var admin = new SqlStore(sql);
var staff = new SqlStore(sql);
var other = new SqlStore(sql);
var password = Guid.NewGuid().ToString();
var worker = Guid.NewGuid().ToString();
await admin.InitializeAsync("admin", password, worker);
Check(await admin.AuthenticateAsync("admin", password) && admin.User.Admin, "admin setup");
Check(!await staff.AuthenticateAsync("staff01", password) && await staff.AuthenticateAsync("staff01", worker)
    && staff.User.BranchId == 1 && await other.AuthenticateAsync("staff02", worker), "staff login");
var initial = await admin.LoadAsync(period);
var before = initial.Report.Total;
Check(initial.Products.Count == 8 && initial.Report.Rows.Count == 6 && before.Sales > 0, "seed and dashboard");
await Refuses(() => staff.LoadAsync(period), "block admin data for staff");
await Refuses(() => admin.ShiftAsync(), "block sales for admin");
await Refuses(() => other.SaveBranchAsync(null, new(0, "A", "B"), worker), "block staff writes to branches");
var original = (await staff.ShiftAsync()).Menu[0];
NewOrder order = new(today, [new(original.Id, original.Name, 2, original.Price)]);
int ticket = await staff.PayAsync(order);
var shift = await staff.ShiftAsync();
Check(shift.Pending.Single().Id == ticket && shift.Menu[0].Available == original.Available - 2, "paid, reserved, pending");
Check((await admin.HistoryAsync(1)).HasPending && (await admin.HistoryAsync(1)).Orders.All(x => x.Id != ticket), "delete preview hides pending sales");
Check((await admin.LoadAsync(period)).Report.Total == before && (await other.ShiftAsync()).Pending.Length == 0, "unreported orders hidden");
var change = original with { Name = "Món mới", Price = 61000, Photo = [1,2,3] };
await admin.SaveProductAsync(original, change);
Check((await other.ShiftAsync()).Menu[0].Photo!.Length == 3, "shared photo");
await Refuses(() => staff.PayAsync(order), "reject stale price");
await admin.SaveProductAsync(change, change with { IsActivate = false });
Check(!(await other.ShiftAsync()).Menu.Any(p => p.Id == change.Id), "hide at every branch");
await Refuses(() => admin.DeleteProductAsync(change with { IsActivate = false }), "protect paid orders");
await Refuses(() => other.SubmitAsync(shift, Charges.Default, ""), "block cross-branch submission");
await staff.SubmitAsync(shift, Charges.Default, "Ca 1");
await Refuses(() => staff.SubmitAsync(shift, Charges.Default, "duplicate"), "deduplicate submission");
var current = await admin.LoadAsync(period);
Check(current.Report.Total.Sales == before.Sales + order.Total && current.Report.Total.Cost == before.Cost + 780000, "dashboard after send");
var report = (await admin.ReportsAsync(period)).First(x => x.Note == "Ca 1");
Check(report.StaffCount == 3 && report.Wage == 150000 && report.Values.Profit == order.Total - 780000, "report totals");
Check((await staff.ReceiptsAsync(report.Id)).Single().Lines.Single() == order.Lines[0]
    && (await other.ReceiptsAsync(report.Id)).Length == 0, "historical name, price and scoped receipts");
var next = await staff.ShiftAsync();
Check(next.Initial == Charges.Zero && next.Pending.Length == 0, "no duplicate defaults");
await staff.SubmitAsync(next, Charges.Zero with { Water = 12000 }, "Điều chỉnh");
Check((await admin.LoadAsync(period)).Report.Total.Cost == before.Cost + 792000, "cost-only send");
await admin.SaveProductAsync(change with { IsActivate = false }, change);
await admin.SaveProductAsync(null, new(0, "Trà táo", 42000, true));
var menu = (await other.ShiftAsync()).Menu;
Check(menu.Any(p => p.Id == original.Id) && menu.Last().Name == "Trà táo", "resale and shared new item");
await admin.DeleteProductAsync(menu.Last());
int branchId = await admin.SaveBranchAsync(null, new(0, "Q7", "A"), worker);
var branch = (await admin.HistoryAsync(branchId)).Branch;
await admin.SaveBranchAsync(branch, branch with { Address = "B" }, "");
var newUser = new SqlStore(sql);
Check(await newUser.AuthenticateAsync(branch.StaffName, worker), "new staff account");
await newUser.PayAsync(new(today, [new(change.Id, change.Name, 1, change.Price)]));
await newUser.SubmitAsync(await newUser.ShiftAsync(), Charges.Default, "");
var history = await admin.HistoryAsync(branchId);
Check(history.Totals.Count == 1 && history.Branch.Address == "B", "branch update");
await admin.DeleteAsync(history);
await Refuses(() => newUser.ShiftAsync(), "revoke deleted branch");
Check((await admin.LoadAsync(period)).Report.Rows.Count == 6, "branch deletion");

var vm = new StaffViewModel(other, new AcceptDialogs());
await vm.RefreshAsync();
Check(vm.Error == "" && vm.People == "3" && vm.Cost == Display.Money(780000), "staff view initial state");
vm.People = "-1";
Check(!vm.CanSend, "invalid head count");
vm.People = "4";
vm.Costs[0].Input = "210.000";
Check(vm.Payroll == Display.Money(600000) && vm.Cost == Display.Money(890000), "live expense bindings");
vm.Add.Execute(vm.Menu[0]);
Check(!vm.Empty, "cart add");
await Execute(vm.Pay, vm);
Check(vm.Empty && vm.Pending.Length == 1 && vm.People == "4", "checkout, draft preserved");
await Execute(vm.Navigate, vm, "send");
await Execute(vm.Submit, vm);
Check(vm.Log && vm.History.Items[0].Values.Cost == 890000, "staff history after submit");
var adminVm = new AdminViewModel(admin, new AcceptDialogs(), "admin");
await adminVm.RefreshAsync();
Check(adminVm.Error == "" && adminVm.History.Items.Any(r => r.Id == vm.History.Items[0].Id), "admin inbox");
var stale = await other.ShiftAsync();
var send1 = other.SubmitAsync(stale, new(0,1000,0,0), "race");
var send2 = other.SubmitAsync(stale, new(0,1000,0,0), "race");
try { await Task.WhenAll(send1, send2); }
catch (InvalidOperationException) { }
Check(send1.IsCompletedSuccessfully != send2.IsCompletedSuccessfully &&
    (await admin.ReportsAsync(period)).Count(x => x.Note == "race")==1, "concurrent duplicate protection");

static async Task Execute(Command command, WorkModel model, object? arg = null)
{
    command.Execute(arg);
    for (int i = 0; i < 500 && model.Busy; i++) await Task.Delay(20);
    if (model.Busy || model.Error != "") throw new Exception("Command failed. " + model.Error);
}

sealed class AcceptDialogs : IDialogs
{
    public bool Show(FormModel form) => form is Confirmation;
}
