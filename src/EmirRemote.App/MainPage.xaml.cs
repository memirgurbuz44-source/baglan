using Microsoft.AspNetCore.SignalR.Client;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private HubConnection? _connection;
    private bool _isPaired;
    private bool _isController;
    private bool _controlEnabled;

    public MainPage()
    {
        InitializeComponent();\n#if ANDROID\n        Platforms.Android.MainActivity.FrameAvailable += OnAndroidFrameAvailable;\n#endif
#if ANDROID
        PlatformLabel.Text = "Android cihaz / tablet";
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
            _connection = new HubConnectionBuilder().WithUrl(new Uri(uri, "/signal"))
                .WithAutomaticReconnect().Build();

            _connection.On<string, string>("PairingRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approved = await DisplayAlert("Bağlantı isteği",
                        message + "\n\nBu cihazın eşleştirilmesine izin veriyor musun?",
                        "Onayla", "Reddet");
                    if (_connection?.State == HubConnectionState.Connected)
                    {
                        try { await _connection.InvokeAsync<bool>("RespondToPairing", requestId, approved); }
                        catch (Exception ex) { PairingStatusLabel.Text = "Yanıtlanamadı: " + ex.GetBaseException().Message; }
                    }
                });
            });

            _connection.On<string, int, int>("ScreenFrame", (jpegBase64, width, height) =>\n            {\n                try\n                {\n                    var bytes = Convert.FromBase64String(jpegBase64);\n                    MainThread.BeginInvokeOnMainThread(() =>\n                    {\n                        RemoteScreenImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));\n                        ScreenFrameInfoLabel.Text = $"Canlı görüntü • {width} × {height}";\n                    });\n                }\n                catch (FormatException)\n                {\n                    MainThread.BeginInvokeOnMainThread(() => ScreenFrameInfoLabel.Text = "Geçersiz ekran karesi alındı.");\n                }\n            });\n\n            _connection.On<bool>("PairingApproved", isController => MainThread.BeginInvokeOnMainThread(() =>
            {
                _isPaired = true;
                _isController = isController;
                PairingStatusLabel.Text = isController
                    ? "Bağlandı. Bu cihaz KONTROL EDEN cihaz."
                    : "Bağlandı. Bu cihaz KONTROL EDİLECEK cihaz.";
                UpdateControls();
            }));

            _connection.On("PairingRejected", () => MainThread.BeginInvokeOnMainThread(() =>
                PairingStatusLabel.Text = "Bağlantı isteği reddedildi veya zaman aşımına uğradı."));

            _connection.On<string, string>("ControlRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approved = await DisplayAlert("Uzaktan kontrol izni",
                        message + "\n\nDiğer cihazın bu cihazı kontrol etmesine izin veriyor musun?",
                        "İzin ver", "Reddet");
                    if (_connection?.State == HubConnectionState.Connected)
                    {
                        try { await _connection.InvokeAsync<bool>("RespondToControl", requestId, approved); }
                        catch (Exception ex) { ControlStatusLabel.Text = "İzin yanıtlanamadı: " + ex.GetBaseException().Message; }
                    }
                });
            });

            _connection.On<bool>("ControlPermissionChanged", enabled => MainThread.BeginInvokeOnMainThread(() =>
            {
                _controlEnabled = enabled;\n#if ANDROID\n                if (!enabled) Platforms.Android.MainActivity.StopScreenCapture();\n#endif
                ControlStatusLabel.Text = enabled
                    ? "Uzaktan kontrol izni açık. Canlı kontrol aktarımı bu sürümde henüz yok."
                    : "Uzaktan kontrol izni kapalı.";
                UpdateControls();
            }));

            _connection.On("PairingEnded", () => MainThread.BeginInvokeOnMainThread(() =>
            {
                _isPaired = false; _isController = false; _controlEnabled = false;
                PairingStatusLabel.Text = "Eşleştirme sona erdi.";
                ControlStatusLabel.Text = "Kontrol izni kapatıldı.";
                UpdateControls();
            }));

            _connection.Reconnecting += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı yenileniyor...";
                    ResetPairingState(); SetPairingControls(false);
                });
                return Task.CompletedTask;
            };
            _connection.Reconnected += connectionId =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                    ConnectionStatusLabel.Text = "Sunucuya yeniden bağlandı. Güvenlik için tekrar eşleştir.");
                ResetPairingState();
                return Task.CompletedTask;
            };
            _connection.Closed += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı kapandı.";
                    ConnectButton.IsEnabled = true; DisconnectButton.IsEnabled = false;
                    ResetPairingState(); SetPairingControls(false);
                });
                return Task.CompletedTask;
            };

            await _connection.StartAsync();
            var ping = await _connection.InvokeAsync<ServerPing>("Ping");
            ConnectionStatusLabel.Text = $"Bağlandı • {ping.Service} • {ping.ServerTimeUtc.ToLocalTime():HH:mm:ss}";
            DisconnectButton.IsEnabled = true;
            SetPairingControls(true);
        }
        catch (Exception ex)
        {
            ConnectionStatusLabel.Text = $"Bağlantı başarısız: {ex.GetBaseException().Message}";
            await DisposeConnectionAsync();
            DisconnectButton.IsEnabled = false; SetPairingControls(false);
        }
        finally { ConnectButton.IsEnabled = true; }
    }

    private void ResetPairingState()
    {
        _isPaired = false; _isController = false; _controlEnabled = false;
        UpdateControls();
    }

    private void UpdateControls()
    {
        RequestControlButton.IsEnabled = _isPaired && _isController && !_controlEnabled;
        DisableControlButton.IsEnabled = _isPaired && _controlEnabled;
        EndPairingButton.IsEnabled = _isPaired;\n#if ANDROID\n        ScreenShareConsentButton.IsEnabled = _isPaired && !_isController;\n#else\n        ScreenShareConsentButton.IsEnabled = false;\n#endif
    }

    private void SetPairingControls(bool enabled)
    {
        CreateCodeButton.IsEnabled = enabled && !_isPaired;
        RequestPairButton.IsEnabled = enabled && !_isPaired;
        PairCodeEntry.IsEnabled = enabled && !_isPaired;
        UpdateControls();
    }

    private async void OnCreateCodeClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            var result = await _connection.InvokeAsync<PairingCodeResult>("CreatePairingCode");
            PairCodeLabel.Text = result.Code;
            PairingStatusLabel.Text = "Bu cihaz kontrol edilecek. Kodu kontrol edecek cihaza ver.";
        }
        catch (Exception ex) { PairingStatusLabel.Text = ex.GetBaseException().Message; }
    }

    private async void OnRequestPairClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try
        {
            var result = await _connection.InvokeAsync<PairingRequestResult>("RequestPairing", PairCodeEntry.Text?.Trim() ?? "");
            PairingStatusLabel.Text = result.Status;
        }
        catch (Exception ex) { PairingStatusLabel.Text = ex.GetBaseException().Message; }
    }

    private async void OnRequestControlClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected || !_isController) return;
        try
        {
            var status = await _connection.InvokeAsync<string>("RequestControl");
            ControlStatusLabel.Text = status;
        }
        catch (Exception ex) { ControlStatusLabel.Text = ex.GetBaseException().Message; }
    }

    private async void OnStopScreenShareClicked(object sender, EventArgs e)\n    {\n#if ANDROID\n        Platforms.Android.MainActivity.StopScreenCapture();\n#endif\n        ScreenShareStatusLabel.Text = "Ekran paylaşımı durduruldu.";\n        ScreenFrameInfoLabel.Text = "Canlı görüntü durduruldu.";\n        RemoteScreenImage.Source = null;\n    }\n\n#if ANDROID\n    private async void OnAndroidFrameAvailable(string jpegBase64, int width, int height)\n    {\n        var connection = _connection;\n        if (connection?.State != HubConnectionState.Connected || !_controlEnabled || _isController) return;\n        try { await connection.InvokeAsync("RelayScreenFrame", jpegBase64, width, height); }\n        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(() => ScreenShareStatusLabel.Text = "Görüntü gönderilemedi: " + ex.GetBaseException().Message); }\n    }\n#endif\n\n    private async void OnScreenShareConsentClicked(object sender, EventArgs e)\n    {\n#if ANDROID\n        if (!_isPaired || _isController) return;\n        if (!_controlEnabled)\n        {\n            ScreenShareStatusLabel.Text = "Önce kontrol iznini ver.";\n            return;\n        }\n        var accepted = await Platforms.Android.MainActivity.RequestScreenCaptureAsync();\n        ScreenShareStatusLabel.Text = accepted\n            ? "Android ekran paylaşım izni verildi. Görüntü aktarımı henüz bağlanmadı."\n            : "Ekran paylaşım izni verilmedi; paylaşım başlamadı.";\n#else\n        await DisplayAlert("Bilgi", "Windows ekran seçme izni entegrasyonu henüz eklenmedi.", "Tamam");\n#endif\n    }\n\n    private async void OnDisableControlClicked(object sender, EventArgs e)
    {
        if (_connection?.State != HubConnectionState.Connected) return;
        try { await _connection.InvokeAsync("DisableControl"); }
        catch (Exception ex) { ControlStatusLabel.Text = ex.GetBaseException().Message; }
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
        ResetPairingState(); SetPairingControls(false);
    }

    private async Task DisposeConnectionAsync()
    {
        if (_connection is null) return;
        var oldConnection = _connection; _connection = null;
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