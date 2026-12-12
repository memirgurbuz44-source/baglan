using Microsoft.AspNetCore.SignalR;

public sealed class SignalingHub : Hub
{
    // Basic connectivity check only. Device pairing and remote-control
    // operations stay disabled until authentication and consent are implemented.
    public Task<ServerPing> Ping()
    {
        return Task.FromResult(new ServerPing(
            Service: "Emir Remote Signaling",
            ServerTimeUtc: DateTimeOffset.UtcNow));
    }
}

public sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
