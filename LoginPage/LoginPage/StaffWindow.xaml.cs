using System.Windows;
using System.Windows.Threading;
using LoginPage.Data;
using LoginPage.ViewModels;
using LoginPage.Views;

namespace LoginPage;

public partial class StaffWindow : Window
{
    public StaffWindow(IStore store)
    {
        InitializeComponent();
        var model = new StaffViewModel(store, new DialogService(this));
        DataContext = model;
        model.LoggedOut += () => DialogResult = true;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        if (SystemParameters.WorkArea.Width <= 1360 || SystemParameters.WorkArea.Height < 900)
            WindowState = WindowState.Maximized;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timer.Tick += async (_, _) =>
        {
            if (!model.Busy && model.Sales && model.Error == "" && !IsMouseCaptureWithin)
                await model.RefreshCatalogAsync();
        };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(model.Heading) || e.PropertyName == nameof(model.Error) && model.Error != "")
                Body.ScrollToHome();
        };
        Loaded += async (_, _) => { await model.RefreshAsync(); timer.Start(); };
        Closing += (_, e) => e.Cancel = model.Busy;
        Closed += (_, _) => timer.Stop();
    }
}
