using System.Diagnostics;
using System.Net;
using System.Text.Json;
using DevEnv.Core.ArpGuard.Models;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.Models;

namespace DevEnv.Core.ArpGuard.Services;

/// <summary>
/// ARP 防护服务（进程内单例）：
/// 定时轮询系统 ARP 表 + 网关基线 + 静态绑定，识别网关 MAC 变化、绑定被改写、
/// 同一 MAC 对应多个 IP 等欺骗特征；可按需把网关 / 受信地址写回静态 ARP 条目。
/// 监控本身不需要管理员权限，只有写静态条目需要（通过提权子进程完成）。
/// </summary>
public sealed class ArpGuardService : IDisposable
{
    /// <summary>提权子进程入口参数：燧岚开发盒子.exe --arp-guard-apply &lt;request.json&gt;。</summary>
    public const string ElevatedArgument = "--arp-guard-apply";

    private const int MaxEvents = 300;
    private static readonly TimeSpan AlertCooldown = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private readonly ArpTableReader _reader = new();
    private readonly ArpGuardStore _store = new();
    private readonly Dictionary<string, DateTime> _lastAlert = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime LastSeen, string Mac)> _seen = new(StringComparer.OrdinalIgnoreCase);

    private ArpGuardSettings _settings;
    private List<ArpEventItem> _events;
    private List<ArpNeighborInfo> _neighbors = [];
    private List<ArpAdapterInfo> _adapters = [];
    private List<ArpThreat> _threats = [];
    private List<ArpDeviceRow> _devices = [];
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _monitoring;
    private int _refreshing;
    private bool _scanning;
    private int _scanDone;
    private int _scanTotal;
    private string _lastError = string.Empty;
    private DateTime _lastRefresh = DateTime.MinValue;
    private bool _disposed;

    public ArpGuardService()
    {
        _settings = _store.LoadSettings();
        _events = _store.LoadEvents()
            .OrderByDescending(e => e.Time)
            .Take(MaxEvents)
            .ToList();
    }

    /// <summary>新事件（用于托盘提醒 / 界面即时刷新）。</summary>
    public event Action<ArpEventItem>? AlertRaised;

    public bool Monitoring
    {
        get
        {
            lock (_gate)
                return _monitoring;
        }
    }

    // 提权状态在进程内不会变化，启动时读一次即可；界面每秒轮询时不再反复取令牌
    private readonly bool _isElevated = ElevationHelper.IsAdministrator();

    public bool IsElevated => _isElevated;

    public string DataDirectory => ArpGuardStore.DataDirectory;

    /// <summary>程序启动时按设置自动开启监控。</summary>
    public void StartIfAutoStart()
    {
        lock (_gate)
        {
            if (!_settings.AutoStart)
                return;
        }

        StartMonitoring();
    }

    public void StartMonitoring()
    {
        lock (_gate)
        {
            if (_disposed || _monitoring)
                return;
            _monitoring = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => LoopAsync(token), token);
        }

        // 重启后静态 ARP 条目已经消失；已提权时按保存的绑定静默写回一次
        if (IsElevated)
            _ = Task.Run(ReapplyBindingsOnStart);
    }

    private void ReapplyBindingsOnStart()
    {
        try
        {
            // 启动恢复只写回“当前表中 MAC 仍然一致”的网关基线：
            // 换了网络（同一网关 IP 换了 MAC）时不强行写旧基线，避免静态条目直接把网络写死。
            var (entries, _) = _reader.ReadTable();
            List<ElevatedApplyOperation> operations;
            lock (_gate)
                operations = BuildRepairOperationsLocked(entries);
            if (operations.Count > 0)
                ApplyLocally(operations, out _);
        }
        catch
        {
            // 后台静默恢复失败时，界面上的「重新应用静态绑定」仍可手动重试
        }
    }

    public void StopMonitoring()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (!_monitoring)
                return;
            _monitoring = false;
            cts = _cts;
            _cts = null;
            _loop = null;
        }

        try { cts?.Cancel(); } catch { /* 已释放 */ }
        cts?.Dispose();
    }

    /// <summary>立即刷新一次；界面首次打开或点击「刷新」时调用。</summary>
    public void RefreshNow()
    {
        try
        {
            RefreshCore();
        }
        catch (Exception ex)
        {
            lock (_gate)
                _lastError = ex.Message;
        }
    }

    public void SetAutoStart(bool value) => UpdateSettings(s => s.AutoStart = value);

    public void SetAutoRepair(bool value) => UpdateSettings(s => s.AutoRepair = value);

    public void SetNotify(bool value) => UpdateSettings(s => s.Notify = value);

    public void SetIntervalSeconds(int seconds) =>
        UpdateSettings(s => s.IntervalSeconds = Math.Clamp(seconds, 2, 60));

    /// <summary>把地址加入信任列表，并尝试写入静态 ARP 条目。</summary>
    public OperationResult AddBinding(int interfaceIndex, string ipAddress, string macAddress, bool isGateway)
    {
        if (!IPAddress.TryParse(ipAddress, out _))
            return OperationResult.Fail("IP 地址格式无效");
        if (!ArpTableReader.IsUnicastMac(macAddress))
            return OperationResult.Fail("MAC 地址无效（不支持组播 / 广播 / 空地址）");

        var normalizedMac = macAddress.ToUpperInvariant();
        string interfaceName;
        lock (_gate)
        {
            interfaceName = _adapters.FirstOrDefault(a => a.Index == interfaceIndex)?.Name
                            ?? $"接口 {interfaceIndex}";
            var key = ArpBinding.BindingKey(interfaceIndex, ipAddress);
            var existing = _settings.Bindings.FirstOrDefault(b =>
                string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                _settings.Bindings.Add(new ArpBinding
                {
                    InterfaceIndex = interfaceIndex,
                    InterfaceName = interfaceName,
                    IpAddress = ipAddress,
                    MacAddress = normalizedMac,
                    IsGateway = isGateway,
                    BoundAt = DateTime.Now,
                });
            }
            else
            {
                existing.MacAddress = normalizedMac;
                existing.InterfaceName = interfaceName;
                existing.IsGateway = isGateway;
                existing.BoundAt = DateTime.Now;
            }

            _store.SaveSettings(_settings);
        }

        var error = ApplyOperations([BindOperation(interfaceIndex, ipAddress, normalizedMac)]);
        return error is null
            ? OperationResult.Success($"已绑定 {ipAddress} → {normalizedMac}（静态 ARP）")
            : OperationResult.Fail($"已加入信任列表，但静态绑定未写入：{error}");
    }

    /// <summary>把所有适配器的当前网关一次性加入信任列表并写静态条目（只弹一次 UAC）。</summary>
    public OperationResult BindGateways()
    {
        var (entries, readError) = _reader.ReadTable();
        if (readError is not null)
            return OperationResult.Fail(readError);

        var adapters = _reader.GetAdapters()
            .Select(a => WithGatewayMac(a, entries))
            .Where(a => !string.IsNullOrWhiteSpace(a.GatewayIp))
            .ToList();
        if (adapters.Count == 0)
            return OperationResult.Fail("没有找到默认网关，请确认网络已连接");

        var operations = new List<ElevatedApplyOperation>();
        var skipped = new List<string>();
        lock (_gate)
        {
            foreach (var adapter in adapters)
            {
                var mac = adapter.GatewayMac;
                if (string.IsNullOrWhiteSpace(mac) || !ArpTableReader.IsUnicastMac(mac))
                {
                    skipped.Add($"{adapter.Name}：网关 MAC 未知");
                    continue;
                }

                var key = ArpBinding.BindingKey(adapter.Index, adapter.GatewayIp!);
                var existing = _settings.Bindings.FirstOrDefault(b =>
                    string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));
                if (existing is null)
                {
                    _settings.Bindings.Add(new ArpBinding
                    {
                        InterfaceIndex = adapter.Index,
                        InterfaceName = adapter.Name,
                        IpAddress = adapter.GatewayIp!,
                        MacAddress = mac,
                        IsGateway = true,
                        BoundAt = DateTime.Now,
                    });
                }
                else
                {
                    existing.MacAddress = mac;
                    existing.InterfaceName = adapter.Name;
                    existing.IsGateway = true;
                    existing.BoundAt = DateTime.Now;
                }

                operations.Add(BindOperation(adapter.Index, adapter.GatewayIp!, mac));
            }

            if (operations.Count > 0)
                _store.SaveSettings(_settings);
        }

        if (operations.Count == 0)
            return OperationResult.Fail($"未找到可绑定的网关：{string.Join("；", skipped)}");

        var error = ApplyOperations(operations);
        RefreshNow();
        return error is null
            ? OperationResult.Success($"已绑定 {operations.Count} 个网关并写入静态 ARP")
            : OperationResult.Fail(
                $"已加入信任列表 {operations.Count} 个网关，但静态绑定未写入：{error}");
    }

    /// <summary>解除信任，并删除对应的静态条目（恢复动态 ARP）。</summary>
    public OperationResult RemoveBinding(int interfaceIndex, string ipAddress)
    {
        bool removed;
        lock (_gate)
        {
            removed = _settings.Bindings.RemoveAll(b =>
                string.Equals(b.Key, ArpBinding.BindingKey(interfaceIndex, ipAddress),
                    StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
                _store.SaveSettings(_settings);
        }

        var error = ApplyOperations([DeleteOperation(interfaceIndex, ipAddress)]);
        if (!removed && error is null)
            return OperationResult.Success("已删除静态 ARP 条目");
        if (error is not null)
            return OperationResult.Fail($"已解除信任，但静态条目删除失败：{error}");
        return OperationResult.Success("已解除绑定并恢复动态 ARP");
    }

    /// <summary>把当前所有网关 MAC 记录为新的基线（用于路由器更换后的重新学习）。</summary>
    public OperationResult LearnBaselines()
    {
        var (entries, error) = _reader.ReadTable();
        if (error is not null)
            return OperationResult.Fail(error);

        var adapters = _reader.GetAdapters();
        var learned = 0;
        lock (_gate)
        {
            foreach (var adapter in adapters)
            {
                if (string.IsNullOrWhiteSpace(adapter.GatewayIp))
                    continue;
                var neighbor = entries.FirstOrDefault(e =>
                    e.InterfaceIndex == adapter.Index && e.IpAddress == adapter.GatewayIp);
                if (neighbor is null)
                    continue;

                UpsertBaselineLocked(adapter, neighbor.MacAddress);
                learned++;
            }

            _store.SaveSettings(_settings);
        }

        RefreshNow();
        return learned == 0
            ? OperationResult.Fail("ARP 表中没有找到网关记录，请确认网络已连接")
            : OperationResult.Success($"已重新记录 {learned} 个网关的 MAC 基线");
    }

    /// <summary>重新把所有绑定与网关基线写成静态条目（需要管理员权限）。</summary>
    public OperationResult RepairAll()
    {
        List<ElevatedApplyOperation> operations;
        lock (_gate)
            operations = BuildRepairOperationsLocked();

        if (operations.Count == 0)
            return OperationResult.Fail("还没有绑定或网关基线，先绑定网关再试");

        var error = ApplyOperations(operations);
        if (error is not null)
            return OperationResult.Fail($"恢复静态绑定失败：{error}");

        RefreshNow();
        return OperationResult.Success($"已写入 {operations.Count} 条静态 ARP 绑定");
    }

    /// <summary>扫描当前各适配器所在 /24 网段，主动发现局域网设备。</summary>
    public async Task<OperationResult> ScanLanAsync()
    {
        IReadOnlyList<string> targets;
        lock (_gate)
        {
            if (_scanning)
                return OperationResult.Fail("扫描正在进行");
            _scanning = true;
            _scanDone = 0;
            _scanTotal = 0;
        }

        try
        {
            var adapters = _reader.GetAdapters();
            targets = BuildScanTargets(adapters);
            Volatile.Write(ref _scanTotal, targets.Count);

            var found = 0;
            var done = 0;
            using var semaphore = new SemaphoreSlim(48);
            var tasks = targets.Select(async ip =>
            {
                await semaphore.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (_reader.TryProbe(ip, out _))
                        Interlocked.Increment(ref found);
                }
                finally
                {
                    Interlocked.Increment(ref done);
                    Volatile.Write(ref _scanDone, done);
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
            RefreshNow();
            return OperationResult.Success(
                $"扫描完成：探测 {targets.Count} 个地址，发现 {found} 台在线设备");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"扫描失败：{ex.Message}");
        }
        finally
        {
            lock (_gate)
                _scanning = false;
        }
    }

    public OperationResult ClearEvents()
    {
        lock (_gate)
        {
            _events.Clear();
            _store.SaveEvents(_events);
        }

        return OperationResult.Success("事件记录已清空");
    }

    /// <summary>当前状态快照（界面轮询使用）。</summary>
    public ArpGuardSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var danger = _threats.Count(t => t.Level == ArpThreatLevel.Danger);
            var warning = _threats.Count(t => t.Level == ArpThreatLevel.Warning);
            var protectionKind = danger > 0
                ? "danger"
                : warning > 0
                    ? "warning"
                    : _monitoring
                        ? "active"
                        : "idle";
            var protectionText = danger > 0
                ? "检测到 ARP 威胁"
                : warning > 0
                    ? "存在可疑 ARP 记录"
                    : _monitoring
                        ? "ARP 防护运行中"
                        : "ARP 防护已停止";

            var gateways = _adapters
                .Where(a => !string.IsNullOrWhiteSpace(a.GatewayIp))
                .Select(a => $"{a.Name} · 网关 {a.GatewayIp} · {a.GatewayMac ?? "MAC 未知"}")
                .ToList();

            return new ArpGuardSnapshot
            {
                Timestamp = _lastRefresh == DateTime.MinValue ? DateTime.Now : _lastRefresh,
                Monitoring = _monitoring,
                AutoStart = _settings.AutoStart,
                AutoRepair = _settings.AutoRepair,
                Notify = _settings.Notify,
                IntervalSeconds = _settings.IntervalSeconds,
                IsElevated = IsElevated,
                Scanning = _scanning,
                ScanDone = Volatile.Read(ref _scanDone),
                ScanTotal = Volatile.Read(ref _scanTotal),
                ProtectionKind = protectionKind,
                ProtectionText = protectionText,
                Summary = $"监控{(_monitoring ? "已开启" : "已停止")} · 设备 {_devices.Count(d => d.IsPresent)}"
                          + $" · 绑定 {_settings.Bindings.Count} · 高危 {danger} · 警告 {warning}"
                          + (string.IsNullOrWhiteSpace(_lastError) ? string.Empty : $" · {_lastError}"),
                GatewaySummary = gateways.Count == 0
                    ? "未发现默认网关（请确认网络已连接）"
                    : string.Join("；", gateways),
                DangerCount = danger,
                WarningCount = warning,
                TrustedCount = _settings.Bindings.Count,
                PresentCount = _devices.Count(d => d.IsPresent),
                DataDirectory = ArpGuardStore.DataDirectory,
                Adapters = _adapters.ToList(),
                Devices = _devices.ToList(),
                Bindings = _settings.Bindings
                    .OrderBy(b => b.InterfaceIndex)
                    .ThenBy(b => b.IpAddress, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                Events = _events.ToList(),
            };
        }
    }

    #region 监控循环

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                RefreshCore();
            }
            catch (Exception ex)
            {
                lock (_gate)
                    _lastError = ex.Message;
            }

            var interval = 5;
            lock (_gate)
                interval = Math.Clamp(_settings.IntervalSeconds, 2, 60);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void RefreshCore()
    {
        if (_disposed)
            return;
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
            return;

        try
        {
            RefreshCoreCore();
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    private void RefreshCoreCore()
    {
        var (entries, readError) = _reader.ReadTable();
        var adapters = _reader.GetAdapters()
            .Select(a => WithGatewayMac(a, entries))
            .ToList();
        var raised = new List<ArpEventItem>();

        lock (_gate)
        {
            _neighbors = entries.ToList();
            _adapters = adapters;
            _lastError = readError ?? string.Empty;

            // 监控运行时首次见到网关才记录基线；已有绑定 / 基线时不覆盖，避免把攻击者记成“可信”。
            // 未开启监控的纯刷新不写任何文件，探针 / 预览不会改动用户数据。
            var baselinesChanged = _monitoring && LearnBaselinesLocked(entries, adapters);

            var threats = ArpTableAnalyzer.Analyze(
                _neighbors, adapters, _settings.Bindings, _settings.Gateways);
            var repairResults = TryAutoRepairLocked(threats);
            _threats = threats.ToList();

            foreach (var threat in threats)
            {
                if (threat.Level < ArpThreatLevel.Warning)
                    continue;
                if (!ShouldRaiseLocked(threat))
                    continue;

                var item = new ArpEventItem
                {
                    Time = DateTime.Now,
                    Level = threat.Level,
                    Kind = KindText(threat.Kind),
                    InterfaceName = threat.InterfaceName,
                    IpAddress = threat.IpAddress,
                    OldMac = threat.OldMac,
                    NewMac = threat.NewMac,
                    Message = threat.Message,
                    Resolution = repairResults.GetValueOrDefault(threat.Key) ?? string.Empty,
                };
                raised.Add(item);
            }

            if (raised.Count > 0)
            {
                _events.InsertRange(0, raised);
                if (_events.Count > MaxEvents)
                    _events.RemoveRange(MaxEvents, _events.Count - MaxEvents);
                _store.SaveEvents(_events);
            }

            if (baselinesChanged)
                _store.SaveSettings(_settings);

            _devices = BuildDevicesLocked(entries, adapters, threats);
            _lastRefresh = DateTime.Now;
            PruneCachesLocked();
        }

        foreach (var item in raised)
        {
            AlertRaised?.Invoke(item);
            if (_settings.Notify && item.Level == ArpThreatLevel.Danger)
                HostCallbacks.OnArpThreatDetected?.Invoke(item);
        }
    }

    /// <summary>首次见到网关时记录基线。返回是否发生了改动。</summary>
    private bool LearnBaselinesLocked(
        IReadOnlyList<ArpNeighborInfo> entries,
        IReadOnlyList<ArpAdapterInfo> adapters)
    {
        var changed = false;
        foreach (var adapter in adapters)
        {
            if (string.IsNullOrWhiteSpace(adapter.GatewayIp))
                continue;
            if (_settings.Bindings.Any(b =>
                    string.Equals(b.Key, ArpBinding.BindingKey(adapter.Index, adapter.GatewayIp),
                        StringComparison.OrdinalIgnoreCase)))
                continue;
            if (_settings.Gateways.Any(g =>
                    string.Equals(
                        ArpGatewayBaseline.BaselineKey(g.InterfaceIndex, g.GatewayIp),
                        ArpGatewayBaseline.BaselineKey(adapter.Index, adapter.GatewayIp),
                        StringComparison.OrdinalIgnoreCase)))
                continue;

            var neighbor = entries.FirstOrDefault(e =>
                e.InterfaceIndex == adapter.Index && e.IpAddress == adapter.GatewayIp);
            if (neighbor is null || !ArpTableReader.IsUnicastMac(neighbor.MacAddress))
                continue;

            // 网关 MAC 同时对应别的 IP 时不记录基线：这种表本身就可疑
            var shared = entries.Any(e =>
                e.InterfaceIndex == adapter.Index
                && e.IpAddress != adapter.GatewayIp
                && ArpTableAnalyzer.MacEquals(e.MacAddress, neighbor.MacAddress));
            if (shared)
                continue;

            _settings.Gateways.Add(new ArpGatewayBaseline
            {
                InterfaceIndex = adapter.Index,
                GatewayIp = adapter.GatewayIp,
                MacAddress = neighbor.MacAddress,
                LearnedAt = DateTime.Now,
            });
            changed = true;
        }

        return changed;
    }

    private Dictionary<string, string> TryAutoRepairLocked(IReadOnlyList<ArpThreat> threats)
    {
        var results = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!_settings.AutoRepair || !IsElevated)
            return results;

        foreach (var threat in threats.Where(t => t.Repairable))
        {
            var expected = ExpectedMacLocked(threat);
            if (string.IsNullOrWhiteSpace(expected))
                continue;

            var error = _reader.ApplyStatic(threat.InterfaceIndex, threat.IpAddress, expected);
            if (error is null)
            {
                results[threat.Key] = "已自动恢复静态绑定";
            }
            else
            {
                results[threat.Key] = $"自动恢复失败：{error}";
            }
        }

        return results;
    }

    private string? ExpectedMacLocked(ArpThreat threat)
    {
        var binding = _settings.Bindings.FirstOrDefault(b =>
            string.Equals(b.Key, ArpBinding.BindingKey(threat.InterfaceIndex, threat.IpAddress),
                StringComparison.OrdinalIgnoreCase));
        if (binding is not null)
            return binding.MacAddress;

        var baseline = _settings.Gateways.FirstOrDefault(g =>
            string.Equals(
                ArpGatewayBaseline.BaselineKey(g.InterfaceIndex, g.GatewayIp),
                ArpGatewayBaseline.BaselineKey(threat.InterfaceIndex, threat.IpAddress),
                StringComparison.OrdinalIgnoreCase));
        return baseline?.MacAddress;
    }

    private bool ShouldRaiseLocked(ArpThreat threat)
    {
        // 同一接口 + IP 的同类事件在冷却期内只报一次：攻击者不停更换 MAC 也不会刷屏
        var key = $"{threat.Kind}|{threat.InterfaceIndex}|{threat.IpAddress}";
        var now = DateTime.Now;
        if (_lastAlert.TryGetValue(key, out var last) && now - last < AlertCooldown)
            return false;
        _lastAlert[key] = now;
        return true;
    }

    private List<ArpDeviceRow> BuildDevicesLocked(
        IReadOnlyList<ArpNeighborInfo> entries,
        IReadOnlyList<ArpAdapterInfo> adapters,
        IReadOnlyList<ArpThreat> threats)
    {
        var rows = new List<ArpDeviceRow>();
        var adapterByIndex = adapters.ToDictionary(a => a.Index);
        var bindingKeys = _settings.Bindings
            .Select(b => b.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var conflictKeys = threats
            .Where(t => t.Kind == ArpThreatKind.SharedMac)
            .SelectMany(t => t.RelatedIps.Select(ip => NeighborKey(t.InterfaceIndex, ip)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changedKeys = threats
            .Where(t => t.Kind is ArpThreatKind.BindingMacChanged or ArpThreatKind.GatewayMacChanged
                or ArpThreatKind.InvalidMac)
            .Select(t => NeighborKey(t.InterfaceIndex, t.IpAddress))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var noteByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var threat in threats)
        {
            var key = NeighborKey(threat.InterfaceIndex, threat.IpAddress);
            if (!noteByKey.ContainsKey(key))
                noteByKey[key] = threat.Message;
        }

        var currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var neighbor in entries)
        {
            if (!IsVisibleIp(neighbor.IpAddress))
                continue;
            // 未完成的邻居项（00-00-00-00-00-00）与广播条目没有参考价值，列表里不展示
            var normalizedMac = ArpTableAnalyzer.NormalizeMac(neighbor.MacAddress);
            if (normalizedMac.Length == 0
                || normalizedMac.All(c => c == '0')
                || normalizedMac == "FFFFFFFFFFFF")
                continue;

            var key = NeighborKey(neighbor.InterfaceIndex, neighbor.IpAddress);
            currentKeys.Add(key);
            var lastSeen = UpdateSeenLocked(key, neighbor.MacAddress);

            var adapter = adapterByIndex.GetValueOrDefault(neighbor.InterfaceIndex);
            var isGateway = adapter is not null
                            && string.Equals(adapter.GatewayIp, neighbor.IpAddress,
                                StringComparison.OrdinalIgnoreCase);
            var isTrusted = bindingKeys.Contains(
                ArpBinding.BindingKey(neighbor.InterfaceIndex, neighbor.IpAddress));

            var (kind, text) = conflictKeys.Contains(key)
                ? ("conflict", "冲突")
                : changedKeys.Contains(key)
                    ? ("changed", "异常")
                    : isTrusted
                        ? ("trusted", "已绑定")
                        : isGateway
                            ? ("gateway", "网关")
                            : ("new", "新设备");

            rows.Add(new ArpDeviceRow
            {
                InterfaceIndex = neighbor.InterfaceIndex,
                InterfaceName = adapter?.Name ?? $"接口 {neighbor.InterfaceIndex}",
                IpAddress = neighbor.IpAddress,
                MacAddress = neighbor.MacAddress,
                IsStatic = neighbor.IsStatic,
                IsGateway = isGateway,
                IsTrusted = isTrusted,
                IsPresent = true,
                StatusKind = kind,
                StatusText = text,
                Note = noteByKey.GetValueOrDefault(key) ?? string.Empty,
                LastSeen = lastSeen,
            });
        }

        // 绑定过但当前不在表里的地址也列出来，避免“绑定丢了”看不见
        foreach (var binding in _settings.Bindings)
        {
            var key = NeighborKey(binding.InterfaceIndex, binding.IpAddress);
            if (currentKeys.Contains(key))
                continue;

            var adapter = adapterByIndex.GetValueOrDefault(binding.InterfaceIndex);
            rows.Add(new ArpDeviceRow
            {
                InterfaceIndex = binding.InterfaceIndex,
                InterfaceName = adapter?.Name ?? binding.InterfaceName,
                IpAddress = binding.IpAddress,
                MacAddress = binding.MacAddress,
                IsStatic = false,
                IsGateway = binding.IsGateway,
                IsTrusted = true,
                IsPresent = false,
                StatusKind = "offline",
                StatusText = "离线",
                Note = "绑定的地址当前不在 ARP 表中",
                LastSeen = _seen.TryGetValue(key, out var seen) ? seen.LastSeen : binding.BoundAt,
            });
        }

        return rows
            .OrderByDescending(r => r.IsPresent)
            .ThenByDescending(r => r.IsGateway)
            .ThenByDescending(r => r.IsTrusted)
            .ThenBy(r => r.InterfaceIndex)
            .ThenBy(r => IpSortValue(r.IpAddress))
            .ToList();
    }

    private DateTime UpdateSeenLocked(string key, string mac)
    {
        var now = DateTime.Now;
        if (_seen.TryGetValue(key, out var seen))
        {
            if (!ArpTableAnalyzer.MacEquals(seen.Mac, mac))
                _seen[key] = (now, mac);
            return _seen[key].LastSeen;
        }

        _seen[key] = (now, mac);
        return now;
    }

    private void PruneCachesLocked()
    {
        var now = DateTime.Now;
        foreach (var key in _lastAlert
                     .Where(pair => now - pair.Value > TimeSpan.FromMinutes(10))
                     .Select(pair => pair.Key)
                     .ToList())
            _lastAlert.Remove(key);

        // 只保留当前 ARP 表 / 绑定里的键，避免内存随设备更换无限增长
        var current = _neighbors
            .Select(n => NeighborKey(n.InterfaceIndex, n.IpAddress))
            .Concat(_settings.Bindings.Select(b => NeighborKey(b.InterfaceIndex, b.IpAddress)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _seen.Keys.Where(key => !current.Contains(key)).ToList())
            _seen.Remove(key);
    }

    #endregion

    #region 提权写静态条目

    private string? ApplyOperations(IReadOnlyList<ElevatedApplyOperation> operations)
    {
        if (operations.Count == 0)
            return null;

        if (IsElevated)
            return ApplyLocally(operations, out _);

        var tag = Guid.NewGuid().ToString("N");
        var requestFile = Path.Combine(Path.GetTempPath(), $"devenv_arpguard_{tag}.json");
        var resultFile = Path.Combine(Path.GetTempPath(), $"devenv_arpguard_result_{tag}.json");

        try
        {
            var request = new ElevatedApplyRequest
            {
                Operations = operations.ToList(),
                ResultFile = resultFile,
            };
            File.WriteAllText(requestFile, JsonSerializer.Serialize(request, JsonOptions));

            var startInfo = BuildElevatedStartInfo(requestFile);
            if (startInfo is null)
                return "无法确定当前程序路径";

            using var process = Process.Start(startInfo);
            if (process is null)
                return "无法启动提权进程";
            process.WaitForExit(60_000);

            if (!File.Exists(resultFile))
                return "未获得管理员权限，静态绑定未写入";

            var result = JsonSerializer.Deserialize<ElevatedApplyResult>(
                File.ReadAllText(resultFile), JsonOptions);
            if (result is not { Success: true })
                return result?.Error ?? "静态绑定写入失败";
            return null;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return "已取消管理员授权";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        finally
        {
            TryDelete(requestFile);
            TryDelete(resultFile);
        }
    }

    private static string? ApplyLocally(
        IReadOnlyList<ElevatedApplyOperation> operations,
        out int applied)
    {
        var reader = new ArpTableReader();
        var errors = new List<string>();
        applied = 0;
        foreach (var operation in operations)
        {
            var error = string.Equals(operation.Action, "delete", StringComparison.OrdinalIgnoreCase)
                ? reader.DeleteEntry(operation.InterfaceIndex, operation.IpAddress)
                : reader.ApplyStatic(operation.InterfaceIndex, operation.IpAddress, operation.MacAddress);
            if (error is null)
                applied++;
            else
                errors.Add($"{operation.IpAddress}：{error}");
        }

        return errors.Count == 0 ? null : string.Join("；", errors.Take(3));
    }

    private static ProcessStartInfo? BuildElevatedStartInfo(string requestFile)
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
            return null;

        string fileName;
        var arguments = $"\"{ElevatedArgument}\" \"{requestFile}\"";
        if (Path.GetFileNameWithoutExtension(executable)
            .Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var dll = Path.Combine(AppContext.BaseDirectory, HostIdentity.AssemblyFileName);
            if (!File.Exists(dll))
                return null;
            fileName = executable;
            arguments = $"\"{dll}\" {arguments}";
        }
        else
        {
            fileName = executable;
        }

        return new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            Verb = "runas",
            UseShellExecute = true,
            WorkingDirectory = Environment.CurrentDirectory,
        };
    }

    /// <summary>提权子进程入口：读取请求、写 / 删静态 ARP 条目、回写结果后退出。</summary>
    public static int ExecuteElevatedRequest(string requestFile)
    {
        ElevatedApplyRequest? request = null;
        try
        {
            request = JsonSerializer.Deserialize<ElevatedApplyRequest>(
                File.ReadAllText(requestFile), JsonOptions)
                ?? throw new InvalidOperationException("提权请求数据无效");

            var error = ApplyLocally(request.Operations, out var applied);
            WriteElevatedResult(request.ResultFile, new ElevatedApplyResult
            {
                Success = error is null,
                Error = error,
                Applied = applied,
            });
            return error is null ? 0 : 1;
        }
        catch (Exception ex)
        {
            try
            {
                if (request is not null)
                {
                    WriteElevatedResult(request.ResultFile, new ElevatedApplyResult
                    {
                        Success = false,
                        Error = ex.Message,
                    });
                }
            }
            catch
            {
                // 主进程会自行报告失败
            }
            return 1;
        }
    }

    private static void WriteElevatedResult(string file, ElevatedApplyResult result)
    {
        if (!string.IsNullOrWhiteSpace(file))
            File.WriteAllText(file, JsonSerializer.Serialize(result, JsonOptions));
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 临时文件清理失败可忽略
        }
    }

    #endregion

    #region 工具

    private void UpdateSettings(Action<ArpGuardSettings> update)
    {
        lock (_gate)
        {
            update(_settings);
            _store.SaveSettings(_settings);
        }
    }

    /// <summary>
    /// 全部显式绑定 + 未单独绑定的网关基线，转成静态条目写入操作。
    /// <paramref name="verifyEntries"/> 非空时（启动恢复），只保留当前 ARP 表里 MAC 仍与基线一致的网关，
    /// 防止换网络后把旧网关 MAC 写死；用户点「重新应用静态绑定」时传 null，强制写回全部。
    /// </summary>
    private List<ElevatedApplyOperation> BuildRepairOperationsLocked(
        IReadOnlyList<ArpNeighborInfo>? verifyEntries = null)
    {
        var operations = _settings.Bindings
            .Select(b => BindOperation(b.InterfaceIndex, b.IpAddress, b.MacAddress))
            .ToList();

        foreach (var baseline in _settings.Gateways)
        {
            if (_settings.Bindings.Any(b =>
                    string.Equals(b.Key, ArpBinding.BindingKey(baseline.InterfaceIndex, baseline.GatewayIp),
                        StringComparison.OrdinalIgnoreCase)))
                continue;

            if (verifyEntries is not null)
            {
                var current = verifyEntries.FirstOrDefault(e =>
                    e.InterfaceIndex == baseline.InterfaceIndex
                    && e.IpAddress == baseline.GatewayIp);
                if (current is null || !ArpTableAnalyzer.MacEquals(current.MacAddress, baseline.MacAddress))
                    continue;
            }

            operations.Add(BindOperation(baseline.InterfaceIndex, baseline.GatewayIp, baseline.MacAddress));
        }

        return operations;
    }

    private void UpsertBaselineLocked(ArpAdapterInfo adapter, string macAddress)
    {
        var key = ArpGatewayBaseline.BaselineKey(adapter.Index, adapter.GatewayIp!);
        var baseline = _settings.Gateways.FirstOrDefault(g =>
            string.Equals(
                ArpGatewayBaseline.BaselineKey(g.InterfaceIndex, g.GatewayIp),
                key, StringComparison.OrdinalIgnoreCase));
        if (baseline is null)
        {
            _settings.Gateways.Add(new ArpGatewayBaseline
            {
                InterfaceIndex = adapter.Index,
                GatewayIp = adapter.GatewayIp!,
                MacAddress = macAddress,
                LearnedAt = DateTime.Now,
            });
        }
        else
        {
            baseline.MacAddress = macAddress;
            baseline.LearnedAt = DateTime.Now;
        }
    }

    private static ArpAdapterInfo WithGatewayMac(
        ArpAdapterInfo adapter,
        IReadOnlyList<ArpNeighborInfo> entries)
    {
        if (string.IsNullOrWhiteSpace(adapter.GatewayIp))
            return adapter;
        var mac = entries.FirstOrDefault(e =>
            e.InterfaceIndex == adapter.Index && e.IpAddress == adapter.GatewayIp)?.MacAddress;
        return new ArpAdapterInfo
        {
            Index = adapter.Index,
            Name = adapter.Name,
            Description = adapter.Description,
            MacAddress = adapter.MacAddress,
            Ipv4Addresses = adapter.Ipv4Addresses,
            GatewayIp = adapter.GatewayIp,
            GatewayMac = mac,
        };
    }

    private static IReadOnlyList<string> BuildScanTargets(IReadOnlyList<ArpAdapterInfo> adapters)
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in adapters)
        {
            foreach (var addressText in adapter.Ipv4Addresses)
            {
                if (!IPAddress.TryParse(addressText, out var address)
                    || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                    continue;

                var bytes = address.GetAddressBytes();
                for (var host = 1; host <= 254; host++)
                {
                    if (host == bytes[3])
                        continue;
                    targets.Add($"{bytes[0]}.{bytes[1]}.{bytes[2]}.{host}");
                }
            }
        }

        return targets.ToList();
    }

    private static string NeighborKey(int interfaceIndex, string ipAddress) =>
        $"{interfaceIndex}|{ipAddress}";

    private static long IpSortValue(string text)
    {
        if (!IPAddress.TryParse(text, out var ip))
            return long.MaxValue;
        var bytes = ip.GetAddressBytes();
        if (bytes.Length != 4)
            return long.MaxValue;
        return ((long)bytes[0] << 24) | ((long)bytes[1] << 16) | ((long)bytes[2] << 8) | bytes[3];
    }

    private static bool IsVisibleIp(string text)
    {
        if (!IPAddress.TryParse(text, out var ip)
            || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var bytes = ip.GetAddressBytes();
        if (bytes[0] == 0 || bytes[0] == 127 || bytes[0] >= 224)
            return false;
        return !(bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255);
    }

    private static ElevatedApplyOperation BindOperation(
        int interfaceIndex, string ipAddress, string macAddress) => new()
    {
        Action = "bind",
        InterfaceIndex = interfaceIndex,
        IpAddress = ipAddress,
        MacAddress = macAddress,
    };

    private static ElevatedApplyOperation DeleteOperation(int interfaceIndex, string ipAddress) => new()
    {
        Action = "delete",
        InterfaceIndex = interfaceIndex,
        IpAddress = ipAddress,
    };

    private static string KindText(ArpThreatKind kind) => kind switch
    {
        ArpThreatKind.GatewayMacChanged => "网关 MAC 变化",
        ArpThreatKind.GatewayMissing => "网关记录丢失",
        ArpThreatKind.BindingMacChanged => "绑定 MAC 变化",
        ArpThreatKind.BindingNotStatic => "静态绑定被改写",
        ArpThreatKind.BindingMissing => "绑定地址离线",
        ArpThreatKind.SharedMac => "同一 MAC 多 IP",
        ArpThreatKind.InvalidMac => "异常 MAC",
        _ => kind.ToString(),
    };

    #endregion

    public void Dispose()
    {
        lock (_gate)
            _disposed = true;
        StopMonitoring();
    }
}

/// <summary>提权子进程的请求：一批静态 ARP 写入 / 删除操作。</summary>
internal sealed class ElevatedApplyRequest
{
    public List<ElevatedApplyOperation> Operations { get; set; } = [];

    public string ResultFile { get; set; } = string.Empty;
}

/// <summary>提权子进程中的单个操作。</summary>
internal sealed class ElevatedApplyOperation
{
    public string Action { get; set; } = "bind";

    public int InterfaceIndex { get; set; }

    public string IpAddress { get; set; } = string.Empty;

    public string MacAddress { get; set; } = string.Empty;
}

/// <summary>提权子进程的执行结果。</summary>
internal sealed class ElevatedApplyResult
{
    public bool Success { get; set; }

    public string? Error { get; set; }

    public int Applied { get; set; }
}
