using System.Runtime.InteropServices;

namespace EmirRemote.App.Platforms.Windows;

internal static class WindowsRemoteInput
{
    private const uint MouseMove = 0x0001;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const uint MiddleDown = 0x0020;
    private const uint MiddleUp = 0x0040;

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nuint extraInfo);

    public static void SendPointer(double normalizedX, double normalizedY, string action, string? button)
    {
        var width = Math.Max(1, GetSystemMetrics(0));
        var height = Math.Max(1, GetSystemMetrics(1));
        var x = Math.Clamp((int)Math.Round(normalizedX * (width - 1)), 0, width - 1);
        var y = Math.Clamp((int)Math.Round(normalizedY * (height - 1)), 0, height - 1);
        SetCursorPos(x, y);

        if (action == "down")
            mouse_event(button switch { "right" => RightDown, "middle" => MiddleDown, _ => LeftDown }, 0, 0, 0, 0);
        else if (action == "up")
            mouse_event(button switch { "right" => RightUp, "middle" => MiddleUp, _ => LeftUp }, 0, 0, 0, 0);
        else if (action == "move")
            mouse_event(MouseMove, 0, 0, 0, 0);
    }
}