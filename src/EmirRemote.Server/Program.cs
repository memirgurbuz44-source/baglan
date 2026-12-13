
var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT") ?? "10000";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSignalR(options =>
{
    // Screen frames are JPEG/Base64 prototype payloads. Production should move media to WebRTC.
    options.MaximumReceiveMessageSize = 1_000_000;
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(45);
});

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
        "signalr-connectivity-ping",
        "one-time-pairing-with-target-approval",
        "separate-control-consent",
        "android-media-projection-screen-frames",
        "windows-consented-screen-capture-prototype",
        "consent-gated-pointer-relay"
    },
    remoteControlEnabled = true,
    productionReady = false
}));

// SignalR
app.MapHub<SignalingHub>("/signal");

app.Run();
