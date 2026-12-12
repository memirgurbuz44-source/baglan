
var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT") ?? "10000";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSignalR();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapGet("/", () => Results.Ok(new
{
    service = "Emir Remote Signaling",
    status = "online",
    hub = "/signal",
    capabilities = new[]
    {
        "health-check",
        "signalr-connectivity-ping"
    },
    remoteControlEnabled = false
}));

app.MapHub<SignalingHub>("/signal");

app.Run();
