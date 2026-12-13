using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Microsoft.Maui.ApplicationModel;
using System.Diagnostics;
using MediaImage = global::Android.Media.Image;

namespace EmirRemote.App.Platforms.Android;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
    ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int RequestCode = 7341;
    private static TaskCompletionSource<bool>? _result;
    private static MediaProjection? _projection;
    private static VirtualDisplay? _display;
    private static ImageReader? _reader;
    private static HandlerThread? _thread;
    private static long _lastFrame;
    public static event Action<string, int, int>? FrameAvailable;
    public static event Action? ScreenCaptureStopped;

    public static bool OpenAccessibilitySettingsRequested()
    {
        var activity = Platform.CurrentActivity;
        if (activity is null) return false;
        try
        {
            activity.StartActivity(new Intent(global::Android.Provider.Settings.ActionAccessibilitySettings));
            return true;
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("EmirRemote", "Could not open accessibility settings: " + ex.Message);
            return false;
        }
    }

    public static Task<bool> RequestScreenCaptureAsync()
    {
        var activity = Platform.CurrentActivity as MainActivity;
        var manager = activity?.GetSystemService(Context.MediaProjectionService) as MediaProjectionManager;
        if (activity is null || manager is null) return Task.FromResult(false);
        _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        activity.StartActivityForResult(manager.CreateScreenCaptureIntent(), RequestCode);
        return _result.Task;
    }

    public static void StopScreenCapture()
    {
        var wasActive = _projection is not null;
        var display = _display;
        _display = null;
        try { display?.Release(); } catch { }

        var reader = _reader;
        _reader = null;
        try { reader?.Close(); } catch { }

        var projection = _projection;
        _projection = null;
        try { projection?.Stop(); } catch { }

        var thread = _thread;
        _thread = null;
        try { thread?.QuitSafely(); } catch { }

        var activity = Platform.CurrentActivity;
        if (activity is not null) ScreenCaptureForegroundService.Stop(activity);
        if (wasActive) ScreenCaptureStopped?.Invoke();
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != RequestCode) return;
        if (resultCode != Result.Ok || data is null)
        {
            _result?.TrySetResult(false);
            _result = null;
            return;
        }
        try
        {
            await StartCaptureAsync(data);
            _result?.TrySetResult(true);
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("EmirRemote", "Capture start failed: " + ex);
            StopScreenCapture();
            _result?.TrySetResult(false);
        }
        finally { _result = null; }
    }

    private async Task StartCaptureAsync(Intent permissionData)
    {
        StopScreenCapture();
        if (!await ScreenCaptureForegroundService.StartAsync(this))
            throw new InvalidOperationException("Ekran paylaşımı bildirimi başlatılamadı.");
        var manager = (MediaProjectionManager?)GetSystemService(Context.MediaProjectionService)
            ?? throw new InvalidOperationException("MediaProjection manager missing.");
        _projection = manager.GetMediaProjection((int)Result.Ok, permissionData)
            ?? throw new InvalidOperationException("MediaProjection permission missing.");
        var metrics = Resources?.DisplayMetrics ?? throw new InvalidOperationException("Display metrics missing.");
        var width = Math.Max(1, metrics.WidthPixels);
        var height = Math.Max(1, metrics.HeightPixels);
        _reader = ImageReader.NewInstance(width, height, (ImageFormatType)1, 2);
        _thread = new HandlerThread("EmirRemoteCapture");
        _thread.Start();
        var handler = new Handler(_thread.Looper);
        _reader.SetOnImageAvailableListener(new FrameListener(), handler);
        _projection.RegisterCallback(new ProjectionCallback(), handler);
        _display = _projection.CreateVirtualDisplay("EmirRemote", width, height, metrics.DensityDpi,
            global::Android.Views.DisplayFlags.AutoMirror, _reader.Surface, null, handler)
            ?? throw new InvalidOperationException("Virtual display creation failed.");
    }

    private sealed class ProjectionCallback : MediaProjection.Callback
    {
        public override void OnStop() => StopScreenCapture();
    }

    private sealed class FrameListener : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        public void OnImageAvailable(ImageReader? reader)
        {
            if (reader is null) return;
            MediaImage? image = null;
            Bitmap? bitmap = null;
            Bitmap? crop = null;
            Bitmap? scaled = null;
            try
            {
                image = reader.AcquireLatestImage();
                if (image is null) return;
                var now = Stopwatch.GetTimestamp();
                var previous = Interlocked.Read(ref _lastFrame);
                if (previous != 0 && Stopwatch.GetElapsedTime(previous, now).TotalMilliseconds < 16) return;
                Interlocked.Exchange(ref _lastFrame, now);
                var plane = image.GetPlanes()[0];
                var width = image.Width;
                var height = image.Height;
                var paddedWidth = width + Math.Max(0, (plane.RowStride - plane.PixelStride * width) / plane.PixelStride);
                bitmap = Bitmap.CreateBitmap(paddedWidth, height, Bitmap.Config.Argb8888!);
                bitmap.CopyPixelsFromBuffer(plane.Buffer);
                crop = Bitmap.CreateBitmap(bitmap, 0, 0, width, height);
                var output = crop;
                if (width > 1280)
                {
                    scaled = Bitmap.CreateScaledBitmap(crop, 1280, (int)(height * 1280.0 / width), true);
                    output = scaled;
                }
                using var stream = new MemoryStream();
                output.Compress(Bitmap.CompressFormat.Jpeg!, 55, stream);
                FrameAvailable?.Invoke(Convert.ToBase64String(stream.ToArray()), output.Width, output.Height);
            }
            catch (Exception ex) { global::Android.Util.Log.Warn("EmirRemote", "Frame error: " + ex.Message); }
            finally
            {
                image?.Close();
                if (scaled is not null) scaled.Recycle();
                if (crop is not null) crop.Recycle();
                bitmap?.Recycle();
            }
        }
    }
}
