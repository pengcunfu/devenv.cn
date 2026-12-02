using System.Net;
using DevEnv.Core.NetworkRepair.Models;
using DevEnv.Core.NetworkRepair.Services;

namespace DevEnv.Tests;

/// <summary>断网修复里可纯函数化的解析 / 判定逻辑。</summary>
public sealed class NetworkRepairTests
{
    [Fact]
    public void ParseEntries_IgnoresCommentsBlanksAndInvalidLines()
    {
        const string text =
            "# 这是注释\r\n"
            + "\r\n"
            + "127.0.0.1 localhost\r\n"
            + "10.0.0.8 dev.local   # 行尾注释\r\n"
            + "not-an-ip example.com\r\n"
            + "::1 ip6-localhost\r\n";

        var entries = HostsInspector.ParseEntries(text);

        Assert.Equal(3, entries.Count);
        Assert.Equal("localhost", Assert.Single(entries[0].Hosts));
        Assert.Equal(4, entries[1].LineNumber);
        Assert.Equal("dev.local", Assert.Single(entries[1].Hosts));
        Assert.Equal(IPAddress.Parse("::1"), entries[2].Address);
    }

    [Theory]
    [InlineData("127.0.0.1", new[] { "www.microsoft.com" }, true)]
    [InlineData("0.0.0.0", new[] { "windowsupdate.com" }, true)]
    [InlineData("192.168.1.10", new[] { "update.microsoft.com" }, true)]
    [InlineData("127.0.0.1", new[] { "dev.local" }, false)]
    [InlineData("10.0.0.8", new[] { "git.internal" }, false)]
    [InlineData("40.76.4.15", new[] { "www.microsoft.com" }, false)]
    public void HostsEntry_FlagsOnlySensitiveDomainsPointingToPrivateAddresses(
        string address,
        string[] hosts,
        bool expected)
    {
        var entry = new HostsInspector.HostsEntry
        {
            LineNumber = 1,
            Address = IPAddress.Parse(address),
            Hosts = hosts,
        };

        Assert.Equal(expected, entry.IsSuspicious);
    }

    [Theory]
    [InlineData("127.0.0.1:7890", 7890)]
    [InlineData("http://127.0.0.1:1080/", 1080)]
    [InlineData("http=127.0.0.1:8080;https=127.0.0.1:8081", 8080)]
    [InlineData("https=10.0.0.2:8443", 8443)]
    [InlineData("ftp=127.0.0.1:21", 21)]
    public void ParseProxyEndpoint_ReadsCommonProxyFormats(string server, int expectedPort)
    {
        var endpoint = ProxyInspector.ParseProxyEndpoint(server);

        Assert.NotNull(endpoint);
        Assert.Equal(expectedPort, endpoint!.Value.Port);
        Assert.Equal(System.Net.Sockets.AddressFamily.InterNetwork, endpoint.Value.Address.AddressFamily);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-proxy")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:99999")]
    public void ParseProxyEndpoint_RejectsInvalidValues(string? server)
    {
        Assert.Null(ProxyInspector.ParseProxyEndpoint(server ?? string.Empty));
    }

    [Theory]
    [InlineData("223.5.5.5", true)]
    [InlineData("119.29.29.29", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("192.168.1.1", false)]
    [InlineData("10.0.0.1", false)]
    public void IsKnownDns_RecognizesPublicResolvers(string server, bool expected)
    {
        Assert.Equal(expected, AdapterInspector.IsKnownDns(server));
    }

    [Fact]
    public void DiagnosticReport_ComputesHealthScoreAndOverview()
    {
        var report = new DiagnosticReport
        {
            Checks =
            [
                Check(CheckStatus.Ok),
                Check(CheckStatus.Warning),
                Check(CheckStatus.Error),
                Check(CheckStatus.Info),
            ],
        };

        Assert.Equal(1, report.ErrorCount);
        Assert.Equal(1, report.WarningCount);
        Assert.Equal(2, report.ProblemCount);
        Assert.Equal(72, report.HealthScore);
        Assert.Equal(CheckStatus.Error, report.OverviewStatus);
    }

    [Fact]
    public void DiagnosticReport_ScoreNeverGoesNegative()
    {
        var report = new DiagnosticReport
        {
            Checks = Enumerable.Range(0, 10).Select(_ => Check(CheckStatus.Error)).ToList(),
        };

        Assert.Equal(0, report.HealthScore);
    }

    private static DiagnosticCheckView Check(CheckStatus status) => new()
    {
        Key = status.ToString(),
        Title = status.ToString(),
        Status = status,
        Summary = status.ToString(),
    };
}