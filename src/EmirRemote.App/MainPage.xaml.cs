using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Shapes;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private const string DefaultServer = "https://emir-remote-server.onrender.com";
    private readonly Entry _serverEntry;
    private readonly Entry _pairCodeEntry;
    private readonly Label _status;
    private readonly Label _detail;
    private readonly Label _generatedCode;
    private readonly Label _pairStatus;
    private readonly Button _connectButton;
    private readonly Button _disconnectButton;
    private readonly Button _createCodeButton;
    private readonly Button _pairButton;
    private readonly ActivityIndicator _busy;
    private readonly Image _remoteScreen;
    private readonly Label _screenStatus;
    private HubConnection? _hub;
    private bool _isController;
    private long _lastUiFrame;

    public MainPage()
    {
        Title = "Emir Remote";
        BackgroundColor = Color.FromArgb("#0B1220");

        _serverEntry = new Entry
        {
            Text = DefaultServer, Placeholder = "Sunucu adresi", Keyboard = Keyboard.Url,
            TextColor = Colors.White, PlaceholderColor = Color.FromArgb("#8190A5"),
            BackgroundColor = Color.FromArgb("#172338")
        };
        _pairCodeEntry = new Entry
        {
            Placeholder = "6 haneli kod", Keyboard = Keyboard.Numeric, MaxLength = 6,
            HorizontalTextAlignment = TextAlignment.Center, FontSize = 24,
            TextColor = Colors.White, PlaceholderColor = Color.FromArgb("#8190A5"),
            BackgroundColor = Color.FromArgb("#172338")
        };
        _status = MakeLabel("Bağlı değil", 16, "#F5C76B", true);
        _detail = MakeLabel("Başlamak için sunucuya bağlan.", 13, "#AAB8CC");
        _generatedCode = MakeLabel("------", 34, "#FFFFFF", true);
        _generatedCode.HorizontalTextAlignment = TextAlignment.Center;
        _pairStatus = MakeLabel("Eşleştirme bekleniyor.", 13, "#AAB8CC");
        _busy = new ActivityIndicator { IsVisible = false, IsRunning = false, Color = Color.FromArgb("#45D6A3") };
        _remoteScreen = new Image { HeightRequest = 420, Aspect = Aspect.AspectFit, BackgroundColor = Color.FromArgb("#050A12") };
        _screenStatus = MakeLabel("Eşleştirme ve kontrol izni sonrasında canlı ekran burada görünecek.", 12, "#AAB8CC");

        _connectButton = MakeButton("SUNUCUYA BAĞLAN", "#45D6A3", "#07130F");
        _disconnectButton = MakeButton("BAĞLANTIYI KES", "#29364B", "#FFFFFF");
        _createCodeButton = MakeButton("KOD OLUŞTUR", "#263751", "#FFFFFF");
        _pairButton = MakeButton("KODLA EŞLEŞ", "#45D6A3", "#07130F");
        _disconnectButton.IsEnabled = false;
        _createCodeButton.IsEnabled = false;
        _pairButton.IsEnabled = false;

        _connectButton.Clicked += ConnectClicked;
        _disconnectButton.Clicked += DisconnectClicked;
        _createCodeButton.Clicked += CreateCodeClicked;
        _pairButton.Clicked += PairClicked;

        var content = new VerticalStackLayout
        {
            Padding = new Thickness(20, 28, 20, 36),
            Spacing = 16,
            Children =
            {
                MakeLabel("EMIR REMOTE", 14, "#45D6A3", true),
                MakeLabel("Cihazlarını bağla", 30, "#FFFFFF", true),
                MakeLabel("6 haneli kodla eşleştir. Bağlantı, diğer cihazın açık onayı olmadan kurulmaz.", 14, "#AAB8CC"),
                MakeSection("1  •  SUNUCU", _serverEntry, _connectButton, _disconnectButton,
                    new HorizontalStackLayout { Spacing = 8, Children = { _busy, _status } }, _detail),
                MakeSection("2  •  BU CİHAZI KONTROL ETTİR",
                    MakeLabel("Bir kod oluştur ve yalnızca bağlanmasını istediğin kişiyle paylaş.", 13, "#AAB8CC"),
                    _generatedCode, MakeLabel("Kod 3 dakika geçerlidir.", 11, "#8190A5"), _createCodeButton),
                MakeSection("3  •  BAŞKA CİHAZA BAĞLAN",
                    MakeLabel("Diğer cihazda oluşturulan 6 haneli kodu gir.", 13, "#AAB8CC"),
                    _pairCodeEntry, _pairButton, _pairStatus),
                MakeSection("4  •  UZAK CİHAZ EKRANI", _screenStatus, _remoteScreen),
                MakeLabel("Güvenlik: Hedef cihaz eşleştirmeyi, ekran paylaşımını ve kontrol iznini açıkça onaylar.", 11, "#71829A")
            }
        };
        Content = new ScrollView { Content = content };
    }

    private static Label MakeLabel(string text, double size, string color, bool bold = false) =>
        new() { Text = text, FontSize = size, TextColor = Color.FromArgb(color),
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap };

    private static Button MakeButton(string text, string background, string foreground) =>
        new() { Text = text, BackgroundColor = Color.FromArgb(background),
            TextColor = Color.FromArgb(foreground), FontAttributes = FontAttributes.Bold,
            CornerRadius = 12, HeightRequest = 50 };

    private static Border MakeSection(string heading, params View[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 12 };
        stack.Children.Add(MakeLabel(heading, 13, "#45D6A3", true));
        foreach (var child in children) stack.Children.Add(child);
        return new Border
        {
            BackgroundColor = Color.FromArgb("#142035"),
            Stroke = Color.FromArgb("#263751"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = 17,
            Content = stack
        };
    }

    private async void ConnectClicked(object? sender, EventArgs e)
    {
        if (_hub?.State == HubConnectionState.Connected) return;
        var address = _serverEntry.Text?.Trim().TrimEnd('/');
        if (!Uri.TryCreate(address, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
        {
            SetStatus("Sunucu adresi geçersiz.", "https:// ile başlayan adres gir.", false);
            return;
        }
        SetBusy(true);
        SetStatus("Bağlanıyor…", "Sunucu kontrol ediliyor.", false);
        try
        {
            await DisposeHubAsync();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            using var response = await http.GetAsync(new Uri(baseUri, "/health"));
            response.EnsureSuccessStatusCode();
            var connection = new HubConnectionBuilder().WithUrl(new Uri(baseUri, "/signal"))
                .WithAutomaticReconnect().Build();

            connection.On<string, string>("PairingRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approved = await DisplayAlert("Eşleştirme isteği", message + "\nBu cihaza bağlanılsın mı?", "Onayla", "Reddet");
                    try
                    {
                        await connection.InvokeAsync<bool>("RespondToPairing", requestId, approved);
                        _pairStatus.Text = approved ? "İstek onaylandı." : "İstek reddedildi.";
                    }
                    catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
                });
            });
            connection.On<bool>("PairingApproved", async controller =>
            {
                _isController = controller;
                await MainThread.InvokeOnMainThreadAsync(() =>
                    _pairStatus.Text = controller
                        ? "Eşleştirme tamamlandı. Kontrol izni isteniyor…"
                        : "Eşleştirme tamamlandı. Diğer cihazdan kontrol isteği bekleniyor.");
                if (controller)
                {
                    try
                    {
                        var result = await connection.InvokeAsync<string>("RequestControl");
                        await MainThread.InvokeOnMainThreadAsync(() => _pairStatus.Text = result);
                    }
                    catch (Exception ex)
                    {
                        await MainThread.InvokeOnMainThreadAsync(() => _pairStatus.Text = ex.GetBaseException().Message);
                    }
                }
            });
            connection.On("PairingRejected", () =>
                MainThread.BeginInvokeOnMainThread(() => _pairStatus.Text = "İstek reddedildi veya zaman aşımına uğradı."));
            connection.On("PairingEnded", () =>
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    _pairStatus.Text = "Eşleştirme sona erdi.";
                    _screenStatus.Text = "Ekran bağlantısı kapandı.";
                    _remoteScreen.Source = null;
                }));
            connection.On<string, string>("ControlRequested", async (requestId, message) =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    var approved = await DisplayAlert("Kontrol izni", message + "\nKontrole izin verilsin mi?", "İzin ver", "Reddet");
                    try { await connection.InvokeAsync<bool>("RespondToControl", requestId, approved); }
                    catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
                });
            });
            connection.On<bool>("ControlPermissionChanged", async allowed =>
            {
                await MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    if (_isController)
                    {
                        _pairStatus.Text = allowed ? "Kontrol izni verildi. Ekran bekleniyor…" : "Kontrol izni kapalı.";
                        return;
                    }
                    if (!allowed)
                    {
#if ANDROID
                        EmirRemote.App.Platforms.Android.MainActivity.StopScreenCapture();
#endif
                        _screenStatus.Text = "Ekran paylaşımı durduruldu.";
                        return;
                    }
#if ANDROID
                    _screenStatus.Text = "Android ekran paylaşımı izni bekleniyor…";
                    var started = await EmirRemote.App.Platforms.Android.MainActivity.RequestScreenCaptureAsync();
                    if (!started)
                    {
                        _screenStatus.Text = "Ekran paylaşımına izin verilmedi.";
                        try { await connection.InvokeAsync("DisableControl"); } catch { }
                    }
                    else _screenStatus.Text = "Ekran paylaşılıyor. İstediğinde bağlantıyı kesebilirsin.";
#else
                    _screenStatus.Text = "Canlı ekran yakalama bu sürümde Android hedef cihazda kullanılabilir.";
                    try { await connection.InvokeAsync("DisableControl"); } catch { }
#endif
                });
            });
            connection.On<string, int, int>("ScreenFrame", (jpegBase64, width, height) =>
            {
                try
                {
                    var bytes = Convert.FromBase64String(jpegBase64);
                    var now = Environment.TickCount64;
                    if (now - Interlocked.Read(ref _lastUiFrame) < 50) return;
                    Interlocked.Exchange(ref _lastUiFrame, now);
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        _remoteScreen.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                        _screenStatus.Text = $"Canlı ekran • {width} × {height}";
                    });
                }
                catch (Exception ex)
                {
                    MainThread.BeginInvokeOnMainThread(() => _screenStatus.Text = "Ekran karesi okunamadı: " + ex.Message);
                }
            });
            await connection.StartAsync();
            await connection.InvokeAsync<ServerPing>("Ping");
            _hub = connection;
