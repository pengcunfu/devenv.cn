using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevEnv.Core.Models;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;

namespace DevEnv.Host.ViewModels;

/// <summary>「关于与帮助」模态框：产品信息 + 检查更新。更新状态与下载进度从宿主更新服务读取。</summary>
public sealed partial class AboutViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _updateTimer;

    public AboutViewModel()
    {
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _updateTimer.Tick += (_, _) =>
        {
            Update = CoreServices.Update.GetStatus();
            if (Update.Downloading)
                return;

            _updateTimer.Stop();
            if (Update.ReadyToApply)
                UpdateMessage = "更新已下载完成，点击「重启并应用」完成更新。";
            else if (!string.IsNullOrWhiteSpace(Update.Error))
                UpdateMessage = $"下载更新失败：{Update.Error}";
        };

        Update = CoreServices.Update.GetStatus();
    }

    public string VersionText { get; } = $"版本 {HostServices.VersionText}";

    [ObservableProperty]
    private UpdateStatusView? _update;

    [ObservableProperty]
    private string _updateMessage = string.Empty;

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        var result = await CoreServices.Update.CheckAsync();
        UpdateMessage = result.DisplayMessage;
        Update = CoreServices.Update.GetStatus();
    }

    [RelayCommand]
    private void DownloadUpdate()
    {
        var result = CoreServices.Update.StartDownload();
        Update = CoreServices.Update.GetStatus();
        if (!result.Ok)
        {
            UpdateMessage = result.DisplayMessage;
            return;
        }

        UpdateMessage = Update.ReadyToApply
            ? "更新已下载完成，点击「重启并应用」完成更新。"
            : "开始下载…";
        _updateTimer.Start();
    }

    [RelayCommand]
    private void ApplyUpdate()
    {
        var result = CoreServices.Update.ApplyAndRestart();
        UpdateMessage = result.Ok ? "正在重启并应用更新…" : result.DisplayMessage;
    }

    [RelayCommand]
    private void RollbackUpdate()
    {
        UpdateMessage = CoreServices.Update.RollbackAndRestart()
            ? "正在回滚并重启…"
            : "没有可用的上一版本备份。";
    }

    [RelayCommand]
    private void OpenDownloadPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/pengcunfu/devenv.cn/releases/latest")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 浏览器启动失败时保持静默，页面上的链接仍可点击。
        }
    }

    public void Dispose() => _updateTimer.Stop();
}
