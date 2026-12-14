using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.Graphics;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private HubConnection? _hub;

    public MainPage()
    {
        InitializeComponent();
        _connect.Clicked += ConnectClicked;
        _disconnect.Clicked += DisconnectClicked;
        _createCode.Clicked += CreateCodeClicked;
        _pair.Clicked += PairClicked;
    }

    private async void ConnectClicked(object? sender, EventArgs e)
    {
        if (_hub?.State == HubConnectionState.Connected) return;
        var address = _serverEntry.Text?.Trim().TrimEnd('/');
        if (!Uri.TryCreate(address, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
        {
            SetStatus("Sunucu adresi hatalı", "Geçerli bir http:// veya https:// adresi gir.", false);
            return;
        }

        SetBusy(true);
        SetStatus("Bağlanılıyor…", "Sunucu kontrol ediliyor.", false);
        try
        {
            await DisposeHubAsync();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            using var response = await http.GetAsync(new Uri(baseUri, "/health"));
            response.EnsureSuccessStatusCode();

            _hub = new HubConnectionBuilder()
                .WithUrl(new Uri(baseUri, "/signal"))
                .WithAutomaticReconnect()
                .Build();

            _hub.On<string, string>("PairingRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approve = await DisplayAlert("Eşleştirme isteği", message + "\nBu cihaza bağlantıya izin verilsin mi?", "Onayla", "Reddet");
                    try
                    {
                        await _hub!.InvokeAsync<bool>("RespondToPairing", requestId, approve);
                        _pairStatus.Text = approve ? "Eşleştirme onaylandı." : "İstek reddedildi.";
                    }
                    catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
                });
            });
            _hub.On<bool>("PairingApproved", controller =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                    _pairStatus.Text = controller ? "Eşleştirme tamamlandı. Bu cihaz kontrol cihazı." : "Eşleştirme tamamlandı. Diğer cihaz bağlandı.");
            });
            _hub.On("PairingRejected", () =>
                MainThread.BeginInvokeOnMainThread(() => _pairStatus.Text = "Eşleştirme isteği reddedildi veya süresi doldu."));
            _hub.On("PairingEnded", () =>
                MainThread.BeginInvokeOnMainThread(() => _pairStatus.Text = "Eşleştirme sona erdi."));

            await _hub.StartAsync();
            await _hub.InvokeAsync<ServerPing>("Ping");
            SetStatus("SUNUCUYA BAĞLANDI", "Kod oluşturabilir veya diğer cihazın kodunu girebilirsin.", true);
            _connect.IsEnabled = false;
            _disconnect.IsEnabled = true;
            _createCode.IsEnabled = true;
            _pair.IsEnabled = true;
        }
        catch (Exception ex)
        {
            await DisposeHubAsync();
            SetStatus("BAĞLANTI BAŞARISIZ", ex.GetBaseException().Message, false);
        }
        finally { SetBusy(false); }
    }

    private async void CreateCodeClicked(object? sender, EventArgs e)
    {
        if (_hub?.State != HubConnectionState.Connected) return;
        try
        {
            var result = await _hub.InvokeAsync<PairingCodeResult>("CreatePairingCode");
            _generatedCode.Text = result.Code;
            _codeExpiry.Text = "Kod 3 dakika geçerlidir. Yalnızca güvendiğin cihazla paylaş.";
            _pairStatus.Text = "Kod oluşturuldu. Diğer cihazda girilmesini bekliyor.";
        }
        catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
    }

    private async void PairClicked(object? sender, EventArgs e)
    {
        if (_hub?.State != HubConnectionState.Connected) return;
        var code = _pairCodeEntry.Text?.Trim() ?? "";
        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            _pairStatus.Text = "Kod 6 rakam olmalıdır.";
            return;
        }
        _pair.IsEnabled = false;
        try
        {
            var result = await _hub.InvokeAsync<PairingRequestResult>("RequestPairing", code);
            _pairStatus.Text = result.Status;
        }
        catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
        finally { _pair.IsEnabled = true; }
    }

    private async void DisconnectClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        await DisposeHubAsync();
        _generatedCode.Text = "------";
        _pairStatus.Text = "Bağlantı kesildi.";
        SetStatus("BAĞLANTI KESİLDİ", "Sunucu bağlantısı kapatıldı.", false);
        _connect.IsEnabled = true;
        _disconnect.IsEnabled = false;
        _createCode.IsEnabled = false;
        _pair.IsEnabled = false;
        SetBusy(false);
    }

    private void SetBusy(bool busy)
    {
        _spinner.IsVisible = busy;
        _spinner.IsRunning = busy;
        if (busy)
        {
            _connect.IsEnabled = false;
            _createCode.IsEnabled = false;
            _pair.IsEnabled = false;
            _serverEntry.IsEnabled = false;
        }
        else
        {
            _serverEntry.IsEnabled = _hub?.State != HubConnectionState.Connected;
            _connect.IsEnabled = _hub?.State != HubConnectionState.Connected;
            _disconnect.IsEnabled = _hub?.State == HubConnectionState.Connected;
            _createCode.IsEnabled = _hub?.State == HubConnectionState.Connected;
            _pair.IsEnabled = _hub?.State == HubConnectionState.Connected;
        }
    }

    private void SetStatus(string title, string detail, bool connected)
    {
        _status.Text = title;
        _status.TextColor = connected ? Color.FromArgb("#45D6A3") : Color.FromArgb("#F5C76B");
        _detail.Text = detail;
    }

    private async Task DisposeHubAsync()
    {
        var old = _hub;
        _hub = null;
        if (old is null) return;
        try { await old.StopAsync(); } catch { }
        try { await old.DisposeAsync(); } catch { }
    }

    protected override async void OnDisappearing()
    {
        await DisposeHubAsync();
        base.OnDisappearing();
    }

    private sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
    private sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequestResult(string RequestId, string Status);
}