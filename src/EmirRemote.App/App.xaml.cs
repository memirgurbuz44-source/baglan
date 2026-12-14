namespace EmirRemote.App;

public partial class App : Application
{
    public App()
    {
        UserAppTheme = AppTheme.Dark;
        InitializeComponent();

        try
        {
            MainPage = new MainPage();
        }
        catch (Exception ex)
        {
            // Keep startup failures visible instead of leaving a blank white screen.
            MainPage = new ContentPage
            {
                BackgroundColor = Color.FromArgb("#10141D"),
                Content = new ScrollView
                {
                    Content = new VerticalStackLayout
                    {
                        Padding = 24,
                        Spacing = 14,
                        Children =
                        {
                            new Label
                            {
                                Text = "EMIR REMOTE - AÇILIŞ HATASI",
                                TextColor = Color.FromArgb("#56D6A2"),
                                FontSize = 18,
                                FontAttributes = FontAttributes.Bold
                            },
                            new Label
                            {
                                Text = "Arayüz yüklenemedi. Hata ayrıntısı:",
                                TextColor = Colors.White,
                                FontSize = 15
                            },
                            new Label
                            {
                                Text = ex.ToString(),
                                TextColor = Color.FromArgb("#FFB4AB"),
                                FontSize = 12
                            }
                        }
                    }
                }
            };
        }
    }
}
