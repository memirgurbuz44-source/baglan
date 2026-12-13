using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;

namespace EmirRemote.App.Platforms.Android;

[Service(Exported = false)]
public sealed class ScreenCaptureForegroundService : Service
{
    private const string ChannelId = "emir_remote_screen_share";
    private const int NotificationId = 7342;
    private static TaskCompletionSource<bool>? _started;

    public static async Task<bool> StartAsync(Context context)
    {
        _started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var intent = new Intent(context, typeof(ScreenCaptureForegroundService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(intent);
        else
            context.StartService(intent);
        return await _started.Task.WaitAsync(TimeSpan.FromSeconds(8));
    }

    public override void OnCreate()
    {
        base.OnCreate();
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var manager = (NotificationManager?)GetSystemService(NotificationService);
            manager?.CreateNotificationChannel(new NotificationChannel(
                ChannelId, "Emir Remote ekran paylaşımı", NotificationImportance.Low)
            {
                Description = "Ekran paylaşımı devam ederken görünür bildirim."
            });
        }
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var notification = Build.VERSION.SdkInt >= BuildVersionCodes.O
            ? new Notification.Builder(this, ChannelId)
                .SetContentTitle("Emir Remote ekran paylaşıyor")
                .SetContentText("Ekran paylaşımı etkin. Durdurmak için uygulamaya dön.")
                .SetSmallIcon(Android.Resource.Drawable.IcMenuView)
                .SetOngoing(true)
                .Build()
            : new Notification.Builder(this)
                .SetContentTitle("Emir Remote ekran paylaşıyor")
                .SetContentText("Ekran paylaşımı etkin.")
                .SetSmallIcon(Android.Resource.Drawable.IcMenuView)
                .SetOngoing(true)
                .Build();
        StartForeground(NotificationId, notification);
        _started?.TrySetResult(true);
        _started = null;
        return StartCommandResult.NotSticky;
    }

    public static void Stop(Context context)
    {
        try { context.StopService(new Intent(context, typeof(ScreenCaptureForegroundService))); }
        catch { }
    }

    public override IBinder? OnBind(Intent? intent) => null;
}