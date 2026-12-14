using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private const string DefaultServer = "https://emir-remote-server.onrender.com";
    private HubConnection? _hub;
    private Entry _serverEntry = null!;
    private Label _status = null!;
    private Label _detail = null!;
    private Button _connect = null!;
    private Button _disconnect = null!;
    private ActivityIndicator _spinner = null!;

    public MainPage()
    {
        InitializeComponent();
        _connect.Clicked += ConnectClicked;
        _disconnect.Clicked += DisconnectClicked;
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