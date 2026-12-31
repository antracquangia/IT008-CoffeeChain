using LoginPage.Data;
using LoginPage.Models;

namespace LoginPage.ViewModels;

public sealed class ReportList : WorkModel
{
    private Submission[] all = [];
    private string search = "";
    private int index;
    public string Search
    {
        get => search;
        set { if (Set(ref search, value)) ShowPage(0); }
    }
    public Submission[] Items { get; private set; } = [];
    public bool Empty => Items.Length == 0;
    public string Label { get; private set; } = "";
    public bool Previous => index > 0;
    public bool Next { get; private set; }
    public Command Page { get; }
    public Command Detail { get; }
    public ReportList(IStore store, IDialogs dialogs)
    {
        Page = new Command(p => ShowPage(index + (p as string == "+" ? 1 : -1)));
        Detail = Work(async row =>
        {
            if (row is Submission item) dialogs.Show(new ReportDetail(item, await store.ReceiptsAsync(item.Id)));
        });
    }
    public void Populate(Submission[] rows)
    {
        all = rows;
        ShowPage(index);
    }
    private void ShowPage(int target)
    {
        var key = Display.Key(search);
        var list = all.Where(r => Display.Key(r.BranchName + " " + r.Sender).Contains(key)).ToArray();
        index = Math.Clamp(target, 0, Math.Max(0, (list.Length - 1) / 9));
        Items = list.Skip(index * 9).Take(9).ToArray();
        Next = (index + 1) * 9 < list.Length;
        Label = Empty ? "Chưa có báo cáo" : $"{index * 9 + 1}–{index * 9 + Items.Length} / {list.Length} báo cáo";
        Notify(nameof(Items), nameof(Label), nameof(Empty), nameof(Next), nameof(Previous));
    }
}

public sealed class ReportDetail(Submission report, PaidOrder[] receipts) : FormModel("Chi tiết báo cáo", "Xong")
{
    public Submission Report => report;
    public PaidOrder[] Receipts => receipts;
    protected override Task<bool> CommitAsync() => Task.FromResult(true);
}
