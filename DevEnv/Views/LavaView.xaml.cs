using System.Windows.Controls;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Views;

/// <summary>
/// 熔岩环境页：嵌在主窗口内容区，DataContext 由宿主注入（<c>ShortcutLauncherViewModel.Lava</c>）。
/// 轮询的启停由主窗口按工作区与可见性控制，视图本身不释放共享视图模型。
/// </summary>
public partial class LavaView : UserControl
{
    public LavaView()
    {
        InitializeComponent();
        Tabs.SelectionChanged += OnTabsSelectionChanged;
    }

    /// <summary>只响应 TabControl 自己的选择变化，忽略内部 DataGrid 冒泡上来的事件。</summary>
    private void OnTabsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs))
            return;

        // DataContext 由宿主在显示前注入；初始化阶段的 SelectionChanged 可能先到，忽略即可。
        if (DataContext is LavaViewModel viewModel)
            viewModel.OnTabChanged(Tabs.SelectedIndex);
    }
}
