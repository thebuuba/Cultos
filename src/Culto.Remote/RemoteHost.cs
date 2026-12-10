using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Concurrent;

namespace Culto.Remote;

public sealed class RemoteHost : IAsyncDisposable
{
    private WebApplication? app;
    private readonly SemaphoreSlim commands = new(1, 1);
    private readonly Dictionary<string, CommandResult> completed = new(StringComparer.Ordinal);
    private readonly Queue<string> completedOrder = new();
    private readonly ConcurrentDictionary<string, (string Name, DateTimeOffset LastSeen)> clients = new();
    private readonly ConcurrentDictionary<string, (long WindowSecond, int Count)> rateLimits = new();
    private bool started;
    private bool disposed;
    private const int BodyLimit = 16 * 1024;
    private const int MaxApiRequestsPerSecond = 60;
    private static readonly HashSet<string> Actions = new(StringComparer.Ordinal)
        { "prepare", "project", "next", "previous", "blackout", "background", "pause", "restart", "volume", "volume-step", "seek", "deck", "cue", "library", "scene", "return-media" };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public string Token { get; private set; } = "";
    public int Port { get; private set; }
    public IReadOnlyList<RemoteClientInfo> Clients => clients.Select(client => new RemoteClientInfo(
        client.Key, client.Value.Name, client.Value.LastSeen,
        DateTimeOffset.UtcNow - client.Value.LastSeen < TimeSpan.FromSeconds(15)))
        .OrderByDescending(client => client.LastSeen).ToArray();
    public int ConnectedClientCount => Clients.Count(client => client.IsConnected);

