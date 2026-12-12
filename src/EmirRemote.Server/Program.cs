
var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT") ?? "10000";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSignalR();

var app = builder.Build();

// İstek kayıtları
app.Use(async (context, next) =>
{
    Console.WriteLine($"Gelen istek: {context.Request.Method} {context.Request.Path}");

    await next();

    Console.WriteLine($"Yanıt: {context.Response.StatusCode} {context.Request.Path}");
});

// Sağlık kontrolü
app.MapGet("/health", () => Results.Ok("Healthy"));

// Ana sayfa
app.MapGet("/", () => Results.Ok(new
{
    service = "Emir Remote Signaling",
    status = "online",
    hub = "/signal",
    health = "/health",
    capabilities = new[]
    {
        "health-check",
        "signalr-connectivity-ping"
    },
    remoteControlEnabled = false
}));

// SignalR
app.MapHub<SignalingHub>("/signal");

app.Run();
