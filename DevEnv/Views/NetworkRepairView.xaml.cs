using System.Windows.Controls;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Views;

/// <summary>断网修复：首次显示时自动诊断一次，关闭窗口时取消仍在进行的检测 / 修复。</summary>
public partial class NetworkRepairView : UserControl
{
    public NetworkRepairView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e) =>
        (DataContext as NetworkRepairViewModel)?.AutoDiagnose();

    private void OnUnloaded(object sender, System.Windows.RoutedEventArgs e) =>
        (DataContext as NetworkRepairViewModel)?.Dispose();
}