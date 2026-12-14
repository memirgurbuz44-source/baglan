using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private const string DefaultServer = "https://emir-remote-server.onrender.com";
    private HubConnection? _hub;
    private readonly Entry _serverEntry;
    private readonly Label _status;
    private readonly Label _detail;
    private readonly Button _connect;
    private readonly Button _disconnect;
    private readonly ActivityIndicator _spinner;

    public MainPage()
    {
        InitializeComponent();
        Title = "Emir Remote";
        BackgroundColor = Color.FromArgb("#0B1220");

        _serverEntry = new Entry
        {
            Text = DefaultServer,
            Placeholder = "Sunucu adresi",
            Keyboard = Keyboard.Url,
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#8190A5"),
            BackgroundColor = Color.FromArgb("#172338")
        };

        _status = new Label
        {
            Text = "Bağlantı kurulmadı",
            TextColor = Color.FromArgb("#F5C76B"),
            FontSize = 17,
            FontAttributes = FontAttributes.Bold
        };
        _detail = new Label
        {
            Text = "Render sunucusuna bağlanmak için aşağıdaki düğmeye dokun.",
            TextColor = Color.FromArgb("#AAB8CC"),
            FontSize = 13
        };
        _spinner = new ActivityIndicator { IsVisible = false, IsRunning = false, Color = Color.FromArgb("#45D6A3") };

        _connect = new Button
        {
            Text = "SUNUCUYA BAĞLAN",
            BackgroundColor = Color.FromArgb("#45D6A3"),
            TextColor = Color.FromArgb("#07130F"),
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 13,
            HeightRequest = 54
        };
        _connect.Clicked += ConnectClicked;

        _disconnect = new Button
        {
            Text = "BAĞLANTIYI KES",
            BackgroundColor = Color.FromArgb("#29364B"),
            TextColor = Colors.White,
            CornerRadius = 13,
            HeightRequest = 50,
            IsEnabled = false
        };
        _disconnect.Clicked += DisconnectClicked;

        var card = new Border
        {
            BackgroundColor = Color.FromArgb("#142035"),
            Stroke = Color.FromArgb("#263751"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 },
            Padding = 20,
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Label { Text = "BAĞLANTI", TextColor = Color.FromArgb("#45D6A3"), FontSize = 12, CharacterSpacing = 2, FontAttributes = FontAttributes.Bold },
                    _serverEntry,
                    _connect,
                    _disconnect,
                    new HorizontalStackLayout { Spacing = 10, Children = { _spinner, _status } },
                    _detail
                }
            }
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(22, 48, 22, 28),
                Spacing = 22,
                Children =
                {
                    new Label { Text = "EMIR REMOTE", TextColor = Color.FromArgb("#45D6A3"), FontSize = 14, CharacterSpacing = 4, FontAttributes = FontAttributes.Bold },
                    new Label { Text = "Cihazların\narasında güvenli bağlantı.", TextColor = Colors.White, FontSize = 30, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap },
                    new Label { Text = "Önce sunucu bağlantısını doğrula. Bağlantı durumu burada canlı olarak gösterilir.", TextColor = Color.FromArgb("#AAB8CC"), FontSize = 14 },
                    card,
                    new Label { Text = "Sunucu: emir-remote-server.onrender.com\nSignalR: /signal  •  Sağlık: /health", TextColor = Color.FromArgb("#71829A"), FontSize = 11 }
                }
            }
        };
    }

    private async void ConnectClicked(object? sender, EventArgs e)
    {
        if (_hub?.State == HubConnectionState.Connected)
            return;

        var address = _serverEntry.Text?.Trim().TrimEnd('/');
        if (!Uri.TryCreate(address, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
        {
            SetStatus("Adres hatalı", "https:// ile başlayan geçerli bir sunucu adresi gir.", false);
            return;
        }

        SetBusy(true);
        SetStatus("Bağlanılıyor…", "Render sunucusuna erişiliyor.", false);
        try
        {
            await DisposeHubAsync();

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            var healthUri = new Uri(baseUri, "/health");
            HttpResponseMessage? healthResponse = null;
            Exception? lastHealthError = null;

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                SetStatus("Sunucu kontrol ediliyor…", $"Render uyanıyor olabilir. Deneme {attempt}/2 (en fazla 60 saniye).", false);
                try
                {
                    healthResponse = await http.GetAsync(healthUri);
                    if (healthResponse.IsSuccessStatusCode)
                        break;

                    lastHealthError = new HttpRequestException($"Sunucu HTTP {(int)healthResponse.StatusCode} yanıtı verdi.");
                    healthResponse.Dispose();
                    healthResponse = null;
                }
                catch (Exception ex) when (ex is TaskCanceledException or HttpRequestException)
                {
                    lastHealthError = ex;
                }

                if (attempt < 2)
                    await Task.Delay(TimeSpan.FromSeconds(3));
            }

            if (healthResponse is null || !healthResponse.IsSuccessStatusCode)
                throw new Exception("Sunucu sağlık kontrolünden geçemedi. İnternet bağlantını ve Render durumunu kontrol edip tekrar dene.", lastHealthError);

            healthResponse.Dispose();

            _hub = new HubConnectionBuilder()
                .WithUrl(new Uri(baseUri, "/signal"))
                .WithAutomaticReconnect()
                .Build();

            _hub.Reconnecting += error =>
            {
                MainThread.BeginInvokeOnMainThread(() => SetStatus("Bağlantı yenileniyor…", "Sunucu bağlantısı koptu; yeniden bağlanma deneniyor.", false));
                return Task.CompletedTask;
            };
            _hub.Reconnected += connectionId =>
            {
                MainThread.BeginInvokeOnMainThread(() => SetStatus("Sunucuya bağlı", "Bağlantı yeniden kuruldu. Ping başarılı.", true));
                return Task.CompletedTask;
            };
            _hub.Closed += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    SetStatus("Bağlantı kapandı", error?.GetBaseException().Message ?? "Sunucu bağlantısı kapandı.", false);
                    _connect.IsEnabled = true;
                    _disconnect.IsEnabled = false;
                });
                return Task.CompletedTask;
            };

            SetStatus("SignalR bağlantısı kuruluyor…", "Sunucu yanıt verdi; canlı bağlantı başlatılıyor.", false);
            await _hub.StartAsync();
            var ping = await _hub.InvokeAsync<ServerPing>("Ping");
            SetStatus("SUNUCUYA BAĞLANDI", $"{ping.Service}\nPing başarılı • {ping.ServerTimeUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}", true);
            _connect.IsEnabled = false;
            _disconnect.IsEnabled = true;
        }
        catch (Exception ex)
        {
            await DisposeHubAsync();
            SetStatus("BAĞLANTI BAŞARISIZ", ex.GetBaseException().Message, false);
            _connect.IsEnabled = true;
            _disconnect.IsEnabled = false;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void DisconnectClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        await DisposeHubAsync();
        SetStatus("BAĞLANTI KESİLDİ", "Sunucu bağlantısı kapatıldı.", false);
        _connect.IsEnabled = true;
        _disconnect.IsEnabled = false;
        SetBusy(false);
    }

    private void SetBusy(bool busy)
    {
        _spinner.IsVisible = busy;
        _spinner.IsRunning = busy;
        _connect.IsEnabled = !busy && _hub?.State != HubConnectionState.Connected;
        _disconnect.IsEnabled = !busy && _hub?.State == HubConnectionState.Connected;
        _serverEntry.IsEnabled = !busy && _hub?.State != HubConnectionState.Connected;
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
}