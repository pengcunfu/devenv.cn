using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevEnv.Core.Models;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.Windows;
using Newtonsoft.Json.Linq;

namespace DevEnv.Host.ViewModels;

/// <summary>开发环境页：用户自定义后台服务的配置、启停与目录快捷访问。</summary>
public sealed partial class DevEnvViewModel : ObservableObject, IDisposable
{
    /// <summary>视图模式保存在 data.json 的 Config 段，下次打开工具窗沿用。</summary>
    private const string ViewModeKey = "DevServiceView";

    private readonly DispatcherTimer _timer;

    public DevEnvViewModel()
    {
        Services = [];
        _isCardView = string.Equals(
            CoreServices.Config.GetConfig().Value<string>(ViewModeKey),
            "card",
            StringComparison.OrdinalIgnoreCase);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Reload();
        Reload();
    }

    public ObservableCollection<DevServiceItem> Services { get; }

    /// <summary>最近一次操作结果，显示在主窗口底部状态条。</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>主窗口显示时开始轮询运行状态并立即刷新一次。</summary>
    public void StartPolling()
    {
        Reload();
        if (!_timer.IsEnabled)
            _timer.Start();
    }

    /// <summary>主窗口收起后停止轮询，避免驻留托盘时仍在后台扫进程。</summary>
    public void StopPolling() => _timer.Stop();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTableView))]
    private bool _isCardView;

    /// <summary>表格视图与卡片视图互斥，菜单里的勾选标记直接绑定这两个属性。</summary>
    public bool IsTableView => !IsCardView;

    partial void OnIsCardViewChanged(bool value)
    {
        try
        {
            CoreServices.Config.SaveConfig(new JObject
            {
                [ViewModeKey] = value ? "card" : "table",
            });
        }
        catch
        {
            // 偏好写入失败不影响当前视图切换。
        }
    }

    [RelayCommand]
    private void ShowTableView() => IsCardView = false;

    [RelayCommand]
    private void ShowCardView() => IsCardView = true;

    [RelayCommand]
    public void Reload()
    {
        Services.Clear();
        foreach (var item in CoreServices.DevEnvServices.GetServices())
            Services.Add(item);
    }

    [RelayCommand]
    private void AddService()
    {
        var config = DevServiceEditWindow.Show(HostServices.DialogOwner);
        if (config is not null)
            Save(config);
    }

    [RelayCommand]
    private void EditService(DevServiceItem? item)
    {
        if (item is null)
            return;

        var config = CoreServices.DevEnvServices.GetConfig(item.Id);
        if (config is null)
        {
            StatusMessage = "配置不存在，可能已被移除";
            Reload();
            return;
        }

        var edited = DevServiceEditWindow.Show(HostServices.DialogOwner, config);
        if (edited is not null)
            Save(edited);
    }

    [RelayCommand]
    private async Task RemoveService(DevServiceItem? item)
    {
        if (item is null)
            return;

        var prompt = item.Running
            ? $"移除「{item.Name}」？它会先被停止。"
            : $"移除「{item.Name}」？";
        if (!ConfirmDialog.Show(HostServices.DialogOwner, prompt, "移除"))
            return;

        if (item.Running)
        {
            var stop = await Task.Run(() => CoreServices.DevEnvServices.Stop(item.Id));
            if (!stop.Ok)
            {
                // 停不下来就先别移除，免得配置没了进程还留在后台。
                StatusMessage = stop.DisplayMessage;
                Reload();
                return;
            }
        }

        StatusMessage = CoreServices.DevEnvServices.Remove(item.Id).DisplayMessage;
        Reload();
    }

    // 启停要等进程退出 / 停止命令执行完，放到线程池避免卡住界面。
    [RelayCommand]
    private async Task Start(DevServiceItem? item)
    {
        if (item is null)
            return;

        var result = await Task.Run(() => CoreServices.DevEnvServices.Start(item.Id));
        StatusMessage = result.DisplayMessage;
        Reload();
    }

    [RelayCommand]
    private async Task Stop(DevServiceItem? item)
    {
        if (item is null)
            return;

        var result = await Task.Run(() => CoreServices.DevEnvServices.Stop(item.Id));
        StatusMessage = result.DisplayMessage;
        Reload();
    }

    [RelayCommand]
    private void OpenDirectory(DevServiceItem? item)
    {
        if (item is null)
            return;

        var result = CoreServices.DevEnvServices.OpenWorkingDirectory(item.Id);
        if (!result.Ok)
            StatusMessage = result.DisplayMessage;
    }

    [RelayCommand]
    private void OpenLog(DevServiceItem? item)
    {
        if (item is null)
            return;

        DevServiceLogWindow.Show(HostServices.DialogOwner, CoreServices.DevEnvServices, item.Id, item.Name);
    }

    [RelayCommand]
    private void OpenLogsDirectory()
    {
        var result = CoreServices.DevEnvServices.OpenLogsDirectory();
        if (!result.Ok)
            StatusMessage = result.DisplayMessage;
    }

    private void Save(DevServiceConfig config)
    {
        StatusMessage = CoreServices.DevEnvServices.Save(config).DisplayMessage;
        Reload();
    }

    public void Dispose() => _timer.Stop();
}
