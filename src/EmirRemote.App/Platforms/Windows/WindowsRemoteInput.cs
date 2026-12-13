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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScan(char character);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, nuint extraInfo);

    private const uint KeyUp = 0x0002;
    private const byte VkShift = 0x10;

    public static void SendKey(string key, string action)
    {
        var upper = key.ToUpperInvariant();
        var needsShift = false;
        int virtualKey;
        if (key.Length == 1 && char.IsLetter(key[0]))
        {
            var mapped = VkKeyScan(key[0]);
            if (mapped == -1) return;
            virtualKey = mapped & 0xff;
            needsShift = (mapped & 0x0100) != 0;
        }
        else
        {
            virtualKey = upper switch
            {
                "ENTER" => 0x0D, "ESCAPE" => 0x1B, "BACKSPACE" => 0x08, "TAB" => 0x09,
                "SPACE" => 0x20, "ARROWUP" => 0x26, "ARROWDOWN" => 0x28,
                "ARROWLEFT" => 0x25, "ARROWRIGHT" => 0x27, "SHIFT" => 0x10,
                "CTRL" => 0x11, "ALT" => 0x12,
                _ when key.Length == 1 && char.IsDigit(key[0]) => key[0],
                _ => 0
            };
        }
        if (virtualKey == 0) return;
        if (needsShift && action == "down") keybd_event(VkShift, 0, 0, 0);
        keybd_event((byte)virtualKey, 0, action == "up" ? KeyUp : 0, 0);
        if (needsShift && action == "up") keybd_event(VkShift, 0, KeyUp, 0);
    }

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