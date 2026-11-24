using System.Net;

namespace Recipes.Api.Tests;

public class WebFetcherTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]          // home router
    [InlineData("100.101.102.103")]      // Tailscale (carrier-grade NAT range)
    [InlineData("169.254.169.254")]      // cloud metadata
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("fe80::1")]
    [InlineData("fd7a:115c:a1e0::1")]    // Tailscale IPv6
    [InlineData("::ffff:127.0.0.1")]     // IPv4 loopback written as IPv6
    [InlineData("::ffff:192.168.1.1")]
    public void Internal_addresses_are_blocked(string address)
    {
        Assert.False(WebFetcher.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]           // just outside the 172.16/12 private range
    [InlineData("100.128.0.1")]          // just outside 100.64/10
    [InlineData("185.11.24.10")]
    [InlineData("2a00:1450:4001:80b::200e")]
    public void Public_addresses_are_allowed(string address)
    {
        Assert.True(WebFetcher.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("https://www.lamaistas.lt/receptas/x-1", true)]
    [InlineData("http://example.lt/a", true)]
    [InlineData("  https://example.lt/a  ", true)]
    [InlineData("example.lt/a", false)]
    [InlineData("ftp://example.lt/a", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://example.lt:8080/a", false)]  // only the default ports
    [InlineData("https://user:pass@example.lt/a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_plain_web_links_are_accepted(string? value, bool accepted)
    {
        Assert.Equal(accepted, WebFetcher.ParseWebUrl(value) is not null);
    }
}
