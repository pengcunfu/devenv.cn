using System.Windows;
using System.Windows.Controls;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Views;

public partial class HostsToolView : UserControl
{
    public HostsToolView()
    {
        InitializeComponent();
    }

    private HostsToolViewModel ViewModel => (HostsToolViewModel)DataContext;

    private void OnSaveRequested(object sender, RoutedEventArgs e)
    {
        Editor.CommitPendingEdits();
        if (ViewModel.SaveCommand.CanExecute(null))
            ViewModel.SaveCommand.Execute(null);
    }

    private void OnReloadRequested(object sender, RoutedEventArgs e)
    {
        if (ViewModel.LoadCommand.CanExecute(null))
            ViewModel.LoadCommand.Execute(null);
    }
}
