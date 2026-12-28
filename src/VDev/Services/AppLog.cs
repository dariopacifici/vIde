using VDev.Core;

namespace VDev.Services;

/// <summary>Log minimale su file in ~/.cache/vdev/vdev.log. Non solleva mai eccezioni.</summary>
public static class AppLog
{
    private static readonly object Sync = new();
    private static string _path = Path.Combine(ConfigService.GetDefaultCacheDirectory(), "vdev.log");

    public static string LogPath => _path;

    public static void Initialize(string path)
    {
        _path = path;
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch
        {
            // ignorato: il log è best effort
        }
    }

    public static void Write(string message, Exception? exception = null)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}";
            if (exception is not null)
            {
                line += Environment.NewLine + exception;
            }

            lock (Sync)
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.AppendAllText(_path, line + Environment.NewLine);
            }
        }
        catch
        {
            // ignorato
        }
    }
}