    public async Task StartAsync(int port, Func<RemoteSnapshot> snapshot,
        Func<RemoteCommand, Task<CommandResult>> command, bool loopbackOnly = false,
        Func<string, string, Task<IReadOnlyList<RemoteCue>>>? catalog = null, bool requireToken = false,
        Func<string, CancellationToken, Task<byte[]?>>? thumbnail = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (started) throw new InvalidOperationException("El mando ya está iniciado.");
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(command);
        if (port is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        started = true;
        if (requireToken) Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [], EnvironmentName = "Production", ApplicationName = typeof(RemoteHost).Assembly.FullName
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = BodyLimit;
            options.Limits.MaxConcurrentConnections = 32;
            options.Listen(loopbackOnly ? IPAddress.Loopback : IPAddress.Any, port);
        });
        app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            try
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    if (requireToken && !Authenticated(context.Request))
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        context.Response.Headers.WWWAuthenticate = "Bearer";
                        return;
                    }
                    if (!SameOrigin(context.Request))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(new CommandResult(false, "Origen no permitido."), Json);
                        return;
                    }
                    if (!AllowRateLimit(context.Connection.RemoteIpAddress))
                    {
                        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                        await context.Response.WriteAsJsonAsync(new CommandResult(false, "Demasiadas solicitudes. Espera un momento."), Json);
                        return;
                    }
                    RecordClient(context.Request);
                }
                await next(context);
            }
            catch (BadHttpRequestException error) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = error.StatusCode;
                await context.Response.WriteAsJsonAsync(new CommandResult(false, "Solicitud no válida o demasiado grande."), Json);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await context.Response.WriteAsJsonAsync(new CommandResult(false, "No se pudo completar la solicitud. Revisa la consola."), Json);
            }
        });
        using var stream = typeof(RemoteHost).Assembly.GetManifestResourceStream("Culto.Remote.wwwroot.index.html")
            ?? throw new InvalidOperationException("No se encontró la página del mando.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var page = await reader.ReadToEndAsync();
        app.MapGet("/", () => Results.Content(page, "text/html", Encoding.UTF8));
        foreach (var asset in new[] { "qr-scanner.js", "jsQR.js", "jsQR.LICENSE.txt" })
        {
            using var assetStream = typeof(RemoteHost).Assembly.GetManifestResourceStream($"Culto.Remote.wwwroot.{asset}")
                ?? throw new InvalidOperationException("No se encontró el lector QR del mando.");
            using var assetReader = new StreamReader(assetStream, Encoding.UTF8);
            var content = await assetReader.ReadToEndAsync();
            var contentType = asset.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "text/plain";
            app.MapGet($"/assets/{asset}", () => Results.Content(content, contentType, Encoding.UTF8));
        }
        foreach (var weight in new[] { "regular", "semibold" })
        {
            using var font = typeof(RemoteHost).Assembly.GetManifestResourceStream($"Culto.Remote.wwwroot.lexend-{weight}.ttf")
                ?? throw new InvalidOperationException("No se encontró la fuente del mando.");
            using var bytes = new MemoryStream(); font.CopyTo(bytes);
            var data = bytes.ToArray();
            app.MapGet($"/assets/lexend-{weight}.ttf", () => Results.File(data, "font/ttf"));
        }
        app.MapGet("/api/state", () => Results.Json(snapshot(), Json));
        app.MapGet("/api/thumbnail/{id}", async (string id, HttpContext context) =>
        {
            if (!Guid.TryParse(id, out var cueId) || cueId == Guid.Empty || thumbnail is null) return Results.NotFound();
            var image = await thumbnail(cueId.ToString(), context.RequestAborted);
            return image is { Length: > 0 } ? Results.File(image, "image/png") : Results.NotFound();
        });
        app.MapGet("/api/catalog", async (HttpContext context) =>
        {
            var source = context.Request.Query["source"].ToString();
            var query = context.Request.Query["q"].ToString().Trim();
            if (source is not ("bible" or "hymns" or "videos") || query.Length > 200)
                return Results.BadRequest(new CommandResult(false, "Búsqueda no válida."));
            var results = catalog is null ? Array.Empty<RemoteCue>() : await catalog(source, query);
            return Results.Json(results.Take(100), Json);
        });
        app.MapPost("/api/command", async (HttpContext context) =>
        {
            if (context.Request.ContentLength > BodyLimit)
                return Results.Json(new CommandResult(false, "Solicitud demasiado grande."), Json, statusCode: 413);
            if (!context.Request.HasJsonContentType())
                return Results.Json(new CommandResult(false, "Se requiere una solicitud JSON."), Json, statusCode: 400);
            RemoteCommand? input;
            try { input = await context.Request.ReadFromJsonAsync<RemoteCommand>(Json, context.RequestAborted); }
            catch (JsonException) { return InvalidCommand(); }
            if (!ValidCommand(input)) return InvalidCommand();

            await commands.WaitAsync(context.RequestAborted);
            try
            {
                if (completed.TryGetValue(input!.RequestId, out var previous)) return Results.Json(previous, Json);
                if (input.Action == "scene" && snapshot().Scenes?.Any(scene => scene.Id == input.ButtonId && scene.Available
                        && (input.PreserveOther != true || scene.Kind is "logo" or "logos-variados" or "blackout" or "image" or "video" or "audio" or "text" or "bible")) != true)
                    return InvalidCommand();
                if (input.Action == "cue" && snapshot().Order?.Any(cue =>
                        Guid.TryParse(cue.Id, out var cueId) && cueId == Guid.Parse(input.CueId!)) != true)
                    return InvalidCommand();
                if (input.Action == "deck" && !snapshot().Buttons.Any(button =>
                        button.Id == input.ButtonId && (button.Action == "cue"
                            ? Guid.TryParse(button.CueId, out var cueId) && cueId != Guid.Empty
                            : Actions.Contains(button.Action) && button.Action is not ("deck" or "cue" or "library" or "scene" or "prepare"))))
                    return InvalidCommand();
                CommandResult result;
                try { result = await command(input); }
                catch (Exception) { result = new CommandResult(false, "La acción no se completó. Revisa la consola."); }
                completed.Add(input.RequestId, result);
                completedOrder.Enqueue(input.RequestId);
                // Keep the most recent 1024 results for this single operator session.
                if (completedOrder.Count > 1024) completed.Remove(completedOrder.Dequeue());
                return Results.Json(result, Json);
            }
            finally { commands.Release(); }
        });
        try
        {
            await app.StartAsync();
            Port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()).Port;
        }
        catch
        {
            await app.DisposeAsync();
            app = null;
            throw;
        }
    }

    private void RecordClient(HttpRequest request)
    {
        var header = request.Headers["X-Culto-Client"];
        if (header.Count != 1 || !Guid.TryParseExact(header[0], "N", out var id) || id == Guid.Empty) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var client in clients.Where(client => now - client.Value.LastSeen > TimeSpan.FromHours(1)))
            clients.TryRemove(client.Key, out _);
        var key = id.ToString("N");
        if (clients.Count >= 64 && !clients.ContainsKey(key)) return;
        var agent = request.Headers.UserAgent.ToString();
        var name = agent.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ? "iPhone"
            : agent.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad"
            : agent.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Teléfono Android"
            : agent.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Computadora Windows"
            : agent.Contains("Macintosh", StringComparison.OrdinalIgnoreCase) ? "Mac"
            : "Navegador";
        clients[key] = (name, now);
    }

    private bool Authenticated(HttpRequest request)
    {
        var values = request.Headers.Authorization;
        if (values.Count != 1 || values[0] is not { } auth || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(auth[7..]), Encoding.UTF8.GetBytes(Token));
    }

    private bool AllowRateLimit(IPAddress? remoteIp)
    {
        var second = Environment.TickCount64 / 1000;
        var key = remoteIp?.ToString() ?? "local";
        if (rateLimits.Count > 128)
        {
            foreach (var entry in rateLimits)
                if (second - entry.Value.WindowSecond > 5) rateLimits.TryRemove(entry.Key, out _);
        }
        var updated = rateLimits.AddOrUpdate(
            key,
            _ => (second, 1),
            (_, existing) => existing.WindowSecond == second ? (second, existing.Count + 1) : (second, 1));
        return updated.Count <= MaxApiRequestsPerSecond;
    }

    private static bool IsLocalHostHeader(string host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        if (IPAddress.TryParse(host, out _)) return true;
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameOrigin(HttpRequest request)
    {
        if (!IsLocalHostHeader(request.Host.Host)) return false;
        if (request.Headers["Sec-Fetch-Site"].Any(value => string.Equals(value, "cross-site", StringComparison.OrdinalIgnoreCase))) return false;
        var origins = request.Headers.Origin;
        if (origins.Count == 0) return true;
        return origins.Count == 1 && Uri.TryCreate(origins[0], UriKind.Absolute, out var origin)
            && origin.UserInfo.Length == 0 && origin.AbsolutePath == "/" && origin.Query.Length == 0 && origin.Fragment.Length == 0
            && Uri.TryCreate($"{request.Scheme}://{request.Host}", UriKind.Absolute, out var current)
            && origin.Scheme == current.Scheme && origin.Host.Equals(current.Host, StringComparison.OrdinalIgnoreCase) && origin.Port == current.Port;
    }

    private static bool ValidCommand(RemoteCommand? input)
    {
        if (input is null || input.Action is null || !Actions.Contains(input.Action)
            || string.IsNullOrWhiteSpace(input.RequestId) || input.RequestId.Length > 128
            || input.RequestId.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or ':'))
            || (input.Action is not ("cue" or "library" or "prepare" or "project") && input.CueId is not null)
            || (input.PreserveOther is not null && input.Action is not ("scene" or "project" or "cue" or "library"))) return false;
        return input.Action switch
        {
            "cue" or "library" or "prepare" => input.ButtonId is null && input.Value is null
                && Guid.TryParse(input.CueId, out var cueId) && cueId != Guid.Empty,
            "project" => input.ButtonId is null && input.Value is null
                && (input.CueId is null || Guid.TryParse(input.CueId, out var preparedId) && preparedId != Guid.Empty),
            "volume" => input.ButtonId is null && input.Value is >= 0 and <= 100,
            "volume-step" => input.ButtonId is null && input.Value is { } step && double.IsFinite(step) && step is >= -100 and <= 100,
            "seek" => input.ButtonId is null && input.Value is >= 0 and <= 1,
            "deck" or "scene" => input.Value is null && !string.IsNullOrWhiteSpace(input.ButtonId) && input.ButtonId.Length <= 128,
            _ => input.ButtonId is null && input.Value is null
        };
    }

    private static IResult InvalidCommand() => Results.Json(new CommandResult(false, "Comando no válido."), Json, statusCode: 400);

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        clients.Clear();
        rateLimits.Clear();
        if (app is not null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await app.StopAsync(timeout.Token);
            await app.DisposeAsync();
            app = null;
        }
    }
}
