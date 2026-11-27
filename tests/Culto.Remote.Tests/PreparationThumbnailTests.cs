using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Culto.Remote;
using Xunit;

namespace Culto.Remote.Tests;

public sealed class PreparationThumbnailTests
{
    private static RemoteSnapshot State() => new("Culto", "Lectura", "Bienvenida", false, false, 70, 0, 0, []);

    [Fact]
    public async Task PrepareAndGuardedProjectValidateTheirFieldsAndDeduplicate()
    {
        var id = Guid.NewGuid().ToString();
        var received = new List<RemoteCommand>();
        await using var host = new RemoteHost();
        await host.StartAsync(0, () => State() with { Buttons = [new("prepare-deck", "Preparar", "#ffffff", "prepare", id)] },
            input => { received.Add(input); return Task.FromResult(new CommandResult(true, "OK")); }, true);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}") };
        foreach (var command in new[] { new RemoteCommand("prepare", "prepare", CueId: id),
            new RemoteCommand("project", "guarded", CueId: id, PreserveOther: true), new RemoteCommand("project", "legacy") })
        {
            Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/command", command)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/command", command)).StatusCode);
        }
        Assert.Equal(3, received.Count);
        Assert.Equal(id, received[0].CueId);
        foreach (var command in new[]
        {
            new RemoteCommand("prepare", "bad"), new RemoteCommand("prepare", "bad", CueId: "C:/private/video.mp4"),
            new RemoteCommand("prepare", "bad", CueId: Guid.Empty.ToString()),
            new RemoteCommand("prepare", "bad", CueId: id, PreserveOther: false),
            new RemoteCommand("prepare", "bad", "button", CueId: id), new RemoteCommand("prepare", "bad", Value: 1, CueId: id),
            new RemoteCommand("project", "bad", CueId: "invalid"), new RemoteCommand("project", "bad", CueId: Guid.Empty.ToString()),
            new RemoteCommand("deck", "bad", "prepare-deck")
        }) Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/command", command)).StatusCode);
        Assert.Equal(3, received.Count);
    }

    [Fact]
    public async Task ThumbnailUsesApiAuthenticationAndReturnsOnlyPngOrNotFound()
    {
        var id = Guid.NewGuid().ToString();
        var calls = 0;
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScLbtAAAAABJRU5ErkJggg==");
        await using var host = new RemoteHost();
        await host.StartAsync(0, State, _ => Task.FromResult(new CommandResult(true, "OK")), true, requireToken: true,
            thumbnail: (requested, cancellation) =>
            {
                calls++; Assert.True(cancellation.CanBeCanceled);
                return Task.FromResult<byte[]?>(requested == id ? png : null);
            });
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}") };
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync($"/api/thumbnail/{id}")).StatusCode);
        Assert.Equal(0, calls);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.Token);
        http.DefaultRequestHeaders.Add("Origin", "https://other.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync($"/api/thumbnail/{id}")).StatusCode);
        Assert.Equal(0, calls);
        http.DefaultRequestHeaders.Remove("Origin");
        using var response = await http.GetAsync($"/api/thumbnail/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await response.Content.ReadAsByteArrayAsync());
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/thumbnail/not-a-guid")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/thumbnail/{Guid.Empty}")).StatusCode);
        Assert.Equal(1, calls);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/thumbnail/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ThumbnailWithoutProviderReturnsNotFound()
    {
        await using var host = new RemoteHost();
        await host.StartAsync(0, State, _ => Task.FromResult(new CommandResult(true, "OK")), true);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}") };
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/thumbnail/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task AbortedThumbnailRequestCancelsTheProvider()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = new RemoteHost();
        await host.StartAsync(0, State, _ => Task.FromResult(new CommandResult(true, "OK")), true,
            thumbnail: async (_, cancellation) =>
            {
                entered.TrySetResult();
                try { await Task.Delay(Timeout.Infinite, cancellation); }
                finally { aborted.TrySetResult(); }
                return null;
            });
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}") };
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var request = http.GetAsync($"/api/thumbnail/{Guid.NewGuid()}", cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await aborted.Task.WaitAsync(TimeSpan.FromSeconds(3));
    }
}
