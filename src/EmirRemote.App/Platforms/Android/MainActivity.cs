using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Android.Views;
using Android.Widget;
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


    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        BuildVisiblePairingScreen();
    }

    private void BuildVisiblePairingScreen()
    {
        var background = global::Android.Graphics.Color.ParseColor("#0B1220");
        var panel = global::Android.Graphics.Color.ParseColor("#142035");
        var white = global::Android.Graphics.Color.White;
        var muted = global::Android.Graphics.Color.ParseColor("#AAB8CC");
        var accent = global::Android.Graphics.Color.ParseColor("#45D6A3");

        var root = new global::Android.Widget.LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        root.SetPadding(36, 42, 36, 36);
        root.SetBackgroundColor(background);

        TextView MakeText(string value, float size, global::Android.Graphics.Color color, bool bold = false)
        {
            var view = new TextView(this) { Text = value, TextSize = size };
            view.SetTextColor(color);
            if (bold) view.SetTypeface(null, global::Android.Graphics.TypefaceStyle.Bold);
            view.SetPadding(0, 10, 0, 10);
            return view;
        }

        var scroll = new global::Android.Widget.ScrollView(this);
        var content = new global::Android.Widget.LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        content.AddView(MakeText("EMIR REMOTE", 18, accent, true));
        content.AddView(MakeText("Cihaza bağlan", 30, white, true));
        content.AddView(MakeText("Bağlanmak istediğin cihazın 6 haneli kodunu aşağıya yaz.", 16, muted));

        content.AddView(MakeText("SUNUCU ADRESİ", 13, accent, true));
        var server = new EditText(this) { Text = "https://emir-remote-server.onrender.com" };
        server.SetSingleLine(true);
        server.SetTextColor(white);
        server.SetHintTextColor(muted);
        server.SetPadding(18, 12, 18, 12);
        server.SetBackgroundColor(panel);
        content.AddView(server);

        content.AddView(MakeText("CİHAZ KODU", 13, accent, true));
        var code = new EditText(this)
        {
            Hint = "6 haneli kod",
            InputType = global::Android.Text.InputTypes.ClassNumber
        };
        code.SetSingleLine(true);
        code.SetTextColor(white);
        code.SetHintTextColor(muted);
        code.TextSize = 26;
        code.Gravity = GravityFlags.Center;
        code.SetPadding(18, 18, 18, 18);
        code.SetBackgroundColor(panel);
        content.AddView(code);

        var status = MakeText("Durum: Sunucuya henüz bağlanılmadı.", 14, muted);
        content.AddView(status);

        var connect = new global::Android.Widget.Button(this) { Text = "SUNUCUYU KONTROL ET" };
        connect.SetTextColor(global::Android.Graphics.Color.Black);
        connect.SetBackgroundTintList(global::Android.Content.Res.ColorStateList.ValueOf(accent));
        connect.Click += async (_, _) =>
        {
            connect.Enabled = false;
            status.Text = "Sunucu kontrol ediliyor…";
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                using var response = await http.GetAsync(server.Text.Trim().TrimEnd('/') + "/health");
                response.EnsureSuccessStatusCode();
                status.Text = "Sunucu erişilebilir. Şimdi 6 haneli kodu girebilirsin.";
            }
            catch (Exception ex)
            {
                status.Text = "Sunucuya ulaşılamadı: " + ex.GetBaseException().Message;
            }
            finally { connect.Enabled = true; }
        };
        content.AddView(connect);

        var pair = new global::Android.Widget.Button(this) { Text = "KODLA EŞLEŞ" };
        pair.SetTextColor(global::Android.Graphics.Color.Black);
        pair.SetBackgroundTintList(global::Android.Content.Res.ColorStateList.ValueOf(accent));
        pair.Click += (_, _) =>
        {
            var value = code.Text?.Trim() ?? "";
            if (value.Length != 6 || !value.All(char.IsDigit))
                status.Text = "Lütfen 6 rakamlı cihaz kodu gir.";
            else
                status.Text = "Kod alındı. Eşleştirme için sunucu isteği henüz bu ekrana bağlanmadı.";
        };
        content.AddView(pair);
        content.AddView(MakeText("Güvenlik: Diğer cihazın kullanıcısı bağlantıyı ayrıca onaylamalıdır.", 13, muted));

        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(root);
    }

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
        _display = _projection.CreateVirtualDisplay("EmirRemote", width, height, (int)metrics.DensityDpi,
            global::Android.Views.DisplayFlags.None, _reader.Surface, null, handler)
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