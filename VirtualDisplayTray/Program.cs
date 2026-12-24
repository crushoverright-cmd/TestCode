namespace VirtualDisplayTray;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool restoreOnly = args.Length == 1 && args[0].Equals("--restore", StringComparison.OrdinalIgnoreCase);
        if (args.Length != 0 && !restoreOnly)
        {
            MessageBox.Show("Argumento no reconocido. Use --restore para intentar una restauración de emergencia.",
                "Virtual Display Tray",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(AppPaths.DataDirectory);
        AppLogger.Initialize(AppPaths.LogFile);

        using var mutex = new Mutex(true, @"Local\VirtualDisplayTray", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show("Virtual Display Tray ya está en ejecución.", "Virtual Display Tray",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            AppSettings settings = SettingsStore.Load();
            var displayService = new DisplaySessionService(settings);
            displayService.RecoverInterruptedSession();
            if (!restoreOnly)
                Application.Run(new TrayApplicationContext(settings, displayService));
        }
        catch (Exception ex)
        {
            AppLogger.Error("No se pudo iniciar la aplicación.", ex);
            MessageBox.Show($"No se pudo iniciar Virtual Display Tray.\n\n{ex.Message}",
                "Virtual Display Tray", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal static class AppPaths
{
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VirtualDisplayTray");
    public static string ConfigFile => Path.Combine(DataDirectory, "config.json");
    public static string StateFile => Path.Combine(DataDirectory, "session-state.json");
    public static string LogFile => Path.Combine(DataDirectory, "app.log");
    public static string DriverScript => Path.Combine(AppContext.BaseDirectory, "scripts", "Set-VirtualDisplay.ps1");
}
