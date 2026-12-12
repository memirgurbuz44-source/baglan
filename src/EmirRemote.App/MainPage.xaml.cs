namespace EmirRemote.App;

public partial class MainPage : ContentPage
{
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

    private async void OnPairClicked(object sender, EventArgs e)
    {
        var code = PairCodeEntry.Text?.Trim() ?? string.Empty;

        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            StatusLabel.Text = "Lütfen 6 haneli kod gir.";
            return;
        }

        StatusLabel.Text = "Arayüz hazır. Güvenli sunucu eşleştirmesi henüz bağlanmadı.";
        await DisplayAlert("Başlangıç sürümü",
            "Bu sürüm gerçek bağlantı kurmaz. Sonraki aşamada süreli ve tek kullanımlık kodlarla sunucu eşleştirmesi eklenecek.",
            "Tamam");
    }
}
