namespace DevEnv.Core.Wifi.Models;

/// <summary>本机已保存的一个 WiFi 配置及密码读取结果。</summary>
public sealed class WifiProfileInfo
{
    public int Index { get; init; }
    public required string Name { get; init; }
    public string Password { get; init; } = "";
    public bool IsCurrent { get; init; }
    public bool NeedsAdmin { get; init; }
    public bool IsOpen { get; init; }
}

public sealed record WifiScanResult(
    bool Ok,
    string Error,
    IReadOnlyList<WifiProfileInfo> Profiles,
    bool Elevated);
