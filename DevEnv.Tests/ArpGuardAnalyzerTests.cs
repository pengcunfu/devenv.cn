using DevEnv.Core.ArpGuard.Models;
using DevEnv.Core.ArpGuard.Services;

namespace DevEnv.Tests;

/// <summary>ARP 表分析（纯逻辑）的判定规则。</summary>
public sealed class ArpGuardAnalyzerTests
{
    private const int InterfaceIndex = 12;

    private static ArpAdapterInfo Adapter(string? gatewayIp = "192.168.1.1") => new()
    {
        Index = InterfaceIndex,
        Name = "以太网",
        Ipv4Addresses = ["192.168.1.100"],
        GatewayIp = gatewayIp,
    };

    private static ArpNeighborInfo Neighbor(string ip, string mac, bool isStatic = false) => new()
    {
        InterfaceIndex = InterfaceIndex,
        IpAddress = ip,
        MacAddress = mac,
        IsStatic = isStatic,
    };

    private static ArpGatewayBaseline Baseline(string ip, string mac) => new()
    {
        InterfaceIndex = InterfaceIndex,
        GatewayIp = ip,
        MacAddress = mac,
    };

    private static ArpBinding Binding(string ip, string mac) => new()
    {
        InterfaceIndex = InterfaceIndex,
        InterfaceName = "以太网",
        IpAddress = ip,
        MacAddress = mac,
    };

    [Fact]
    public void NormalGatewayAndHostsProduceNoThreats()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [
                Neighbor("192.168.1.1", "AA-BB-CC-DD-EE-01", isStatic: true),
                Neighbor("192.168.1.20", "AA-BB-CC-DD-EE-20"),
            ],
            [Adapter()],
            [],
            [Baseline("192.168.1.1", "AA-BB-CC-DD-EE-01")]);

        Assert.Empty(threats);
    }

    [Fact]
    public void GatewayMacChangeIsDangerAndRepairable()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [Neighbor("192.168.1.1", "22-33-44-55-66-77")],
            [Adapter()],
            [],
            [Baseline("192.168.1.1", "AA-BB-CC-DD-EE-01")]);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.GatewayMacChanged, threat.Kind);
        Assert.Equal(ArpThreatLevel.Danger, threat.Level);
        Assert.True(threat.Repairable);
        Assert.Equal("AA-BB-CC-DD-EE-01", threat.OldMac);
        Assert.Equal("22-33-44-55-66-77", threat.NewMac);
    }

    [Fact]
    public void BindingMacChangeIsDanger()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [Neighbor("192.168.1.20", "AA-BB-CC-DD-EE-99")],
            [Adapter(gatewayIp: null)],
            [Binding("192.168.1.20", "AA-BB-CC-DD-EE-20")],
            []);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.BindingMacChanged, threat.Kind);
        Assert.Equal(ArpThreatLevel.Danger, threat.Level);
        Assert.True(threat.Repairable);
    }

    [Fact]
    public void BindingRevertedToDynamicIsWarning()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [Neighbor("192.168.1.20", "AA-BB-CC-DD-EE-20")],
            [Adapter(gatewayIp: null)],
            [Binding("192.168.1.20", "AA-BB-CC-DD-EE-20")],
            []);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.BindingNotStatic, threat.Kind);
        Assert.Equal(ArpThreatLevel.Warning, threat.Level);
        Assert.True(threat.Repairable);
    }

    [Fact]
    public void MissingBindingIsInformational()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [Neighbor("192.168.1.30", "AA-BB-CC-DD-EE-30")],
            [Adapter(gatewayIp: null)],
            [Binding("192.168.1.20", "AA-BB-CC-DD-EE-20")],
            []);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.BindingMissing, threat.Kind);
        Assert.Equal(ArpThreatLevel.Info, threat.Level);
    }

    [Fact]
    public void SharedMacInvolvingGatewayIsDanger()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [
                Neighbor("192.168.1.1", "AA-BB-CC-DD-EE-01"),
                Neighbor("192.168.1.66", "AA-BB-CC-DD-EE-01"),
            ],
            [Adapter()],
            [],
            [Baseline("192.168.1.1", "AA-BB-CC-DD-EE-01")]);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.SharedMac, threat.Kind);
        Assert.Equal(ArpThreatLevel.Danger, threat.Level);
        Assert.False(threat.Repairable);
        Assert.Contains("192.168.1.66", threat.RelatedIps);
    }

    [Fact]
    public void SharedMacWithoutGatewayOrBindingIsWarning()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [
                Neighbor("192.168.1.20", "AA-BB-CC-DD-EE-20"),
                Neighbor("192.168.1.21", "AA-BB-CC-DD-EE-20"),
            ],
            [Adapter(gatewayIp: null)],
            [],
            []);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.SharedMac, threat.Kind);
        Assert.Equal(ArpThreatLevel.Warning, threat.Level);
    }

    [Fact]
    public void GatewayWithMulticastMacIsDanger()
    {
        var threats = ArpTableAnalyzer.Analyze(
            [Neighbor("192.168.1.1", "FF-FF-FF-FF-FF-FF")],
            [Adapter()],
            [],
            [Baseline("192.168.1.1", "AA-BB-CC-DD-EE-01")]);

        var threat = Assert.Single(threats);
        Assert.Equal(ArpThreatKind.InvalidMac, threat.Kind);
        Assert.Equal(ArpThreatLevel.Danger, threat.Level);
    }

    [Theory]
    [InlineData("aa-bb-cc-dd-ee-ff", "AABBCCDDEEFF")]
    [InlineData("AA:BB:CC:DD:EE:FF", "AABBCCDDEEFF")]
    [InlineData("aa.bb.cc.dd.ee.ff", "AABBCCDDEEFF")]
    public void NormalizeMacIgnoresSeparatorsAndCase(string input, string expected)
    {
        Assert.Equal(expected, ArpTableAnalyzer.NormalizeMac(input));
        Assert.True(ArpTableAnalyzer.MacEquals(input, "AA-BB-CC-DD-EE-FF"));
    }
}
