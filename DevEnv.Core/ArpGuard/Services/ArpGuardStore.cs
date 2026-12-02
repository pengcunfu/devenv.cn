using System.Text.Json;
using System.Text.Json.Serialization;
using DevEnv.Core.ArpGuard.Models;

namespace DevEnv.Core.ArpGuard.Services;

/// <summary>
/// ARP 防护的本地存储：设置、网关基线与事件日志放在
/// 文档\FNSoftware\DevEnv\ArpGuard\，不污染 data.json。
/// </summary>
public sealed class ArpGuardStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public ArpGuardStore()
    {
        Directory.CreateDirectory(DataDirectory);
    }

    public static string DataDirectory { get; } = Path.Combine(AppPaths.UserDataDirectory, "ArpGuard");

    public static string SettingsPath { get; } = Path.Combine(DataDirectory, "settings.json");

    public static string EventsPath { get; } = Path.Combine(DataDirectory, "events.json");

    public ArpGuardSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new ArpGuardSettings();
            var settings = JsonSerializer.Deserialize<ArpGuardSettings>(
                File.ReadAllText(SettingsPath), SerializerOptions);
            settings ??= new ArpGuardSettings();
            settings.IntervalSeconds = Math.Clamp(settings.IntervalSeconds, 2, 60);
            settings.Bindings ??= [];
            settings.Gateways ??= [];
            return settings;
        }
        catch
        {
            // 配置损坏不阻断防护：按默认值起步，下次保存时覆盖回合法 JSON
            return new ArpGuardSettings();
        }
    }

    public void SaveSettings(ArpGuardSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, SerializerOptions));
        }
        catch
        {
            // 保存失败不影响本次运行；界面上还会有后续操作再触发保存
        }
    }

    public List<ArpEventItem> LoadEvents()
    {
        try
        {
            if (!File.Exists(EventsPath))
                return [];
            return JsonSerializer.Deserialize<List<ArpEventItem>>(
                       File.ReadAllText(EventsPath), SerializerOptions)
                   ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void SaveEvents(IReadOnlyList<ArpEventItem> events)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(EventsPath, JsonSerializer.Serialize(events, SerializerOptions));
        }
        catch
        {
            // 日志写失败不打断防护
        }
    }
}
