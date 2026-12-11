using System.IO;
using System.Text;
using System.Windows;
using DevEnv.Core.Services;

namespace DevEnv.Host.Windows;

/// <summary>管理员态下编辑 Hosts（由 --edit-hosts 启动，绕过单实例），WPF 版替代原 HostsEditForm。</summary>
public partial class HostsEditWindow : Window
{
    private static readonly string HostsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    private string _savedText = string.Empty;

    public HostsEditWindow()
    {
        InitializeComponent();
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;

        ReloadFromDisk();
    }

    private void OnSaveRequested(object sender, RoutedEventArgs e)
    {
        try
        {
            EditorControl.CommitPendingEdits();
            File.WriteAllText(HostsPath, EditorControl.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _savedText = EditorControl.Text;
            EditorControl.StatusMessageIsError = false;
            EditorControl.StatusMessage = "已保存";
        }
        catch (Exception ex)
        {
            EditorControl.StatusMessageIsError = true;
            EditorControl.StatusMessage = $"保存失败：{ex.Message}";
        }
    }

    private void OnReloadRequested(object sender, RoutedEventArgs e)
    {
        if (!string.Equals(EditorControl.Text, _savedText, StringComparison.Ordinal)
            && System.Windows.MessageBox.Show(
                   this,
                   "重新加载会丢弃尚未保存的修改，是否继续？",
                   "重新加载 Hosts",
                   MessageBoxButton.OKCancel,
                   MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            return;
        }

        ReloadFromDisk();
        EditorControl.StatusMessageIsError = false;
        EditorControl.StatusMessage = "已重新加载";
    }

    private void ReloadFromDisk()
    {
        try
        {
            _savedText = File.Exists(HostsPath) ? File.ReadAllText(HostsPath, Encoding.UTF8) : "";
            EditorControl.Text = _savedText;
            EditorControl.StatusMessageIsError = false;
            EditorControl.StatusMessage = "可写（管理员）";
        }
        catch (Exception ex)
        {
            _savedText = string.Empty;
            EditorControl.StatusMessageIsError = true;
            EditorControl.StatusMessage = $"读取失败：{ex.Message}";
        }
    }
}
