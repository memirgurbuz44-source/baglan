using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;

public sealed class SignalingHub : Hub
{
    private static readonly ConcurrentDictionary<string, PairingCode> Codes = new();
    private static readonly ConcurrentDictionary<string, PairingRequest> Requests = new();
    private static readonly ConcurrentDictionary<string, string> PairedDevices = new();
    // Key is the device that entered the code; value is the device that displayed it.
    private static readonly ConcurrentDictionary<string, string> PairTargets = new();
    private static readonly ConcurrentDictionary<string, ControlRequest> ControlRequests = new();
    private static readonly ConcurrentDictionary<string, string> ActiveControls = new();

    public Task<ServerPing> Ping() => Task.FromResult(new ServerPing(
        "Emir Remote Signaling", DateTimeOffset.UtcNow));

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

    public async Task<PairingRequestResult> RequestPairing(string code)
    {
        RemoveExpiredEntries();
        if (string.IsNullOrWhiteSpace(code) || code.Length != 6 || !code.All(char.IsDigit))
            throw new HubException("Kod 6 rakamdan oluşmalıdır.");
        if (PairedDevices.ContainsKey(Context.ConnectionId))
            throw new HubException("Bu cihaz zaten eşleştirilmiş.");
        if (!Codes.TryRemove(code, out var pairingCode) || pairingCode.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new HubException("Kod geçersiz veya süresi dolmuş.");
        if (pairingCode.OwnerConnectionId == Context.ConnectionId)
            throw new HubException("Kendi cihazını eşleştiremezsin.");

        var requestId = Guid.NewGuid().ToString("N");
        var request = new PairingRequest(requestId, pairingCode.OwnerConnectionId,
            Context.ConnectionId, DateTimeOffset.UtcNow.AddMinutes(1));
        if (!Requests.TryAdd(requestId, request))
            throw new HubException("Eşleştirme isteği oluşturulamadı.");

        await Clients.Client(pairingCode.OwnerConnectionId).SendAsync(
            "PairingRequested", requestId, "Yeni bir cihaz bağlantı istiyor.");
        return new PairingRequestResult(requestId, "Hedef cihazın onayı bekleniyor.");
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
            PairTargets[request.RequesterConnectionId] = request.TargetConnectionId;
            await Clients.Client(request.TargetConnectionId).SendAsync("PairingApproved", false);
            await Clients.Client(request.RequesterConnectionId).SendAsync("PairingApproved", true);
        }
        else
        {
            await Clients.Client(request.RequesterConnectionId).SendAsync("PairingRejected");
        }
        return true;
    }

    // Only the device that entered the code (controller) can ask for control.
    public async Task<string> RequestControl()
    {
        if (!PairTargets.TryGetValue(Context.ConnectionId, out var targetId) ||
            PairedDevices.GetValueOrDefault(Context.ConnectionId) != targetId)
            throw new HubException("Önce bir cihazla eşleşmelisin.");
        if (ActiveControls.ContainsKey(Context.ConnectionId))
            return "Uzaktan kontrol zaten etkin.";

        foreach (var old in ControlRequests.Where(x => x.Value.ControllerId == Context.ConnectionId).ToArray())
            ControlRequests.TryRemove(old.Key, out _);

        var id = Guid.NewGuid().ToString("N");
        ControlRequests[id] = new ControlRequest(Context.ConnectionId, targetId, DateTimeOffset.UtcNow.AddMinutes(1));
        await Clients.Client(targetId).SendAsync("ControlRequested", id,
            "Eşleşen cihaz uzaktan kontrol izni istiyor.");
        return "Kontrol isteği hedef cihaza gönderildi.";
    }

    // Only the target device can approve or reject control.
    public async Task<bool> RespondToControl(string requestId, bool approved)
    {
        if (!ControlRequests.TryGetValue(requestId, out var request) ||
            request.TargetId != Context.ConnectionId ||
            request.ExpiresAtUtc <= DateTimeOffset.UtcNow ||
            PairTargets.GetValueOrDefault(request.ControllerId) != Context.ConnectionId)
            throw new HubException("Kontrol isteği geçersiz veya süresi dolmuş.");
        if (!ControlRequests.TryRemove(requestId, out _))
            throw new HubException("Kontrol isteği zaten yanıtlanmış.");

        if (approved)
        {
            ActiveControls[request.ControllerId] = request.TargetId;
            await Clients.Client(request.ControllerId).SendAsync("ControlPermissionChanged", true);
            await Clients.Client(request.TargetId).SendAsync("ControlPermissionChanged", true);
        }
        else
        {
            await Clients.Client(request.ControllerId).SendAsync("ControlPermissionChanged", false);
        }
        return true;
    }

    public async Task DisableControl()
    {
        var controllerId = Context.ConnectionId;
        if (!PairTargets.ContainsKey(controllerId))
            controllerId = PairTargets.FirstOrDefault(x => x.Value == Context.ConnectionId).Key ?? Context.ConnectionId;

        if (ActiveControls.TryRemove(controllerId, out var targetId))
        {
            await Clients.Client(controllerId).SendAsync("ControlPermissionChanged", false);
            await Clients.Client(targetId).SendAsync("ControlPermissionChanged", false);
        }
        foreach (var pending in ControlRequests.Where(x =>
            x.Value.ControllerId == Context.ConnectionId || x.Value.TargetId == Context.ConnectionId).ToArray())
            ControlRequests.TryRemove(pending.Key, out _);
    }

    public async Task EndPairing()
    {
        await DisableControl();
        if (!PairedDevices.TryRemove(Context.ConnectionId, out var otherConnectionId))
            return;
        PairedDevices.TryRemove(otherConnectionId, out _);
        PairTargets.TryRemove(Context.ConnectionId, out _);
        PairTargets.TryRemove(otherConnectionId, out _);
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
                    ? request.RequesterConnectionId : request.TargetConnectionId;
                await Clients.Client(remaining).SendAsync("PairingRejected");
            }
        }

        await DisableControl();
        if (PairedDevices.TryRemove(Context.ConnectionId, out var other))
        {
            PairedDevices.TryRemove(other, out _);
            PairTargets.TryRemove(Context.ConnectionId, out _);
            PairTargets.TryRemove(other, out _);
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
            Requests.TryRemove(item.Key, out _);
        foreach (var item in ControlRequests.Where(x => x.Value.ExpiresAtUtc <= now).ToArray())
            ControlRequests.TryRemove(item.Key, out _);
    }

    private sealed record PairingCode(string OwnerConnectionId, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequest(string RequestId, string TargetConnectionId,
        string RequesterConnectionId, DateTimeOffset ExpiresAtUtc);
    private sealed record ControlRequest(string ControllerId, string TargetId, DateTimeOffset ExpiresAtUtc);
}

public sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
public sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
public sealed record PairingRequestResult(string RequestId, string Status);
