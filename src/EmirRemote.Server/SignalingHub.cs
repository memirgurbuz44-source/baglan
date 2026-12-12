using Microsoft.AspNetCore.SignalR;

public sealed class SignalingHub : Hub
{
    // Deliberately no unauthenticated relay methods are exposed.
    // Next milestone: authenticated device identity, expiring one-time pairing,
    // authorized sessions, message limits, rate limits, and session lifecycle.
}
