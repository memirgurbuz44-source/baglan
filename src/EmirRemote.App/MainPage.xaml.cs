using Microsoft.AspNetCore.SignalR.Client;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private HubConnection? _connection;
    private bool _isPaired;

    public MainPage()
    {
        InitializeComponent();
#if ANDROID
        PlatformLabel.Text = "Android cihaz";
#elif WINDOWS
        PlatformLabel.Text = "Windows bilgisayar";
#else
        PlatformLabel.Text = DeviceInfo.Platform.ToString();
#endif
    }

    private async void OnConnectClicked(object sender, EventArgs e)
    {
        var baseUrl = ServerUrlEntry.Text?.Trim().TrimEnd('/') ?? string.Empty;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            ConnectionStatusLabel.Text = "Geçerli bir http:// veya https:// adresi gir.";
            return;
        }

        ConnectButton.IsEnabled = false;
        ConnectionStatusLabel.Text = "Sunucuya bağlanılıyor...";
        try
        {
            await DisposeConnectionAsync();
            _connection = new HubConnectionBuilder()
                .WithUrl(new Uri(uri, "/signal"))
                .WithAutomaticReconnect()
                .Build();

            _connection.On<string, string>("PairingRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approved = await DisplayAlert("Eşleştirme isteği",
                        message + "\n\nBu cihaza eşleştirme izni veriyor musun?",
                        "Onayla", "Reddet");
                    if (_connection?.State == HubConnectionState.Connected)
                    {
                        try
                        {
                            await _connection.InvokeAsync<bool>("RespondToPairing", requestId, approved);
                        }
                        catch (Exception ex)
                        {
                            PairingStatusLabel.Text = "İstek yanıtlanamadı: " + ex.GetBaseException().Message;
                        }
                    }
                });
            });

            _connection.On("PairingApproved", () => MainThread.BeginInvokeOnMainThread(() =>
            {
                _isPaired = true;
                PairingStatusLabel.Text = "Eşleştirme onaylandı. (Uzaktan kontrol henüz etkin değil.)";
                EndPairingButton.IsEnabled = true;
            }));

            _connection.On("PairingRejected", () => MainThread.BeginInvokeOnMainThread(() =>
                PairingStatusLabel.Text = "Eşleştirme isteği reddedildi veya zaman aşımına uğradı."));

            _connection.On("PairingEnded", () => MainThread.BeginInvokeOnMainThread(() =>
            {
                _isPaired = false;
                PairingStatusLabel.Text = "Eşleştirme sona erdi.";
                EndPairingButton.IsEnabled = false;
            }));

            _connection.Reconnecting += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı yenileniyor...";
                    SetPairingControls(false);
                });
                return Task.CompletedTask;
            };

            _connection.Reconnected += connectionId =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                    ConnectionStatusLabel.Text = "Sunucuya yeniden bağlandı. Güvenlik için yeni eşleştirme gerekir.");
                _isPaired = false;
                return Task.CompletedTask;
            };

            _connection.Closed += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı kapandı.";
                    ConnectButton.IsEnabled = true;
                    DisconnectButton.IsEnabled = false;
                    SetPairingControls(false);
                });
                _isPaired = false;
                return Task.CompletedTask;
            };

            await _connection.StartAsync();
            var ping = await _connection.InvokeAsync<ServerPing>("Ping");
            ConnectionStatusLabel.Text =
                $"Bağlandı • {ping.Service} • {ping.ServerTimeUtc.ToLocalTime():HH:mm:ss}";
            DisconnectButton.IsEnabled = true;
            SetPairingControls(true);
        }
        catch (Exception ex)
        {
            ConnectionStatusLabel.Text = $"Bağlantı başarısız: {ex.GetBaseException().Message}";
            await DisposeConnectionAsync();
            DisconnectButton.IsEnabled = false;
            SetPairingControls(false);
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private void SetPairingControls(bool enabled)
    {
        CreateCodeButton.IsEnabled = enabled && !_isPaired;
        RequestPairButton.IsEnabled = enabled && !_isPaired;
        PairCodeEntry.IsEnabled = enabled && !_isPaired;
        EndPairingButton.IsEnabled = enabled && _isPaired;
    }

    private async void OnCreateCodeClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            var result = await _connection.InvokeAsync<PairingCodeResult>("CreatePairingCode");
            PairCodeLabel.Text = result.Code;
            PairingStatusLabel.Text = "Kod 3 dakika geçerli. İsteği bu cihazdan onayla.";
        }
        catch (Exception ex)
        {
            PairingStatusLabel.Text = ex.GetBaseException().Message;
        }
    }

    private async void OnRequestPairClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            var code = PairCodeEntry.Text?.Trim() ?? "";
            var result = await _connection.InvokeAsync<PairingRequestResult>("RequestPairing", code);
            PairingStatusLabel.Text = result.Status;
        }
        catch (Exception ex)
        {
            PairingStatusLabel.Text = ex.GetBaseException().Message;
        }
    }

    private async void OnEndPairingClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try { await _connection.InvokeAsync("EndPairing"); }
        catch (Exception ex) { PairingStatusLabel.Text = ex.GetBaseException().Message; }
    }

    private async void OnDisconnectClicked(object sender, EventArgs e)
    {
        DisconnectButton.IsEnabled = false;
        await DisposeConnectionAsync();
        ConnectionStatusLabel.Text = "Bağlantı kesildi.";
        ConnectButton.IsEnabled = true;
        SetPairingControls(false);
    }

    private async Task DisposeConnectionAsync()
    {
        if (_connection is null) return;
        var oldConnection = _connection;
        _connection = null;
        try { await oldConnection.StopAsync(); }
        finally { await oldConnection.DisposeAsync(); }
    }

    protected override async void OnDisappearing()
    {
        await DisposeConnectionAsync();
        base.OnDisappearing();
    }

    private sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
    private sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequestResult(string RequestId, string Status);
}