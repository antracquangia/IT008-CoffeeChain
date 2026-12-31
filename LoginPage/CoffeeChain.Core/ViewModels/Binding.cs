using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using LoginPage.Data;

namespace LoginPage.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(name);
        return true;
    }
    protected void Notify(params string[] names)
    {
        foreach (var name in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public sealed class Command(Action<object?> execute, Func<bool>? allowed = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    public bool CanExecute(object? parameter) => allowed?.Invoke() ?? true;
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) execute(parameter);
    }
}

public abstract class WorkModel : Observable
{
    private readonly List<Command> operations = [];
    private bool busy;
    private string error = "";
    public string Error { get => error; protected set => Set(ref error, value); }
    public bool Busy
    {
        get => busy;
        private set
        {
            Set(ref busy, value);
            Notify(nameof(Interactive));
            foreach (var item in operations) item.Refresh();
        }
    }
    public bool Interactive => !Busy;
    protected Command Work(Func<object?, Task> action)
    {
        var cmd = new Command(async p => await RunAsync(() => action(p)), () => !Busy);
        operations.Add(cmd);
        return cmd;
    }
    protected async Task RunAsync(Func<Task> action)
    {
        if (Busy) return;
        Busy = true;
        Error = "";
        try { await action(); }
        catch (Exception e)
        {
            Error = Failure.Describe(e);
        }
        finally { Busy = false; }
    }
}

public interface IDialogs
{
    bool Show(FormModel form);
}

public abstract class FormModel : WorkModel
{
    public event Action<bool>? Closed;
    public string Title { get; }
    public string SubmitLabel { get; }
    public Command Submit { get; }
    public Command Cancel { get; }
    public virtual bool Destructive => false;
    protected FormModel(string title, string label)
    {
        Title = title;
        SubmitLabel = label;
        Cancel = Work(_ => { Close(false); return Task.CompletedTask; });
        Submit = Work(async _ => { if (await CommitAsync()) Close(true); });
    }
    protected void Close(bool result) => Closed?.Invoke(result);
    protected abstract Task<bool> CommitAsync();
}

public sealed class Confirmation(string title, string message, string label, bool danger = false) : FormModel(title, label)
{
    public string Message => message;
    public override bool Destructive => danger;
    protected override Task<bool> CommitAsync() => Task.FromResult(true);
}
