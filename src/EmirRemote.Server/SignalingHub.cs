using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;

public sealed class SignalingHub : Hub
{
    private static readonly ConcurrentDictionary<string, PairingCode> Codes = new();
    private static readonly ConcurrentDictionary<string, PairingRequest> Requests = new();
    private static readonly ConcurrentDictionary<string, string> PairedDevices = new();

    public Task<ServerPing> Ping()
    {
        return Task.FromResult(new ServerPing(
            Service: "Emir Remote Signaling",
            ServerTimeUtc: DateTimeOffset.UtcNow));
    }

    // The device displaying this code must remain present to approve every request.
    public Task<PairingCodeResult> CreatePairingCode()
    {
        RemoveExpiredEntries();

        if (PairedDevices.ContainsKey(Context.ConnectionId))
            throw new HubException("Bu cihaz zaten eşleştirilmiş.");

        foreach (var oldCode in Codes.Where(x => x.Value.OwnerConnectionId == Context.ConnectionId).ToArray())
            Codes.TryRemove(oldCode.Key, out _);

        string code;
        do
        {
            code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        } while (!Codes.TryAdd(code, new PairingCode(Context.ConnectionId, DateTimeOffset.UtcNow.AddMinutes(3))));

        return Task.FromResult(new PairingCodeResult(code, DateTimeOffset.UtcNow.AddMinutes(3)));
    }

    // A code is single-use. It never grants access without approval on the target device.
    public async Task<PairingRequestResult> RequestPairing(string code)
    {
        RemoveExpiredEntries();

        if (string.IsNullOrWhiteSpace(code) || code.Length != 6 || !code.All(char.IsDigit))
            throw new HubException("Kod 6 rakamdan oluşmalıdır.");

        if (PairedDevices.ContainsKey(Context.ConnectionId))
            throw new HubException("Bu cihaz zaten eşleştirilmiş.");

        if (!Codes.TryRemove(code, out var pairingCode) ||
            pairingCode.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new HubException("Kod geçersiz veya süresi dolmuş.");

        if (pairingCode.OwnerConnectionId == Context.ConnectionId)
            throw new HubException("Kendi cihazını eşleştiremezsin.");

        var requestId = Guid.NewGuid().ToString("N");
        var request = new PairingRequest(
            requestId, pairingCode.OwnerConnectionId, Context.ConnectionId,
            DateTimeOffset.UtcNow.AddMinutes(1));

        if (!Requests.TryAdd(requestId, request))
            throw new HubException("Eşleştirme isteği oluşturulamadı.");

        await Clients.Client(pairingCode.OwnerConnectionId).SendAsync(
            "PairingRequested", requestId, "Yeni bir cihaz bağlantı istiyor.");

        return new PairingRequestResult(requestId, "Onay bekleniyor.");
    }

    public async Task<bool> RespondToPairing(string requestId, bool approved)
    {
        if (!Requests.TryGetValue(requestId, out var request) ||
            request.TargetConnectionId != Context.ConnectionId ||
            request.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new HubException("İstek bulunamadı veya süresi doldu.");

        if (!Requests.TryRemove(requestId, out _))
            throw new HubException("İstek zaten yanıtlanmış.");

        if (approved)
        {
            if (PairedDevices.ContainsKey(request.TargetConnectionId) ||
                PairedDevices.ContainsKey(request.RequesterConnectionId))
            {
                await Clients.Client(request.RequesterConnectionId).SendAsync("PairingRejected");
                throw new HubException("Cihazlardan biri zaten eşleştirilmiş.");
            }

            PairedDevices[request.TargetConnectionId] = request.RequesterConnectionId;
            PairedDevices[request.RequesterConnectionId] = request.TargetConnectionId;
            await Clients.Client(request.TargetConnectionId).SendAsync("PairingApproved");
            await Clients.Client(request.RequesterConnectionId).SendAsync("PairingApproved");
        }
        else
        {
            await Clients.Client(request.RequesterConnectionId).SendAsync("PairingRejected");
        }

        return true;
    }

    public async Task EndPairing()
    {
        if (!PairedDevices.TryRemove(Context.ConnectionId, out var otherConnectionId))
            return;

        PairedDevices.TryRemove(otherConnectionId, out _);
        await Clients.Client(otherConnectionId).SendAsync("PairingEnded");
        await Clients.Caller.SendAsync("PairingEnded");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        Codes.Where(x => x.Value.OwnerConnectionId == Context.ConnectionId)
             .ToList().ForEach(x => Codes.TryRemove(x.Key, out _));

        foreach (var pending in Requests.Where(x =>
                     x.Value.TargetConnectionId == Context.ConnectionId ||
                     x.Value.RequesterConnectionId == Context.ConnectionId).ToArray())
        {
            if (Requests.TryRemove(pending.Key, out var request))
            {
                var remaining = request.TargetConnectionId == Context.ConnectionId
                    ? request.RequesterConnectionId
                    : request.TargetConnectionId;
                await Clients.Client(remaining).SendAsync("PairingRejected");
            }
        }

        if (PairedDevices.TryRemove(Context.ConnectionId, out var other))
        {
            PairedDevices.TryRemove(other, out _);
            await Clients.Client(other).SendAsync("PairingEnded");
        }

        await base.OnDisconnectedAsync(exception);
    }

    private static void RemoveExpiredEntries()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var item in Codes.Where(x => x.Value.ExpiresAtUtc <= now).ToArray())
            Codes.TryRemove(item.Key, out _);
        foreach (var item in Requests.Where(x => x.Value.ExpiresAtUtc <= now).ToArray())
        {
            if (Requests.TryRemove(item.Key, out var request))
                _ = Task.CompletedTask;
        }
    }

    private sealed record PairingCode(string OwnerConnectionId, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequest(
        string RequestId, string TargetConnectionId, string RequesterConnectionId,
        DateTimeOffset ExpiresAtUtc);
}

public sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
public sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
public sealed record PairingRequestResult(string RequestId, string Status);
