using Microsoft.AspNetCore.SignalR.Client;

namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
    private HubConnection? _connection;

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
            ConnectionStatusLabel.Text = "Geçerli bir http:// veya https:// sunucu adresi gir.";
            return;
        }

        ConnectButton.IsEnabled = false;
        ConnectionStatusLabel.Text = "SignalR sunucusuna bağlanılıyor...";

        try
        {
            await DisposeConnectionAsync();

            _connection = new HubConnectionBuilder()
                .WithUrl(new Uri(uri, "/signal"))
                .WithAutomaticReconnect()
                .Build();

            _connection.Reconnecting += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı yenileniyor...";
                    DisconnectButton.IsEnabled = true;
                });
                return Task.CompletedTask;
            };

            _connection.Reconnected += connectionId =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                    ConnectionStatusLabel.Text = "SignalR yeniden bağlandı.");
                return Task.CompletedTask;
            };

            _connection.Closed += error =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    ConnectionStatusLabel.Text = "Bağlantı kapandı.";
                    ConnectButton.IsEnabled = true;
                    DisconnectButton.IsEnabled = false;
                });
                return Task.CompletedTask;
            };

            await _connection.StartAsync();
            var ping = await _connection.InvokeAsync<ServerPing>("Ping");

            ConnectionStatusLabel.Text =
                $"Bağlandı • {ping.Service} • Sunucu saati: {ping.ServerTimeUtc.ToLocalTime():HH:mm:ss}";
            DisconnectButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            ConnectionStatusLabel.Text = $"Bağlantı başarısız: {ex.GetBaseException().Message}";
            await DisposeConnectionAsync();
            DisconnectButton.IsEnabled = false;
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private async void OnDisconnectClicked(object sender, EventArgs e)
    {
        DisconnectButton.IsEnabled = false;
        await DisposeConnectionAsync();
        ConnectionStatusLabel.Text = "Bağlantı kesildi.";
        ConnectButton.IsEnabled = true;
    }

    private async Task DisposeConnectionAsync()
    {
        if (_connection is null)
            return;

        var oldConnection = _connection;
        _connection = null;

        try
        {
            await oldConnection.StopAsync();
        }
        finally
        {
            await oldConnection.DisposeAsync();
        }
    }

    protected override async void OnDisappearing()
    {
        await DisposeConnectionAsync();
        base.OnDisappearing();
    }

    private sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
}