#if ANDROID
            EmirRemote.App.Platforms.Android.MainActivity.FrameAvailable += OnFrameAvailable;
#endif
            SetStatus("Sunucuya bağlandı", "Artık kod oluşturabilir veya kod girebilirsin.", true);
            RefreshButtons();
        }
        catch (Exception ex)
        {
            await DisposeHubAsync();
            SetStatus("Bağlantı kurulamadı", ex.GetBaseException().Message, false);
        }
        finally { SetBusy(false); }
    }

    private async void CreateCodeClicked(object? sender, EventArgs e)
    {
        if (_hub?.State != HubConnectionState.Connected) return;
        _createCodeButton.IsEnabled = false;
        try
        {
            var result = await _hub.InvokeAsync<PairingCodeResult>("CreatePairingCode");
            _generatedCode.Text = result.Code;
            _pairStatus.Text = "Kod oluşturuldu. Diğer cihazın kodu girmesini bekliyor.";
        }
        catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
        finally { RefreshButtons(); }
    }

    private async void PairClicked(object? sender, EventArgs e)
    {
        if (_hub?.State != HubConnectionState.Connected) return;
        var code = _pairCodeEntry.Text?.Trim() ?? string.Empty;
        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            _pairStatus.Text = "Lütfen 6 rakamlı kod gir.";
            return;
        }
        _pairButton.IsEnabled = false;
        try
        {
            var result = await _hub.InvokeAsync<PairingRequestResult>("RequestPairing", code);
            _pairStatus.Text = result.Status;
        }
        catch (Exception ex) { _pairStatus.Text = ex.GetBaseException().Message; }
        finally { RefreshButtons(); }
    }

    private async void DisconnectClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        try
        {
            if (_hub?.State == HubConnectionState.Connected)
                try { await _hub.InvokeAsync("EndPairing"); } catch { }
            await DisposeHubAsync();
#if ANDROID
            EmirRemote.App.Platforms.Android.MainActivity.StopScreenCapture();
#endif
            _remoteScreen.Source = null;
            _screenStatus.Text = "Ekran bağlantısı kapandı.";
            _generatedCode.Text = "------";
            _pairStatus.Text = "Bağlantı kesildi.";
            SetStatus("Bağlantı kesildi", "Sunucu bağlantısı kapatıldı.", false);
        }
        finally { SetBusy(false); RefreshButtons(); }
    }

    private void SetBusy(bool busy)
    {
        _busy.IsVisible = busy;
        _busy.IsRunning = busy;
        _connectButton.IsEnabled = !busy && _hub?.State != HubConnectionState.Connected;
        _serverEntry.IsEnabled = !busy && _hub?.State != HubConnectionState.Connected;
        _disconnectButton.IsEnabled = !busy && _hub?.State == HubConnectionState.Connected;
        _createCodeButton.IsEnabled = !busy && _hub?.State == HubConnectionState.Connected;
        _pairButton.IsEnabled = !busy && _hub?.State == HubConnectionState.Connected;
    }

    private void RefreshButtons() => SetBusy(false);

    private void SetStatus(string title, string detail, bool connected)
    {
        _status.Text = title;
        _status.TextColor = Color.FromArgb(connected ? "#45D6A3" : "#F5C76B");
        _detail.Text = detail;
    }

#if ANDROID
    private void OnFrameAvailable(string jpegBase64, int width, int height)
    {
        var connection = _hub;
        if (connection?.State != HubConnectionState.Connected || _isController) return;
        _ = Task.Run(async () =>
        {
            try { await connection.InvokeAsync("RelayScreenFrame", jpegBase64, width, height); }
            catch (Exception ex)
            {
                MainThread.BeginInvokeOnMainThread(() => _screenStatus.Text = "Ekran aktarım hatası: " + ex.GetBaseException().Message);
            }
        });
    }
#endif

    private async Task DisposeHubAsync()
    {
#if ANDROID
        EmirRemote.App.Platforms.Android.MainActivity.FrameAvailable -= OnFrameAvailable;
#endif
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