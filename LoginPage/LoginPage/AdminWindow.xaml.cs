using LoginPage.Views;
using System.Windows;
using System.Windows.Threading;
using LoginPage.Data;
using LoginPage.ViewModels;

namespace LoginPage;

public partial class AdminWindow : Window
{
    private readonly AdminViewModel model;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2.5) };

    public AdminWindow(IStore store, string name)
    {
        InitializeComponent();
        model = new AdminViewModel(store, new DialogService(this), name);
        model.LoggedOut += () => DialogResult = true;
        DataContext = model;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        if (SystemParameters.WorkArea.Width <= 1360 || SystemParameters.WorkArea.Height < 900)
            WindowState = WindowState.Maximized;
        SizeChanged += (_, _) =>
        {
            var compact = ActualWidth < 1220;
            var rail = ActualWidth < 1160;
            Sidebar.Width = rail ? 78 : compact ? 200 : 222;
            Brand.Margin = rail ? new Thickness(20, 24, 0, 31) : new Thickness(20, 24, 0, 0);
            foreach (var part in new UIElement[] { BrandName, WorkspaceLabel, OverviewLabel, BranchesLabel, LogoutLabel, ProductsLabel, ReportsLabel, AccountLabel, Artwork })
                part.Visibility = rail ? Visibility.Collapsed : Visibility.Visible;
            PageBody.Margin = new Thickness(compact ? 16 : 28, 25, compact ? 16 : 28, 32);
        };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AdminViewModel.OnBranches) ||
                args.PropertyName == nameof(AdminViewModel.Error) && model.Error.Length > 0)
                PageScroll.ScrollToHome();
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Toast.Visibility = Visibility.Collapsed;
        };
        model.Saved += text =>
        {
            timer.Stop();
            Notice.Text = text;
            Toast.Visibility = Visibility.Visible;
            timer.Start();
        };
        Closing += (_, e) => e.Cancel = model.Busy;
        Loaded += async (_, _) => await model.RefreshAsync();
        Closed += (_, _) =>
        {
            timer.Stop();
        };
    }
}
