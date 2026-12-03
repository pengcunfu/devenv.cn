using System.Windows.Controls;

namespace DevEnv.Host.Views;

/// <summary>
/// 开发环境页：嵌在主窗口内容区，DataContext 由宿主注入（<c>ShortcutLauncherViewModel.DevEnv</c>）。
/// 轮询的启停由主窗口按可见性控制，视图本身不负责释放共享视图模型。
/// </summary>
public partial class DevEnvView : UserControl
{
    public DevEnvView() => InitializeComponent();
}
