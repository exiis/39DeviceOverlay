using System.IO;
using System.Text;

namespace DeviceOverlay.Services;

/// <summary>Append-only log in %APPDATA%\DeviceOverlay\overlay.log, reset when it passes 1 MB.</summary>
internal sealed class FileLogger
{
    private const long MaxBytes = 1024 * 1024;
    private readonly object _gate = new();

    public FileLogger(string path)
    {
        FilePath = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    }

    public string FilePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DeviceOverlay",
        "overlay.log");

    public void Info(string message) => Write("INFO", message);

    public void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxBytes)
                {
                    File.Delete(FilePath);
                }

                File.AppendAllText(FilePath, line, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the overlay down; report to the debugger and retry on the next write.
                System.Diagnostics.Trace.TraceError($"FileLogger could not write '{FilePath}': {ex.Message}. Line: {line}");
            }
        }
    }
}
