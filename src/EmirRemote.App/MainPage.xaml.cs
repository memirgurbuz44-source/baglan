using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.Graphics;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private HubConnection? _connection;
    private bool _isPaired;
    private bool _isController;
    private bool _controlEnabled;
    private int _remoteScreenWidth;
    private int _remoteScreenHeight;

    public MainPage()
    {
        InitializeComponent();
        BackgroundColor = Color.FromArgb("#10141D");
        if (Content is ScrollView rootScroll) rootScroll.BackgroundColor = Color.FromArgb("#10141D");
        RemoteInputSurface.Drawable = new TransparentInputDrawable();
#if ANDROID
        Platforms.Android.MainActivity.FrameAvailable += OnAndroidFrameAvailable;
        Platforms.Android.MainActivity.ScreenCaptureStopped += OnAndroidScreenCaptureStopped;
#endif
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

            _connection.On<double, double, string, string>("RemotePointer", (x, y, action, button) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
#if ANDROID
                    Platforms.Android.RemoteAccessibilityService.DispatchRemotePointer((float)x, (float)y, action);
#elif WINDOWS
                    Platforms.Windows.WindowsRemoteInput.SendPointer(x, y, action, button);
#endif
                });
            });

            _connection.On<string, string>("RemoteKey", (key, action) =>
            {
#if WINDOWS
                MainThread.BeginInvokeOnMainThread(() => Platforms.Windows.WindowsRemoteInput.SendKey(key, action));
#endif
            });

            _connection.On("ScreenShareStopped", () => MainThread.BeginInvokeOnMainThread(() =>
            {
                RemoteScreenImage.Source = null;
                _remoteScreenWidth = 0;
                _remoteScreenHeight = 0;
                ScreenFrameInfoLabel.Text = "Hedef cihaz ekran paylaşımını durdurdu.";
            }));

            _connection.On<string, int, int>("ScreenFrame", (jpegBase64, width, height) =>
            {
                try
                {
                    var bytes = Convert.FromBase64String(jpegBase64);
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        _remoteScreenWidth = width;
                        _remoteScreenHeight = height;
                        RemoteScreenImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                        ScreenFrameInfoLabel.Text = $"Canlı görüntü • {width} × {height}";
                    });
                }
                catch (FormatException)
                {
                    MainThread.BeginInvokeOnMainThread(() => ScreenFrameInfoLabel.Text = "Geçersiz ekran karesi alındı.");
                }
            });

            _connection.On<bool>("PairingApproved", isController => MainThread.BeginInvokeOnMainThread(() =>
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
                _controlEnabled = enabled;
                if (!enabled && _isController)
                {
                    RemoteScreenImage.Source = null;
                    _remoteScreenWidth = 0;
                    _remoteScreenHeight = 0;
                    ScreenFrameInfoLabel.Text = "Kontrol izni kapatıldı.";
                }
#if ANDROID
                if (!enabled)
                {
                    Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
                }
#endif
#if WINDOWS
                if (!enabled) Platforms.Windows.WindowsScreenCapture.Stop();
#endif
                ControlStatusLabel.Text = enabled
                    ? (_isController
                        ? "Kontrol izni açık. Görüntüye dokunarak hedef cihazı yönetebilirsin."
                        : "Bu cihaz uzaktan kontrol ediliyor. İzni istediğin an kapatabilirsin.")
                    : "Uzaktan kontrol izni kapalı.";
                UpdateControls();
            }));

            _connection.On("PairingEnded", () => MainThread.BeginInvokeOnMainThread(() =>
            {
                _isPaired = false; _isController = false; _controlEnabled = false;
#if ANDROID
                Platforms.Android.MainActivity.StopScreenCapture();
                Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
                Platforms.Windows.WindowsScreenCapture.Stop();
#endif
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
#if ANDROID
                    Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
                    Platforms.Windows.WindowsScreenCapture.Stop();
#endif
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
#if ANDROID
                    Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
                    Platforms.Windows.WindowsScreenCapture.Stop();
#endif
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
        EndPairingButton.IsEnabled = _isPaired;
        StopScreenShareButton.IsEnabled = _isPaired && _controlEnabled;
        RemoteKeyboardEntry.IsEnabled = _isPaired && _isController && _controlEnabled;
        RemoteInputSurface.IsEnabled = _isPaired && _isController && _controlEnabled;
#if ANDROID
        ScreenShareConsentButton.IsEnabled = _isPaired && !_isController && _controlEnabled;
        EnableAndroidControlButton.IsVisible = true;
        EnableAndroidControlButton.IsEnabled = _isPaired && !_isController && _controlEnabled;
#elif WINDOWS
        ScreenShareConsentButton.IsEnabled = _isPaired && !_isController;
        EnableAndroidControlButton.IsVisible = false;
#else
        ScreenShareConsentButton.IsEnabled = false;
        EnableAndroidControlButton.IsVisible = false;
#endif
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

    private async void OnRemoteKeyboardCompleted(object sender, EventArgs e)
    {
        if (!_isController || !_controlEnabled || _connection?.State != HubConnectionState.Connected)
            return;
        var text = RemoteKeyboardEntry.Text ?? string.Empty;
        foreach (var ch in text.Take(40))
        {
            var key = char.ToUpperInvariant(ch).ToString();
            if (!(key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) && ch != ' ')
                continue;
            key = ch == ' ' ? "SPACE" : key;
            try
            {
                await _connection.InvokeAsync("RelayKey", key, "down");
                await _connection.InvokeAsync("RelayKey", key, "up");
            }
            catch (Exception ex)
            {
                ControlStatusLabel.Text = "Klavye girdisi gönderilemedi: " + ex.GetBaseException().Message;
                break;
            }
        }
        try
        {
            await _connection.InvokeAsync("RelayKey", "ENTER", "down");
            await _connection.InvokeAsync("RelayKey", "ENTER", "up");
        }
        catch { }
        RemoteKeyboardEntry.Text = string.Empty;
    }

    private async void OnRemotePointerStart(object sender, TouchEventArgs e) => await SendRemotePointerAsync(e, "down");
    private async void OnRemotePointerMove(object sender, TouchEventArgs e) => await SendRemotePointerAsync(e, "move");
    private async void OnRemotePointerEnd(object sender, TouchEventArgs e) => await SendRemotePointerAsync(e, "up");

    private async Task SendRemotePointerAsync(TouchEventArgs e, string action)
    {
        if (!_isController || !_controlEnabled || _connection?.State != HubConnectionState.Connected)
            return;
        if (e.Touches is null || e.Touches.Length == 0 || RemoteInputSurface.Width <= 0 || RemoteInputSurface.Height <= 0)
            return;
        var point = e.Touches[0];
        var viewWidth = RemoteInputSurface.Width;
        var viewHeight = RemoteInputSurface.Height;
        var x = point.X / viewWidth;
        var y = point.Y / viewHeight;
        if (_remoteScreenWidth > 0 && _remoteScreenHeight > 0)
        {
            var imageAspect = _remoteScreenWidth / (double)_remoteScreenHeight;
            var viewAspect = viewWidth / viewHeight;
            if (viewAspect > imageAspect)
            {
                var displayedWidth = viewHeight * imageAspect;
                var left = (viewWidth - displayedWidth) / 2;
                x = (point.X - left) / displayedWidth;
            }
            else
            {
                var displayedHeight = viewWidth / imageAspect;
                var top = (viewHeight - displayedHeight) / 2;
                y = (point.Y - top) / displayedHeight;
            }
        }
        if (x < 0 || x > 1 || y < 0 || y > 1) return;
        try { await _connection.InvokeAsync("RelayPointer", (double)x, (double)y, action, "left"); }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(() => ControlStatusLabel.Text = "Dokunma iletilemedi: " + ex.GetBaseException().Message); }
    }

    private async void OnEnableAndroidControlClicked(object sender, EventArgs e)
    {
#if ANDROID
        var accepted = await DisplayAlert("Android izin gerekli",
            "Dokunma kontrolü için Android Erişilebilirlik ayarlarında Emir Remote hizmetini kendin etkinleştirmelisin. İzin istediğin zaman kapatılabilir.",
            "Ayarları aç", "İptal");
        if (accepted) Platforms.Android.MainActivity.OpenAccessibilitySettingsRequested();
#endif
    }

    private async void OnStopScreenShareClicked(object sender, EventArgs e)
    {
        if (_isController && _connection?.State == HubConnectionState.Connected)
        {
            try { await _connection.InvokeAsync("DisableControl"); }
            catch (Exception ex) { ControlStatusLabel.Text = ex.GetBaseException().Message; }
            ScreenShareStatusLabel.Text = "Kontrol ve ekran paylaşımı izni kapatıldı.";
        }
        else
        {
#if ANDROID
            Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
            Platforms.Windows.WindowsScreenCapture.Stop();
#endif
#if WINDOWS
            if (_connection?.State == HubConnectionState.Connected && _isPaired && !_isController)
            {
                try { await _connection.InvokeAsync("NotifyScreenShareStopped"); } catch { }
            }
#endif
            ScreenShareStatusLabel.Text = "Ekran paylaşımı durduruldu.";
        }
        ScreenFrameInfoLabel.Text = "Canlı görüntü durduruldu.";
        RemoteScreenImage.Source = null;
        _remoteScreenWidth = 0;
        _remoteScreenHeight = 0;
    }

#if WINDOWS
    private async Task SendWindowsFrameAsync(string jpegBase64, int width, int height)
    {
        var connection = _connection;
        if (connection?.State != HubConnectionState.Connected || !_controlEnabled || _isController)
        {
            Platforms.Windows.WindowsScreenCapture.Stop();
            return;
        }
        try { await connection.InvokeAsync("RelayScreenFrame", jpegBase64, width, height); }
        catch (Exception ex)
        {
            MainThread.BeginInvokeOnMainThread(() => ScreenShareStatusLabel.Text =
                "Görüntü gönderilemedi: " + ex.GetBaseException().Message);
        }
    }
#endif

#if ANDROID
    private async void OnAndroidScreenCaptureStopped()
    {
        MainThread.BeginInvokeOnMainThread(() =>
            ScreenShareStatusLabel.Text = "Android ekran paylaşımı durduruldu.");
        var connection = _connection;
        if (_isPaired && !_isController && connection?.State == HubConnectionState.Connected)
        {
            try { await connection.InvokeAsync("NotifyScreenShareStopped"); } catch { }
        }
    }

    private async void OnAndroidFrameAvailable(string jpegBase64, int width, int height)
    {
        var connection = _connection;
        if (connection?.State != HubConnectionState.Connected || !_controlEnabled || _isController) return;
        try { await connection.InvokeAsync("RelayScreenFrame", jpegBase64, width, height); }
        catch (Exception ex) { MainThread.BeginInvokeOnMainThread(() => ScreenShareStatusLabel.Text = "Görüntü gönderilemedi: " + ex.GetBaseException().Message); }
    }
#endif

    private async void OnScreenShareConsentClicked(object sender, EventArgs e)
    {
#if ANDROID
        if (!_isPaired || _isController) return;
        if (!_controlEnabled)
        {
            ScreenShareStatusLabel.Text = "Önce kontrol iznini ver.";
            return;
        }
        var accepted = await Platforms.Android.MainActivity.RequestScreenCaptureAsync();
        ScreenShareStatusLabel.Text = accepted
            ? "Ekran yakalama başladı. Paylaşım, kontrol izni açıkken sürer."
            : "Ekran paylaşım izni verilmedi; paylaşım başlamadı.";
#elif WINDOWS
        if (!_isPaired || _isController || !_controlEnabled) return;
        var approved = await DisplayAlert("Windows ekran paylaşımı",
            "Bu bilgisayarın ana ekranı eşleşen cihaza canlı olarak gönderilecek. Oturum boyunca ekranda bu uygulamayı açık tut. Paylaşımı istediğin an durdurabilirsin.",
            "Paylaşımı başlat", "İptal");
        if (!approved) return;
        Platforms.Windows.WindowsScreenCapture.Start(SendWindowsFrameAsync);
        ScreenShareStatusLabel.Text = "Windows ekran paylaşımı etkin. Durdur düğmesiyle istediğin an bitirebilirsin.";
#endif
    }

    private async void OnDisableControlClicked(object sender, EventArgs e)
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
#if ANDROID
        Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
        Platforms.Windows.WindowsScreenCapture.Stop();
#endif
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

    protected override void OnAppearing()
    {
        base.OnAppearing();
#if ANDROID
        EnableAndroidControlButton.Text = Platforms.Android.RemoteAccessibilityService.IsEnabled
            ? "Android dokunma izni etkin"
            : "Android dokunma iznini Ayarlar'dan aç";
#endif
    }

    protected override async void OnDisappearing()
    {
#if ANDROID
        Platforms.Android.MainActivity.StopScreenCapture();
                    Platforms.Android.RemoteAccessibilityService.CancelRemoteGesture();
#endif
#if WINDOWS
        Platforms.Windows.WindowsScreenCapture.Stop();
#endif
        await DisposeConnectionAsync();
        base.OnDisappearing();
    }

    private sealed class TransparentInputDrawable : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect) { }
    }

    private sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
    private sealed record PairingCodeResult(string Code, DateTimeOffset ExpiresAtUtc);
    private sealed record PairingRequestResult(string RequestId, string Status);
}