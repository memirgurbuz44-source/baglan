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
        ConnectionStatusLabel.Text = "Sunucuya bağlanılıyor...";

        try
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            _connection = new HubConnectionBuilder()
                .WithUrl(new Uri(uri, "/signal"))
                .WithAutomaticReconnect()
                .Build();

            await _connection.StartAsync();
            var ping = await _connection.InvokeAsync<ServerPing>("Ping");

            ConnectionStatusLabel.Text =
                $"Bağlandı • {ping.Service} • Sunucu saati: {ping.ServerTimeUtc.LocalDateTime:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            ConnectionStatusLabel.Text = $"Bağlantı başarısız: {ex.GetBaseException().Message}";
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private sealed record ServerPing(string Service, DateTimeOffset ServerTimeUtc);
}
