using LoginPage.Models;

namespace LoginPage.Data;

public interface IStore
{
    Account User { get; }
    Task<Dashboard> LoadAsync(Period range);
    Task<BranchHistory> HistoryAsync(int branchId);
    Task<int> SaveBranchAsync(Branch? original, Branch branch, string password);
    Task DeleteAsync(BranchHistory original);
    Task SaveProductAsync(Product? original, Product product);
    Task DeleteProductAsync(Product product);
    Task<IReadOnlyList<PaidOrder>> OrdersAsync(int branchId, Period range, int offset);
    Task<Shift> ShiftAsync(DateOnly? day = null);
    Task<int> PayAsync(NewOrder order);
    Task SubmitAsync(Shift expected, Charges costs, string note);
    Task<Submission[]> ReportsAsync(Period range);
    Task<PaidOrder[]> ReceiptsAsync(int reportId);
}

public interface ICoffeeStore : IStore
{
    Task InitializeAsync(string username, string password, string staffPassword);
    Task<bool> AuthenticateAsync(string username, string password);
}
