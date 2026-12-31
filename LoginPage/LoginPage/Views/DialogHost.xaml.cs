using System.Windows;
using LoginPage.ViewModels;

namespace LoginPage.Views;

public sealed class DialogService(Window parent) : IDialogs
{
    private Window owner = parent;
    public bool Show(FormModel form)
    {
        var previous = owner;
        var host = new DialogHost(form) { Owner = previous };
        owner = host;
        try { return host.ShowDialog() == true; }
        finally { owner = previous; }
    }
}

public partial class DialogHost : Window
{
    private void PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is BranchEditor editor)
            editor.StaffPassword = ((System.Windows.Controls.PasswordBox)sender).Password;
    }

    private void RevertImage(object sender, RoutedEventArgs e) => ((ProductEditor)DataContext).Photo(null);
    private void ChooseImage(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Ảnh sản phẩm|*.jpg;*.jpeg;*.png;*.bmp" };
        if (picker.ShowDialog(this) != true) return;
        var form = (ProductEditor)DataContext;
        try { form.Photo(ProductImage.Read(picker.FileName)); }
        catch (Exception) { form.PhotoError(); }
    }

    public DialogHost(FormModel form)
    {
        InitializeComponent();
        Width = Math.Min(SystemParameters.WorkArea.Width - 24, form switch
        {
            BranchEditor => 515,
            BranchDetails => 612,
            ReportDetail => 590,
            _ => 478
        });
        MaxHeight = SystemParameters.WorkArea.Height - 30;
        DataContext = form;
        bool committed = false;
        form.Closed += ok => { committed = true; DialogResult = ok; };
        Closing += (_, e) => e.Cancel = !committed && form.Busy;
    }
}
