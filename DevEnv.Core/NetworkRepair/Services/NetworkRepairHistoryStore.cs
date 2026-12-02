using System.IO;
using System.Text.Json;
using DevEnv.Core.NetworkRepair.Models;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>
/// 断网修复的本地数据：修复历史（含 hosts 备份）都放在
/// <c>文档\FNSoftware\DevEnv\NetworkRepair\</c>，与其它模块的子目录约定一致。
/// </summary>
public sealed class NetworkRepairHistoryStore
{
    private const int MaxEntries = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();

    public static string Directory { get; } = Path.Combine(
        AppPaths.UserDataDirectory,
        "NetworkRepair");

    public static string HostsBackupDirectory => Path.Combine(Directory, "hosts");

    public static string HistoryFilePath => Path.Combine(Directory, "history.json");

    public IReadOnlyList<RepairHistoryEntry> Load()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(HistoryFilePath))
                    return [];
                var list = JsonSerializer.Deserialize<List<RepairHistoryEntry>>(
                    File.ReadAllText(HistoryFilePath), JsonOptions);
                return list is null ? [] : list.OrderByDescending(e => e.Timestamp).ToList();
            }
            catch
            {
                return [];
            }
        }
    }

    public RepairHistoryEntry Add(RepairHistoryEntry entry)
    {
        lock (_gate)
        {
            var list = Load().ToList();
            list.Insert(0, entry);
            if (list.Count > MaxEntries)
                list.RemoveRange(MaxEntries, list.Count - MaxEntries);
            Save(list);
            return entry;
        }
    }

    /// <summary>清空历史记录；不会删除 hosts 备份文件，方便用户仍能手动还原。</summary>
    public void Clear()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(HistoryFilePath))
                    File.Delete(HistoryFilePath);
            }
            catch
            {
                // 记录删不掉不影响修复功能
            }
        }
    }

    private static void Save(IReadOnlyList<RepairHistoryEntry> entries)
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(HistoryFilePath, JsonSerializer.Serialize(entries, JsonOptions));
    }
}