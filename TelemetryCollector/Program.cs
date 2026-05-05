using Microsoft.Extensions.Options;
using TelemetryCollector;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<PresenceCollectorOptions>(builder.Configuration.GetSection("PresenceCollector"));
builder.Services.AddSingleton<PresenceStore>();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new
{
    ok = true,
    utc = DateTime.UtcNow,
}));

app.MapPost("/api/presence/heartbeat", (
    PresenceHeartbeatRequest request,
    HttpContext httpContext,
    PresenceStore store,
    IOptions<PresenceCollectorOptions> options) =>
{
    if (!IsAuthorizedForWrites(httpContext.Request, options.Value))
    {
        return Results.Unauthorized();
    }

    var validationError = ValidateHeartbeat(request);
    if (validationError is not null)
    {
        return Results.BadRequest(new { error = validationError });
    }

    store.Upsert(request);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/presence/offline", (
    PresenceOfflineRequest request,
    HttpContext httpContext,
    PresenceStore store,
    IOptions<PresenceCollectorOptions> options) =>
{
    if (!IsAuthorizedForWrites(httpContext.Request, options.Value))
    {
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(request.ClientId))
    {
        return Results.BadRequest(new { error = "clientId is required." });
    }

    store.MarkOffline(request);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/sightings", (
    SightingRequest request,
    HttpContext httpContext,
    PresenceStore store,
    IOptions<PresenceCollectorOptions> options) =>
{
    if (!IsAuthorizedForWrites(httpContext.Request, options.Value))
    {
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(request.FateName) || request.TerritoryTypeRowId == 0)
    {
        return Results.BadRequest(new { error = "fateName and territoryTypeRowId are required." });
    }

    store.UpsertSighting(request);
    return Results.Ok(new { ok = true });
});

app.MapGet("/api/presence/dashboard", (PresenceStore store) => Results.Ok(store.GetDashboardResponse()));
app.MapGet("/api/presence/clients", (PresenceStore store) => Results.Ok(store.GetDashboardResponse().Clients));
app.MapGet("/api/presence/summary", (PresenceStore store) =>
{
    var response = store.GetDashboardResponse();
    return Results.Ok(new
    {
        response.GeneratedUtc,
        response.ActiveCount,
        response.ActiveZoneCount,
        response.ActiveWorldCount,
        response.KnownClientCount,
        response.ActiveThresholdSeconds,
    });
});
app.MapFallbackToFile("index.html");

app.Run();

static bool IsAuthorizedForWrites(HttpRequest request, PresenceCollectorOptions options)
{
    if (string.IsNullOrWhiteSpace(options.SharedSecret))
    {
        return true;
    }

    var presented = request.Headers["X-iFate-Shared-Secret"].ToString();
    return string.Equals(presented, options.SharedSecret, StringComparison.Ordinal);
}

static string? ValidateHeartbeat(PresenceHeartbeatRequest request)
{
    if (string.IsNullOrWhiteSpace(request.ClientId))
    {
        return "clientId is required.";
    }

    if (request.ClientId.Length > 128)
    {
        return "clientId is too long.";
    }

    if (request.ZoneName.Length > 200 || request.WorldName.Length > 200 || request.StatusLabel.Length > 200)
    {
        return "One or more text fields exceed the allowed size.";
    }

    return null;
}