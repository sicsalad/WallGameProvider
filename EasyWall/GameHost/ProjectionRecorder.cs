using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace EasyWall.GameHost;

/// <summary>Records the actual pixels shown in a selected projection rectangle.
/// Screenshots need no external dependencies; MP4 recording requires ffmpeg.exe beside the application or on PATH.</summary>
public sealed class ProjectionRecorder : IDisposable
{
    private Process? _recording;
    public bool IsRecording => _recording is { HasExited: false };
    public static string OutputDirectory => Path.Combine(EasyWallPaths.IsInstalled ? EasyWallPaths.DataRoot : AppContext.BaseDirectory, "Captures");
    public static string CreateOutputPath(string extension)
    {
        Directory.CreateDirectory(OutputDirectory);
        return Path.Combine(OutputDirectory, $"EasyWall_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}" + extension);
    }

    public static string SaveScreenshot(PixelRect area, string? outputPath = null)
    {
        if (area.Width <= 0 || area.Height <= 0) throw new ArgumentException("Érvénytelen vetítési terület.");
        var file = outputPath ?? CreateOutputPath(".png");
        using var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(area.X, area.Y, 0, 0, new System.Drawing.Size(area.Width, area.Height));
        bitmap.Save(file, ImageFormat.Png);
        return file;
    }

    public string Start(PixelRect area, int fps = 20, string? outputPath = null)
    {
        if (IsRecording) throw new InvalidOperationException("Már folyik videófelvétel.");
        if (area.Width <= 0 || area.Height <= 0) throw new ArgumentException("Érvénytelen vetítési terület.");
        var file = outputPath ?? CreateOutputPath(".mp4");
        // gdigrab captures the visible desktop rectangle, including overlays.
        var args = $"-hide_banner -loglevel error -y -f gdigrab -framerate {fps} -offset_x {area.X} -offset_y {area.Y} -video_size {area.Width}x{area.Height} -i desktop -an -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -movflags +faststart \"{file}\"";
        var bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(File.Exists(bundled) ? bundled : "ffmpeg.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true
            }
        };
        try
        {
            if (!process.Start()) throw new InvalidOperationException("Az FFmpeg nem indult el.");
            _recording = process;
            return file;
        }
        catch
        {
            process.Dispose();
            throw new InvalidOperationException("A videófelvételhez telepítsd az FFmpeg-et, és tedd az ffmpeg.exe-t az EasyWall mappájába vagy a PATH-ba.");
        }
    }

    public async Task StopAsync()
    {
        var process = _recording;
        _recording = null;
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                await process.StandardInput.WriteLineAsync("q");
                await process.StandardInput.FlushAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); await process.WaitForExitAsync(); }
            }
        }
        finally { process.Dispose(); }
    }

    public void Dispose()
    {
        if (_recording is not null)
        {
            try { if (!_recording.HasExited) _recording.Kill(); }
            catch (InvalidOperationException) { }
            _recording.Dispose();
            _recording = null;
        }
    }
}
