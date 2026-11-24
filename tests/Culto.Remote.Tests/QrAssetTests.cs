using System.Net;
using Culto.Remote;
using Xunit;

namespace Culto.Remote.Tests;

public sealed class QrAssetTests
{
    [Fact]
    public async Task QrReaderAndDecoderAreServedLocallyBeforePairing()
    {
        await using var host = new RemoteHost();
        await host.StartAsync(0, () => new RemoteSnapshot("QR", "", "", false, false, 70, 0, 0, []),
            _ => Task.FromResult(new CommandResult(true, "OK")), loopbackOnly: true, requireToken: true);
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}") };
        foreach (var asset in new[] { "qr-scanner.js", "jsQR.js" })
        {
            using var response = await client.GetAsync("/assets/" + asset);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
            Assert.NotEmpty(await response.Content.ReadAsByteArrayAsync());
            var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
            Assert.Contains("script-src 'self'", policy);
            Assert.Contains("blob:", policy);
        }
        using var license = await client.GetAsync("/assets/jsQR.LICENSE.txt");
        Assert.Equal(HttpStatusCode.OK, license.StatusCode);
        Assert.Contains("Apache License", await license.Content.ReadAsStringAsync());
    }
}
