using System.Diagnostics;
using System.Text.Json;

namespace VirtualDisplayTray;

internal sealed class DisplaySessionService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly AppSettings _settings;
    private readonly PnpDeviceController _pnp = new();

    public DisplaySessionService(AppSettings settings) => _settings = settings;

    public bool IsActive => File.Exists(AppPaths.StateFile);

    public async Task StartAsync()
    {
        if (IsActive)
            throw new InvalidOperationException("Ya hay una sesión activa o pendiente de restauración.");

        bool? deviceWasEnabled = null;
        bool sessionCommitted = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(_settings.PnpInstanceId))
                deviceWasEnabled = _pnp.CheckInstalled(_settings.PnpInstanceId);

            var session = new DisplaySession
            {
                StartedAt = DateTimeOffset.Now,
                PnpInstanceId = _settings.PnpInstanceId,
                VirtualDisplayDeviceName = "",
                DeviceWasEnabled = deviceWasEnabled,
                DisableDeviceWhenStopped = _settings.DisableDeviceWhenStopped
            };
            WriteState(session);

            if (deviceWasEnabled.HasValue && !deviceWasEnabled.Value)
                _pnp.SetEnabled(_settings.PnpInstanceId, enabled: true);

            DisplayInfo? virtualDisplay = null;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                virtualDisplay = EnumerateAttachedDisplays()
                    .FirstOrDefault(d => d.DeviceString.Contains(_settings.VirtualDisplayNameMatch, StringComparison.OrdinalIgnoreCase)
                                         || d.DeviceName.Contains(_settings.VirtualDisplayNameMatch, StringComparison.OrdinalIgnoreCase));
                if (virtualDisplay is not null)
                    break;
                await Task.Delay(500);
            }

            if (virtualDisplay is null)
                throw new InvalidOperationException($"No se encontró un display activo que coincida con '{_settings.VirtualDisplayNameMatch}'. " +
                    "Comprueba el nombre configurado y que el controlador virtual esté habilitado.");

            var snapshots = EnumerateAttachedDisplays().Select(SnapshotDisplay).ToArray();
            if (snapshots.Length == 0 || snapshots.All(s => !s.IsPrimary))
                throw new InvalidOperationException("Windows no devolvió una configuración de pantalla activa que se pueda guardar.");

            session.Displays = snapshots;
            session.VirtualDisplayDeviceName = virtualDisplay.DeviceName;
            WriteState(session);

            SetVirtualDisplayPrimary(virtualDisplay.DeviceName);
            session.DisplaySessionStarted = true;
            WriteState(session);
            sessionCommitted = true;
            AppLogger.Info($"Display virtual {virtualDisplay.DeviceName} establecido como principal.");

            if (_settings.LaunchSteamOnStart)
            {
                try
                {
                    LaunchSteam();
                }
                catch (Exception ex)
                {
                    AppLogger.Error("La pantalla virtual está activa, pero no se pudo iniciar Steam.", ex);
                    throw new InvalidOperationException($"La pantalla virtual está activa, pero Steam no se pudo iniciar: {ex.Message}", ex);
                }
            }
        }
        catch (Exception startError)
        {
            if (!sessionCommitted && IsActive)
            {
                try
                {
                    RestoreFromState();
                }
                catch (Exception restoreError)
                {
                    throw new AggregateException(
                        "No se pudo iniciar la sesión y tampoco completar su restauración. Se conserva el estado para reintentar.",
                        startError, restoreError);
                }
            }
            throw;
        }
    }

    public void Stop()
    {
        if (!IsActive)
            return;

        RestoreFromState();
    }

    public void RecoverInterruptedSession()
    {
        if (!IsActive)
            return;

        AppLogger.Info("Se detectó una sesión anterior sin cerrar; restaurando la configuración guardada.");
        RestoreFromState();
    }

    public void EmergencyRestore()
    {
        if (!IsActive)
            return;
        try
        {
            RestoreFromState(restorePnp: false, clearState: false);
            AppLogger.Info("Restauración de emergencia completada.");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Falló la restauración de emergencia. Se conservará session-state.json para reintentar al próximo inicio.", ex);
        }
    }

    private void RestoreFromState(bool restorePnp = true, bool clearState = true)
    {
        DisplaySession session = JsonSerializer.Deserialize<DisplaySession>(File.ReadAllText(AppPaths.StateFile))
            ?? throw new InvalidDataException("El archivo de recuperación de sesión no es válido.");

        var failures = new List<string>();
        foreach (DisplaySnapshot snapshot in session.Displays.OrderBy(s => s.IsPrimary))
        {
            var mode = DisplayNative.NewDevMode();
            if (!DisplayNative.EnumDisplaySettingsEx(snapshot.DeviceName, DisplayNative.EnumCurrentSettings, ref mode, 0))
            {
                if (!snapshot.DeviceName.Equals(session.VirtualDisplayDeviceName, StringComparison.OrdinalIgnoreCase))
                    failures.Add($"{snapshot.DeviceName}: Windows no expone el modo actual.");
                continue;
            }

            mode.dmPositionX = snapshot.X;
            mode.dmPositionY = snapshot.Y;
            mode.dmPelsWidth = snapshot.Width;
            mode.dmPelsHeight = snapshot.Height;
            mode.dmDisplayOrientation = snapshot.Orientation;
            mode.dmFields |= DisplayNative.DmPosition | DisplayNative.DmPelsWidth |
                             DisplayNative.DmPelsHeight | DisplayNative.DmDisplayOrientation;
            if (snapshot.RefreshRate > 0)
            {
                mode.dmDisplayFrequency = snapshot.RefreshRate;
                mode.dmFields |= DisplayNative.DmDisplayFrequency;
            }

            uint flags = DisplayNative.CdsUpdateRegistry | (snapshot.IsPrimary ? (uint)DisplayNative.CdsSetPrimary : 0u);
            int result = DisplayNative.ChangeDisplaySettingsEx(snapshot.DeviceName, ref mode, IntPtr.Zero, flags, IntPtr.Zero);
            if (result != DisplayNative.DispChangeSuccessful)
                failures.Add($"{snapshot.DeviceName}: {DisplayChangeResult(result)}");
        }

        if (failures.Count > 0)
            throw new InvalidOperationException("No se pudieron restaurar todos los displays: " + string.Join("; ", failures));

        if (restorePnp && !string.IsNullOrWhiteSpace(session.PnpInstanceId) && session.DeviceWasEnabled.HasValue)
        {
            bool shouldBeEnabled = !(session.DisplaySessionStarted && session.DisableDeviceWhenStopped)
                                   && session.DeviceWasEnabled.Value;
            bool isEnabled = _pnp.CheckInstalled(session.PnpInstanceId);
            if (isEnabled != shouldBeEnabled)
                _pnp.SetEnabled(session.PnpInstanceId, shouldBeEnabled);
        }

        if (clearState)
            File.Delete(AppPaths.StateFile);
        AppLogger.Info(clearState
            ? "Configuración de pantallas restaurada."
            : "Configuración de pantallas restaurada; se conserva el estado para completar la recuperación PnP en el próximo inicio.");
    }

    private void SetVirtualDisplayPrimary(string deviceName)
    {
        var mode = DisplayNative.NewDevMode();
        if (!DisplayNative.EnumDisplaySettingsEx(deviceName, DisplayNative.EnumCurrentSettings, ref mode, 0))
            throw new InvalidOperationException($"No se pudo leer el modo actual de {deviceName}.");

        mode.dmPositionX = 0;
        mode.dmPositionY = 0;
        mode.dmPelsWidth = _settings.Width;
        mode.dmPelsHeight = _settings.Height;
        mode.dmFields |= DisplayNative.DmPosition | DisplayNative.DmPelsWidth | DisplayNative.DmPelsHeight;
        if (_settings.RefreshRate > 0)
        {
            mode.dmDisplayFrequency = _settings.RefreshRate;
            mode.dmFields |= DisplayNative.DmDisplayFrequency;
        }

        int test = DisplayNative.ChangeDisplaySettingsEx(deviceName, ref mode, IntPtr.Zero,
            DisplayNative.CdsTest | DisplayNative.CdsSetPrimary, IntPtr.Zero);
        if (test != DisplayNative.DispChangeSuccessful)
            throw new InvalidOperationException($"Windows rechazó la resolución o el cambio de pantalla principal: {DisplayChangeResult(test)}");

        int result = DisplayNative.ChangeDisplaySettingsEx(deviceName, ref mode, IntPtr.Zero,
            DisplayNative.CdsUpdateRegistry | DisplayNative.CdsSetPrimary, IntPtr.Zero);
        if (result != DisplayNative.DispChangeSuccessful)
            throw new InvalidOperationException($"No se pudo activar el display virtual: {DisplayChangeResult(result)}");
    }

    private static DisplaySnapshot SnapshotDisplay(DisplayInfo display)
    {
        var mode = DisplayNative.NewDevMode();
        if (!DisplayNative.EnumDisplaySettingsEx(display.DeviceName, DisplayNative.EnumCurrentSettings, ref mode, 0))
            throw new InvalidOperationException($"No se pudo guardar el modo actual de {display.DeviceName}.");
        return new DisplaySnapshot
        {
            DeviceName = display.DeviceName,
            X = mode.dmPositionX,
            Y = mode.dmPositionY,
            Width = mode.dmPelsWidth,
            Height = mode.dmPelsHeight,
            RefreshRate = mode.dmDisplayFrequency,
            Orientation = mode.dmDisplayOrientation,
            IsPrimary = mode.dmPositionX == 0 && mode.dmPositionY == 0
        };
    }

    private static List<DisplayInfo> EnumerateAttachedDisplays()
    {
        var displays = new List<DisplayInfo>();
        for (uint index = 0; index < 32; index++)
        {
            var device = new DisplayNative.DisplayDevice
            {
                cb = System.Runtime.InteropServices.Marshal.SizeOf<DisplayNative.DisplayDevice>(),
                DeviceName = "",
                DeviceString = "",
                DeviceId = "",
                DeviceKey = ""
            };
            if (!DisplayNative.EnumDisplayDevices(null, index, ref device, 0))
                break;
            if ((device.StateFlags & DisplayNative.DisplayDeviceAttachedToDesktop) != 0)
                displays.Add(new DisplayInfo(device.DeviceName, device.DeviceString));
        }
        return displays;
    }

    private static void WriteState(DisplaySession session)
    {
        string temporary = AppPaths.StateFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(session, JsonOptions));
        File.Move(temporary, AppPaths.StateFile, overwrite: true);
    }

    private void LaunchSteam()
    {
        if (string.IsNullOrWhiteSpace(_settings.SteamPath) || !File.Exists(_settings.SteamPath))
            throw new FileNotFoundException("Configura la ruta completa a Steam en config.json.", _settings.SteamPath);

        var startInfo = new ProcessStartInfo(_settings.SteamPath) { UseShellExecute = true };
        startInfo.ArgumentList.Add("-silent");
        if (_settings.LaunchBigPicture)
            startInfo.ArgumentList.Add("-gamepadui");
        if (Process.Start(startInfo) is null)
            throw new InvalidOperationException("Windows no pudo crear el proceso de Steam.");
    }

    private static string DisplayChangeResult(int result) => result switch
    {
        1 => "se requiere reiniciar Windows (DISP_CHANGE_RESTART)",
        -1 => "el controlador rechazó la configuración (DISP_CHANGE_FAILED)",
        -2 => "modo de pantalla no válido (DISP_CHANGE_BADMODE)",
        -3 => "Windows no pudo actualizar la configuración del display (DISP_CHANGE_NOTUPDATED)",
        -4 => "flags inválidos (DISP_CHANGE_BADFLAGS)",
        -5 => "parámetros inválidos (DISP_CHANGE_BADPARAM)",
        _ => $"código de Windows {result}"
    };

    private sealed class DisplaySession
    {
        public DisplaySession() { }

        public DateTimeOffset StartedAt { get; set; }
        public DisplaySnapshot[] Displays { get; set; } = [];
        public string PnpInstanceId { get; set; } = "";
        public string VirtualDisplayDeviceName { get; set; } = "";
        public bool? DeviceWasEnabled { get; set; }
        public bool DisableDeviceWhenStopped { get; set; }
        public bool DisplaySessionStarted { get; set; }
    }

    private sealed class DisplaySnapshot
    {
        public DisplaySnapshot() { }

        public string DeviceName { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int RefreshRate { get; set; }
        public int Orientation { get; set; }
        public bool IsPrimary { get; set; }
    }

    private sealed record DisplayInfo(string DeviceName, string DeviceString);
}
