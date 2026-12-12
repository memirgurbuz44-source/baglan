var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Ok(new
{
    service = "Emir Remote Signaling",
    status = "online",
    note = "Starter only; authentication and pairing are not configured."
}));

app.MapHub<SignalingHub>("/signal");

app.Run();
