using System.Text.Json;
using System.Diagnostics;

namespace VirtualDisplayTray;

internal sealed class AppSettings
{
    public AppSettings() { }

    public string VirtualDisplayNameMatch { get; set; } = "Virtual Display";
    public string PnpInstanceId { get; set; } = "";
    public bool DisableDeviceWhenStopped { get; set; } = true;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int RefreshRate { get; set; } = 60;
    public string SteamPath { get; set; } = "";
    public bool LaunchSteamOnStart { get; set; }
    public bool LaunchBigPicture { get; set; } = true;
}

internal static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        if (!File.Exists(AppPaths.ConfigFile))
        {
            string example = Path.Combine(AppContext.BaseDirectory, "config.example.json");
            if (File.Exists(example))
                File.Copy(example, AppPaths.ConfigFile);
            else
                File.WriteAllText(AppPaths.ConfigFile, JsonSerializer.Serialize(new AppSettings(), JsonOptions));
        }

        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.ConfigFile))
            ?? throw new InvalidDataException("config.json está vacío o no contiene una configuración válida.");
        Validate(settings);
        return settings;
    }

    private static void Validate(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.VirtualDisplayNameMatch))
            throw new InvalidDataException("VirtualDisplayNameMatch no puede estar vacío.");
        if (settings.Width is < 640 or > 16384 || settings.Height is < 480 or > 16384)
            throw new InvalidDataException("La resolución configurada no es válida.");
        if (settings.RefreshRate is < 0 or > 1000)
            throw new InvalidDataException("RefreshRate debe ser 0 (no cambiar) o una tasa válida.");
    }
}

internal static class AppLogger
{
    private static string? _path;
    private static readonly object Sync = new();

    public static void Initialize(string path) => _path = path;
    public static void Info(string message) => Write("INFO", message, null);
    public static void Error(string message, Exception exception) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        string line = $"{DateTimeOffset.Now:O} [{level}] {message}" +
                      (exception is null ? "" : Environment.NewLine + exception);
        lock (Sync)
        {
            try
            {
                if (_path is not null)
                    File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch
            {
                Debug.WriteLine(line);
            }
        }
    }
}
