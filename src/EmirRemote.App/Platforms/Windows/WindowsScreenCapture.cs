using System.Drawing;
using System.Drawing.Imaging;

namespace EmirRemote.App.Platforms.Windows;

internal static class WindowsScreenCapture
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    private static CancellationTokenSource? _captureCts;
    public static bool IsRunning => _captureCts is { IsCancellationRequested: false };

    public static void Start(Func<string, int, int, Task> sendFrame)
    {
        Stop();
        var cts = new CancellationTokenSource();
        _captureCts = cts;
        _ = Task.Run(() => CaptureLoopAsync(sendFrame, cts.Token));
    }

    public static void Stop()
    {
        var old = Interlocked.Exchange(ref _captureCts, null);
        if (old is null) return;
        try { old.Cancel(); } catch { }
        old.Dispose();
    }

    private static async Task CaptureLoopAsync(Func<string, int, int, Task> sendFrame, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var screenWidth = Math.Max(1, GetSystemMetrics(0));
                var screenHeight = Math.Max(1, GetSystemMetrics(1));
                var width = Math.Min(screenWidth, 1280);
                var height = Math.Max(1, (int)Math.Round(screenHeight * (width / (double)screenWidth)));
                using var fullBitmap = new Bitmap(screenWidth, screenHeight, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(fullBitmap))
                {
                    graphics.CopyFromScreen(0, 0, 0, 0,
                        new System.Drawing.Size(screenWidth, screenHeight), CopyPixelOperation.SourceCopy);
                }
                using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                using (var scaledGraphics = Graphics.FromImage(bitmap))
                    scaledGraphics.DrawImage(fullBitmap, 0, 0, width, height);
                using var stream = new MemoryStream();
                var encoder = ImageCodecInfo.GetImageEncoders().First(x => x.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                using var parameters = new EncoderParameters(1);
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, 55L);
                bitmap.Save(stream, encoder, parameters);
                await sendFrame(Convert.ToBase64String(stream.ToArray()), width, height);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Emir Remote screen capture: " + ex);
            }
            try { await Task.Delay(16, token); }
            catch (OperationCanceledException) { break; }
        }
    }
}