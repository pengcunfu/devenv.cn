using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevEnv.Core;
using DevEnv.Core.ArpGuard.Models;
using DevEnv.Core.ArpGuard.Services;
using DevEnv.Core.Models;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.Windows;

namespace DevEnv.Host.ViewModels;

/// <summary>
/// ARP 防护：展示本机 ARP 表与网关信息，识别网关 MAC 变化、绑定被改写、
/// 同一 MAC 多 IP 等欺骗特征，并可把网关 / 受信地址写回静态 ARP 绑定。
/// </summary>
public sealed partial class ArpGuardViewModel : ObservableObject, IDisposable
{
    private const string ToolId = "arp-guard";

    private readonly ArpGuardService _service = CoreServices.ArpGuard;
    private readonly DispatcherTimer _timer;
    private List<ArpDeviceRow> _allDevices = [];
    private bool _applyingSnapshot;
    private bool _disposed;
    private string _lastScanMessage = string.Empty;

    public ArpGuardViewModel()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => ApplySnapshot();
        _timer.Start();
        RefreshSnapshot();
    }

    public ObservableCollection<ArpDeviceRow> Devices { get; } = [];
    public ObservableCollection<ArpEventItem> Events { get; } = [];
    public ObservableCollection<ArpBinding> Bindings { get; } = [];
    public ObservableCollection<int> IntervalOptions { get; } = [2, 3, 5, 10, 15, 30, 60];

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BindSelectedCommand), nameof(UnbindSelectedCommand))]
    private ArpDeviceRow? _selectedDevice;

    [ObservableProperty]
    private ArpEventItem? _selectedEvent;

    [ObservableProperty]
    private ArpBinding? _selectedBinding;

    [ObservableProperty]
    private bool _isMonitoring;

    [ObservableProperty]
    private bool _isElevated;

    [ObservableProperty]
    private bool _autoStart;

    [ObservableProperty]
    private bool _autoRepair;

    [ObservableProperty]
    private bool _notify;

    [ObservableProperty]
    private int _intervalSeconds = 5;

    [ObservableProperty]
    private string _protectionText = "ARP 防护已停止";

    [ObservableProperty]
    private string _protectionKind = "idle";

    [ObservableProperty]
    private string _summary = "正在读取 ARP 表…";

    [ObservableProperty]
    private string _gatewaySummary = string.Empty;

    [ObservableProperty]
    private int _dangerCount;

    [ObservableProperty]
    private int _warningCount;

    [ObservableProperty]
    private int _trustedCount;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _scanText = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    public string DataDirectory => _service.DataDirectory;

    public bool CanBindSelected => SelectedDevice is { CanBind: true };

    public bool CanUnbindSelected => SelectedDevice is { CanUnbind: true };

    partial void OnQueryChanged(string value) => RebuildDevices();

    partial void OnAutoStartChanged(bool value)
    {
        if (!_applyingSnapshot)
            _service.SetAutoStart(value);
    }

    partial void OnAutoRepairChanged(bool value)
    {
        if (!_applyingSnapshot)
            _service.SetAutoRepair(value);
    }

    partial void OnNotifyChanged(bool value)
    {
        if (!_applyingSnapshot)
            _service.SetNotify(value);
    }

    partial void OnIntervalSecondsChanged(int value)
    {
        if (!_applyingSnapshot)
            _service.SetIntervalSeconds(value);
    }

    partial void OnSelectedDeviceChanged(ArpDeviceRow? value)
    {
        OnPropertyChanged(nameof(CanBindSelected));
        OnPropertyChanged(nameof(CanUnbindSelected));
        BindSelectedCommand.NotifyCanExecuteChanged();
        UnbindSelectedCommand.NotifyCanExecuteChanged();
    }

    private void RefreshSnapshot() => ApplySnapshot();

    private void ApplySnapshot()
    {
        if (_disposed)
            return;

        var snapshot = _service.GetSnapshot();
        var selectedKey = SelectedDevice is { } selected
            ? (selected.InterfaceIndex, selected.IpAddress)
            : default;

        _applyingSnapshot = true;
        try
        {
            IsMonitoring = snapshot.Monitoring;
            IsElevated = snapshot.IsElevated;
            AutoStart = snapshot.AutoStart;
            AutoRepair = snapshot.AutoRepair;
            Notify = snapshot.Notify;
            IntervalSeconds = snapshot.IntervalSeconds;
            ProtectionText = snapshot.ProtectionText;
            ProtectionKind = snapshot.ProtectionKind;
            Summary = snapshot.Summary;
            GatewaySummary = snapshot.GatewaySummary;
            DangerCount = snapshot.DangerCount;
            WarningCount = snapshot.WarningCount;
            TrustedCount = snapshot.TrustedCount;
            IsScanning = snapshot.Scanning;
            ScanText = snapshot.Scanning
                ? $"正在扫描局域网 {snapshot.ScanDone}/{Math.Max(snapshot.ScanTotal, 1)}…"
                : _lastScanMessage;
        }
        finally
        {
            _applyingSnapshot = false;
        }

        if (!DevicesMatch(_allDevices, snapshot.Devices))
        {
            _allDevices = snapshot.Devices.ToList();
            RebuildDevices();
        }

        SelectedDevice = selectedKey == default
            ? null
            : Devices.FirstOrDefault(d =>
                d.InterfaceIndex == selectedKey.InterfaceIndex && d.IpAddress == selectedKey.IpAddress);

        if (!EventsMatch(_eventsStamp, snapshot.Events))
        {
            _eventsStamp = snapshot.Events.Count > 0
                ? (snapshot.Events[0].Time, snapshot.Events.Count)
                : default;
            Events.Clear();
            foreach (var item in snapshot.Events)
                Events.Add(item);
        }

        if (!BindingsMatch(snapshot.Bindings))
        {
            var keep = SelectedBinding?.Key;
            Bindings.Clear();
            foreach (var binding in snapshot.Bindings)
                Bindings.Add(binding);
            SelectedBinding = keep is null
                ? null
                : Bindings.FirstOrDefault(b =>
                    string.Equals(b.Key, keep, StringComparison.OrdinalIgnoreCase));
        }

        HostServices.SetPageStatus(snapshot.Summary, ToolId);
    }

    private (DateTime, int) _eventsStamp;

    private bool _eventsInitialized;

    private void RebuildDevices()
    {
        var query = Query.Trim();
        var rows = string.IsNullOrEmpty(query)
            ? _allDevices
            : _allDevices.Where(d =>
                d.IpAddress.Contains(query, StringComparison.OrdinalIgnoreCase)
                || d.MacAddress.Contains(query, StringComparison.OrdinalIgnoreCase)
                || d.InterfaceName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || d.StatusText.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        var selectedKey = SelectedDevice is { } selected
            ? (selected.InterfaceIndex, selected.IpAddress)
            : default;

        Devices.Clear();
        foreach (var row in rows)
            Devices.Add(row);

        SelectedDevice = selectedKey == default
            ? null
            : Devices.FirstOrDefault(d =>
                d.InterfaceIndex == selectedKey.InterfaceIndex && d.IpAddress == selectedKey.IpAddress);
    }

    private static bool DevicesMatch(IReadOnlyList<ArpDeviceRow> left, IReadOnlyList<ArpDeviceRow> right)
    {
        if (left.Count != right.Count)
            return false;
        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];
            if (a.InterfaceIndex != b.InterfaceIndex
                || a.IpAddress != b.IpAddress
                || a.MacAddress != b.MacAddress
                || a.IsStatic != b.IsStatic
                || a.IsTrusted != b.IsTrusted
                || a.IsPresent != b.IsPresent
                || a.StatusKind != b.StatusKind
                || a.LastSeen != b.LastSeen)
                return false;
        }

        return true;
    }

    private bool EventsMatch((DateTime, int) stamp, IReadOnlyList<ArpEventItem> events)
    {
        if (!_eventsInitialized)
        {
            _eventsInitialized = true;
            return false;
        }

        var current = events.Count > 0 ? (events[0].Time, events.Count) : default;
        return stamp == current;
    }

    private bool BindingsMatch(IReadOnlyList<ArpBinding> bindings)
    {
        if (Bindings.Count != bindings.Count)
            return false;
        for (var i = 0; i < bindings.Count; i++)
        {
            if (!string.Equals(Bindings[i].Key, bindings[i].Key, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Bindings[i].MacAddress, bindings[i].MacAddress,
                    StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    #region 命令

    [RelayCommand]
    private async Task RefreshNowAsync()
    {
        await Task.Run(_service.RefreshNow);
        ApplySnapshot();
    }

    [RelayCommand]
    private void ToggleMonitoring()
    {
        var wasMonitoring = IsMonitoring;
        if (wasMonitoring)
            _service.StopMonitoring();
        else
            _service.StartMonitoring();

        SetMessage(wasMonitoring ? "已停止监控" : "已开始监控 ARP 表", isError: false);
        ApplySnapshot();
    }

    [RelayCommand]
    private async Task ScanLanAsync()
    {
        _lastScanMessage = string.Empty;
        IsScanning = true;
        ApplySnapshot();

        var result = await _service.ScanLanAsync();
        _lastScanMessage = result.DisplayMessage;
        IsScanning = false;
        SetMessage(result.DisplayMessage, !result.Ok);
        ApplySnapshot();
    }

    [RelayCommand(CanExecute = nameof(CanBindSelected))]
    private async Task BindSelectedAsync()
    {
        var device = SelectedDevice;
        if (device is null)
            return;

        var result = await Task.Run(() => _service.AddBinding(
            device.InterfaceIndex, device.IpAddress, device.MacAddress, device.IsGateway));
        SetMessage(result.DisplayMessage, !result.Ok);
        await Task.Run(_service.RefreshNow);
        ApplySnapshot();
    }

    [RelayCommand]
    private async Task BindGatewayAsync()
    {
        var result = await Task.Run(_service.BindGateways);
        SetMessage(result.DisplayMessage, !result.Ok);
        ApplySnapshot();
    }

    [RelayCommand(CanExecute = nameof(CanUnbindSelected))]
    private async Task UnbindSelectedAsync()
    {
        var device = SelectedDevice;
        if (device is null)
            return;

        var result = await Task.Run(() =>
            _service.RemoveBinding(device.InterfaceIndex, device.IpAddress));
        SetMessage(result.DisplayMessage, !result.Ok);
        await Task.Run(_service.RefreshNow);
        ApplySnapshot();
    }

    [RelayCommand]
    private async Task RepairAllAsync()
    {
        var result = await Task.Run(_service.RepairAll);
        SetMessage(result.DisplayMessage, !result.Ok);
        ApplySnapshot();
    }

    [RelayCommand]
    private async Task LearnBaselinesAsync()
    {
        var result = await Task.Run(_service.LearnBaselines);
        SetMessage(result.DisplayMessage, !result.Ok);
        ApplySnapshot();
    }

    [RelayCommand]
    private void ClearEvents()
    {
        var result = _service.ClearEvents();
        SetMessage(result.DisplayMessage, !result.Ok);
        ApplySnapshot();
    }

    [RelayCommand]
    private void OpenDataFolder() => HostServices.OpenFolder(DataDirectory);

    [RelayCommand]
    private void RestartElevated()
    {
        if (!ConfirmDialog.Show(
                HostServices.DialogOwner,
                "将以管理员身份重启燧岚开发盒子，当前打开的工具窗口会关闭。是否继续？",
                "重启"))
        {
            return;
        }

        if (HostCallbacks.RestartElevated is null)
        {
            SetMessage("当前环境不支持自动重启，请手动以管理员身份运行", isError: true);
            return;
        }

        HostCallbacks.RestartElevated(true);
    }

    private void SetMessage(string message, bool isError)
    {
        Message = message;
        HasError = isError;
    }

    #endregion

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        HostServices.SetPageStatus(string.Empty, ToolId);
    }
}
