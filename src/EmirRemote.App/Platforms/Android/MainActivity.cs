using Android.App;
using Android.Content;
using Android.Media.Projection;
using Android.OS;
using Microsoft.Maui;

namespace EmirRemote.App.Platforms.Android;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    Exported = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize |
        ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int ScreenCaptureRequestCode = 7341;
    private static TaskCompletionSource<bool>? _screenCaptureResult;

    public static Task<bool> RequestScreenCaptureAsync()
    {
        var activity = Platform.CurrentActivity as MainActivity;
        if (activity is null)
            return Task.FromResult(false);

        var manager = (MediaProjectionManager?)activity.GetSystemService(Context.MediaProjectionService);
        if (manager is null)
            return Task.FromResult(false);

        _screenCaptureResult = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        activity.StartActivityForResult(manager.CreateScreenCaptureIntent(), ScreenCaptureRequestCode);
        return _screenCaptureResult.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ScreenCaptureRequestCode)
            return;

        // The consent result is intentionally not stored or reused in this milestone.
        _screenCaptureResult?.TrySetResult(resultCode == Result.Ok && data is not null);
        _screenCaptureResult = null;
    }
}
