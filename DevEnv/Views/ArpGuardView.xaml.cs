using System.Windows.Controls;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Views;

/// <summary>ARP 防护：首次显示时立即刷新一次，关闭窗口时停止定时器。</summary>
public partial class ArpGuardView : UserControl
{
    public ArpGuardView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is ArpGuardViewModel vm && vm.RefreshNowCommand.CanExecute(null))
            vm.RefreshNowCommand.Execute(null);
    }

    private void OnUnloaded(object sender, System.Windows.RoutedEventArgs e)
    {
        (DataContext as ArpGuardViewModel)?.Dispose();
    }
}
