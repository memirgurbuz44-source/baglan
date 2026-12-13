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
    private static readonly ConcurrentDictionary<string, InputRateBucket> InputRates = new();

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


    // WebRTC signaling is relayed only between the two currently paired devices.
    // The media stream itself should be peer-to-peer, not sent through this server.
    public Task RelayRtcOffer(string sdp) => RelayRtcSignal("RtcOffer", sdp, 65536, controllerOnly: true);
    public Task RelayRtcAnswer(string sdp) => RelayRtcSignal("RtcAnswer", sdp, 65536, controllerOnly: false);

    public async Task RelayIceCandidate(string candidate, string? sdpMid, int? sdpMLineIndex)
    {
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length > 4096 ||
            (sdpMid?.Length ?? 0) > 128 || (sdpMLineIndex is < 0 or > 64))
            throw new HubException("ICE bilgisi geçersiz.");
        var other = GetPairedPeer(Context.ConnectionId);
        await Clients.Client(other).SendAsync("RtcIceCandidate", candidate, sdpMid, sdpMLineIndex);
    }

    private async Task RelayRtcSignal(string eventName, string sdp, int maxLength, bool controllerOnly)
    {
        if (string.IsNullOrWhiteSpace(sdp) || sdp.Length > maxLength)
            throw new HubException("WebRTC sinyali geçersiz veya çok büyük.");
        var other = GetPairedPeer(Context.ConnectionId);
        if (controllerOnly && !PairTargets.ContainsKey(Context.ConnectionId))
            throw new HubException("WebRTC bağlantısını yalnızca kodu giren cihaz başlatabilir.");
        if (!controllerOnly && PairTargets.GetValueOrDefault(other) != Context.ConnectionId)
            throw new HubException("WebRTC yanıtı yalnızca hedef cihazdan gelebilir.");
        await Clients.Client(other).SendAsync(eventName, sdp);
    }

    // Screen frames may only flow from the code-displaying target to the approved controller.
    // JPEG payloads are capped to protect the signaling server; production should use peer-to-peer WebRTC.
    public async Task RelayScreenFrame(string jpegBase64, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(jpegBase64) || jpegBase64.Length > 700_000 ||
            width is < 1 or > 3840 || height is < 1 or > 2160)
            throw new HubException("Ekran karesi geçersiz veya çok büyük.");

        var controller = PairTargets.FirstOrDefault(x => x.Value == Context.ConnectionId).Key;
        if (string.IsNullOrWhiteSpace(controller) ||
            !ActiveControls.TryGetValue(controller, out var activeTarget) ||
            activeTarget != Context.ConnectionId ||
            PairedDevices.GetValueOrDefault(controller) != Context.ConnectionId)
            throw new HubException("Ekran aktarımı için hedef cihazın kontrol izni gerekli.");

        CheckInputRate();
        await Clients.Client(controller).SendAsync("ScreenFrame", jpegBase64, width, height);
    }

    public async Task NotifyScreenShareStopped()
    {
        var controller = PairTargets.FirstOrDefault(x => x.Value == Context.ConnectionId).Key;
        if (string.IsNullOrWhiteSpace(controller) ||
            PairedDevices.GetValueOrDefault(controller) != Context.ConnectionId)
            throw new HubException("Bu cihaz aktif eşleştirmenin hedefi değil.");
        await Clients.Client(controller).SendAsync("ScreenShareStopped");
    }

    // Remote input is accepted only while the target has explicitly approved control.
    public async Task RelayPointer(double x, double y, string action, string? button = null)
    {
        var target = GetAuthorizedTarget();
        if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y) ||
            x < 0 || x > 1 || y < 0 || y > 1 ||
            action is not ("move" or "down" or "up" or "wheel") ||
            (button is not null && button is not ("left" or "right" or "middle")))
            throw new HubException("İşaretçi girdisi geçersiz.");
        CheckInputRate();
        await Clients.Client(target).SendAsync("RemotePointer", x, y, action, button);
    }

    public async Task RelayKey(string key, string action)
    {
        var target = GetAuthorizedTarget();
        var allowedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P","Q","R","S","T","U","V","W","X","Y","Z",
            "0","1","2","3","4","5","6","7","8","9","ENTER","ESCAPE","BACKSPACE","TAB","SPACE",
            "ARROWUP","ARROWDOWN","ARROWLEFT","ARROWRIGHT","SHIFT","CTRL","ALT"
        };
        if (!allowedKeys.Contains(key) || action is not ("down" or "up"))
            throw new HubException("Klavye girdisi izin verilen tuşlar arasında değil.");
        CheckInputRate();
        await Clients.Client(target).SendAsync("RemoteKey", key.ToUpperInvariant(), action);
    }

    private string GetPairedPeer(string connectionId)
    {
        if (!PairedDevices.TryGetValue(connectionId, out var peer) ||
            !PairedDevices.TryGetValue(peer, out var reciprocal) || reciprocal != connectionId)
            throw new HubException("Aktif cihaz eşleştirmesi bulunamadı.");
        return peer;
    }

    private string GetAuthorizedTarget()
    {
        if (!PairTargets.TryGetValue(Context.ConnectionId, out var target) ||
            !ActiveControls.TryGetValue(Context.ConnectionId, out var activeTarget) ||
            activeTarget != target || PairedDevices.GetValueOrDefault(Context.ConnectionId) != target)
            throw new HubException("Hedef cihaz uzaktan kontrol iznini vermedi.");
        return target;
    }

    private void CheckInputRate()
    {
        var now = DateTimeOffset.UtcNow;
        var bucket = InputRates.GetOrAdd(Context.ConnectionId, _ => new InputRateBucket(now));
        lock (bucket)
        {
            if ((now - bucket.WindowStart).TotalSeconds >= 1)
            {
                bucket.WindowStart = now;
                bucket.Count = 0;
            }
            if (++bucket.Count > 120)
                throw new HubException("Girdi hızı sınırı aşıldı.");
        }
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
            ActiveControls.TryRemove(Context.ConnectionId, out _);
            ActiveControls.TryRemove(other, out _);
            InputRates.TryRemove(Context.ConnectionId, out _);
            InputRates.TryRemove(other, out _);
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

    private sealed class InputRateBucket(DateTimeOffset now) { public DateTimeOffset WindowStart = now; public int Count; }
    private sealed record PairingCode(string OwnerConnectionId, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequest(string RequestId, string TargetConnectionId,
        string RequesterConnectionId, DateTimeOffset ExpiresAtUtc);
    private sealed record ControlRequest(string ControllerId, string TargetId, DateTimeOffset ExpiresAtUtc);
}

public sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
public sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
public sealed record PairingRequestResult(string RequestId, string Status);
