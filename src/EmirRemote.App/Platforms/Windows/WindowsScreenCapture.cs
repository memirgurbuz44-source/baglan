using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.CopyPixelOperation;

namespace EmirRemote.App.Platforms.Windows;

internal static class WindowsScreenCapture
{
    private static CancellationTokenSource? _captureCts;
    public static bool IsRunning => _captureCts is { IsCancellationRequested: false };

    public static void Start(Func<string, int, int, Task> sendFrame)
    {
        Stop();
        _captureCts = new CancellationTokenSource();
        _ = CaptureLoopAsync(sendFrame, _captureCts.Token);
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
                var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                    ?? new Rectangle(0, 0, 1280, 720);
                var width = Math.Clamp(bounds.Width, 1, 1920);
                var height = Math.Max(1, (int)Math.Round(bounds.Height * (width / (double)Math.Max(1, bounds.Width))));
                using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new Size(width, height),
                        CopyPixelOperation.SourceCopy);
                }
                using var stream = new MemoryStream();
                var encoder = ImageCodecInfo.GetImageEncoders().First(x => x.FormatID == ImageFormat.Jpeg.Guid);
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
            try { await Task.Delay(200, token); }
            catch (OperationCanceledException) { break; }
        }
    }
}