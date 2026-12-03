namespace DevEnv.Core.Models;

/// <summary>熔岩绿色版进程（服务页一行）。</summary>
public sealed class LavaProcessItem
{
    public required string Name { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required string Status { get; init; }
    public required string StatusText { get; init; }
    public required string StatusColor { get; init; }
    public int? ProcessId { get; init; }
    public bool CanStart { get; init; }
    public bool CanStop { get; init; }
    public bool NeedsInstall { get; init; }
}

/// <summary>下载记录（历史页 / 活动页共用）。</summary>
public sealed class DownloadItem
{
    public required string Id { get; init; }
    public required string SoftwareName { get; init; }
    public required string Version { get; init; }
    public required string FileName { get; init; }
    public required string FilePath { get; init; }
    public required string Url { get; init; }
    public required string Status { get; init; }
    public required string StatusText { get; init; }
    public int Progress { get; init; }
    public string SpeedText { get; init; } = string.Empty;
    public string SizeText { get; init; } = string.Empty;
    public string StartTime { get; init; } = string.Empty;
    public string EndTime { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;
    public bool CanOpen { get; init; }
    public bool IsActive { get; init; }
}

public sealed class DownloadStats
{
    public int Total { get; init; }
    public int Completed { get; init; }
    public int Failed { get; init; }
    public int Downloading { get; init; }
    public long TotalBytes { get; init; }
    public string TotalBytesText { get; init; } = string.Empty;
}

public sealed class DownloadListResult
{
    public IReadOnlyList<DownloadItem> Items { get; init; } = [];
    public DownloadStats Stats { get; init; } = new();
}

public sealed class CatalogVersion
{
    public required string Version { get; init; }
    public required string Url { get; init; }
    public required string FileName { get; init; }
}

public sealed class CatalogItem
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Icon { get; init; }
    public IReadOnlyList<CatalogVersion> Versions { get; init; } = [];
}

public sealed class CatalogCategory
{
    public required string Category { get; init; }
    public IReadOnlyList<CatalogItem> Items { get; init; } = [];
}

public sealed class MirrorToolOption
{
    public required string Key { get; init; }
    public required string Label { get; init; }
}

public sealed class MirrorItem
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Url { get; init; }
    public double? ResponseTimeMs { get; init; }
}

public sealed class MirrorInfo
{
    public required string Tool { get; init; }
    public IReadOnlyList<MirrorToolOption> Tools { get; init; } = [];
    public string? Current { get; init; }
    public IReadOnlyList<MirrorItem> Mirrors { get; init; } = [];
}

public sealed class MirrorTestResult
{
    public IReadOnlyList<MirrorItem> Mirrors { get; init; } = [];
    public MirrorItem? Recommended { get; init; }
}