
var builder = WebApplication.CreateBuilder(args);

// Render port ayarı
var port = Environment.GetEnvironmentVariable("PORT") ?? "10000";

builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

// Servisler
builder.Services.AddSignalR();

var app = builder.Build();

// İstekleri logla
app.Use(async (context, next) =>
{
    Console.WriteLine(
        $"Gelen istek: {context.Request.Method} {context.Request.Path}"
    );

    await next();

    Console.WriteLine(
        $"Yanıt: {context.Response.StatusCode} {context.Request.Path}"
    );
});

// Sağlık kontrolü
app.MapGet("/health", () =>
{
    return Results.Ok("Healthy");
});

// Ana sayfa
app.MapGet("/", () =>
{
    return Results.Ok(new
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
    });
});

// SignalR bağlantısı
app.MapHub<SignalingHub>("/signal");

// Sunucuyu başlat
app.Run();
