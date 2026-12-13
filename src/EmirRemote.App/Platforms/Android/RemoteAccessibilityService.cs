using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views.Accessibility;

namespace EmirRemote.App.Platforms.Android;

[Service(
    Label = "Emir Remote kontrol hizmeti",
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE",
    Exported = true)]
[IntentFilter(new[] { "android.accessibilityservice.AccessibilityService" })]
[MetaData("android.accessibilityservice", Resource = "@xml/emir_remote_accessibility")]
public sealed class RemoteAccessibilityService : AccessibilityService
{
    private static RemoteAccessibilityService? _instance;
    private Android.Graphics.Path? _activePath;
    private GestureDescription.StrokeDescription? _activeStroke;

    public static bool IsEnabled => _instance is not null;

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        _instance = this;
    }

    public static bool DispatchRemotePointer(float normalizedX, float normalizedY, string action)
    {
        var service = _instance;
        if (service is null) return false;
        var metrics = service.Resources?.DisplayMetrics;
        if (metrics is null) return false;

        var x = Math.Clamp(normalizedX, 0f, 1f) * Math.Max(1, metrics.WidthPixels);
        var y = Math.Clamp(normalizedY, 0f, 1f) * Math.Max(1, metrics.HeightPixels);

        try
        {
            if (action == "down")
            {
                service._activePath = new Android.Graphics.Path();
                service._activePath.MoveTo(x, y);
                service._activeStroke = new GestureDescription.StrokeDescription(
                    service._activePath, 0, 60_000, true);
                var start = new GestureDescription.Builder().AddStroke(service._activeStroke).Build();
                return service.DispatchGesture(start, null, null);
            }

            if (action == "move" && service._activeStroke is not null)
            {
                var next = new Android.Graphics.Path();
                next.MoveTo(x, y);
                var continued = service._activeStroke.ContinueStroke(next, 0, 40, true);
                service._activeStroke = continued;
                return service.DispatchGesture(
                    new GestureDescription.Builder().AddStroke(continued).Build(), null, null);
            }

            if (action == "up" && service._activeStroke is not null)
            {
                var end = new Android.Graphics.Path();
                end.MoveTo(x, y);
                var completed = service._activeStroke.ContinueStroke(end, 0, 1, false);
                service._activeStroke = null;
                service._activePath = null;
                return service.DispatchGesture(
                    new GestureDescription.Builder().AddStroke(completed).Build(), null, null);
            }

            if (action == "move")
            {
                var tapPath = new Android.Graphics.Path();
                tapPath.MoveTo(x, y);
                tapPath.LineTo(x + 1, y + 1);
                var tap = new GestureDescription.Builder()
                    .AddStroke(new GestureDescription.StrokeDescription(tapPath, 0, 40))
                    .Build();
                return service.DispatchGesture(tap, null, null);
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("EmirRemote", "Accessibility gesture failed: " + ex.Message);
        }
        return false;
    }

    protected override void OnAccessibilityEvent(AccessibilityEvent? e) { }
    public override void OnInterrupt()
    {
        _activeStroke = null;
        _activePath = null;
    }

    protected override void OnDestroy()
    {
        if (ReferenceEquals(_instance, this)) _instance = null;
        base.OnDestroy();
    }
}