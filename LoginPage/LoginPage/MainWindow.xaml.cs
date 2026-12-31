using System.Windows;
using LoginPage.Data;
using LoginPage.ViewModels;

namespace LoginPage;

public partial class MainWindow : Window, IPasswordInput
{
    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        var model = new LoginViewModel(instance => new SqlStore(SqlStore.Connection(instance)));
        DataContext = model;
        model.Authenticated += OpenWorkspace;
        Closing += (_, e) => e.Cancel = IsVisible && model.Busy;
        Loaded += (_, _) => password.Focus();
    }

    string IPasswordInput.ReadAndClear()
    {
        var value = password.Password;
        password.Clear();
        return value;
    }

    string IPasswordInput.ReadStaff()
    {
        var value = staffPassword.Password;
        staffPassword.Clear();
        return value;
    }

    private void OpenWorkspace(IStore store, string name)
    {
        Window workspace = store.User.Admin ? new AdminWindow(store, name) : new StaffWindow(store);
        Hide();
        bool? result;
        try { result = workspace.ShowDialog(); }
        catch
        {
            Show();
            throw;
        }
        if (result == true)
        {
            Show();
            password.Focus();
        }
        else Close();
    }
}
