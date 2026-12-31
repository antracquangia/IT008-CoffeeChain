using System.Windows.Controls;

namespace LoginPage.Views;

public partial class BranchesView : UserControl
{
    public BranchesView() => InitializeComponent();

    private void ShowActions(object sender, System.Windows.RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }
}
