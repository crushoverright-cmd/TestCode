using System.Diagnostics;
using Microsoft.Win32;

namespace VirtualDisplayTray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly AppSettings _settings;
    private readonly DisplaySessionService _displayService;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _statusItem;
    private bool _busy;

    public TrayApplicationContext(AppSettings settings, DisplaySessionService displayService)
    {
        _settings = settings;
        _displayService = displayService;
        var menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Iniciar sesión remota (Monitor Virtual)", null, async (_, _) => await StartSessionAsync());
        menu.Items.Add("Detener sesión remota", null, async (_, _) => await StopSessionAsync());
        menu.Items.Add("Ajustes", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => ExitApplication());
        menu.Opening += (_, _) => UpdateMenuState(menu);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Virtual Display Tray",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += async (_, _) =>
        {
            if (_displayService.IsActive)
                await StopSessionAsync();
            else
                await StartSessionAsync();
        };

        Application.ApplicationExit += (_, _) => _displayService.EmergencyRestore();
        SystemEvents.SessionEnding += (_, _) => _displayService.EmergencyRestore();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _displayService.EmergencyRestore();
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                AppLogger.Error("Excepción no controlada.", ex);
            _displayService.EmergencyRestore();
        };
    }

    private async Task StartSessionAsync()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await _displayService.StartAsync();
            _notifyIcon.ShowBalloonTip(2500, "Sesión remota activa", "El display virtual está configurado como principal.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            AppLogger.Error("No se pudo iniciar la sesión remota.", ex);
            MessageBox.Show(ex.Message, "No se pudo iniciar la sesión", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task StopSessionAsync()
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await Task.Run(_displayService.Stop);
            _notifyIcon.ShowBalloonTip(2500, "Sesión remota detenida", "Se restauró la configuración de pantallas guardada.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            AppLogger.Error("No se pudo detener correctamente la sesión remota.", ex);
            MessageBox.Show($"{ex.Message}\n\nEl archivo de recuperación se conserva en:\n{AppPaths.StateFile}",
                "Error al restaurar la pantalla", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
        }
    }

    private void OpenSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe", AppPaths.ConfigFile) { UseShellExecute = true });
            MessageBox.Show("Edita config.json y reinicia la aplicación para aplicar los cambios.",
                "Ajustes", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppLogger.Error("No se pudo abrir config.json.", ex);
            MessageBox.Show(ex.Message, "No se pudo abrir Ajustes", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UpdateMenuState(ContextMenuStrip menu)
    {
        bool active = _displayService.IsActive;
        _statusItem.Text = _busy ? "Estado: trabajando..." : active ? "Estado: sesión activa" : "Estado: inactiva";
        _statusItem.Enabled = false;
        menu.Items[2].Enabled = !_busy && !active;
        menu.Items[3].Enabled = !_busy && active;
        menu.Items[4].Enabled = !_busy;
        menu.Items[6].Enabled = !_busy;
    }

    private void ExitApplication()
    {
        if (_busy)
            return;
        if (_displayService.IsActive)
        {
            DialogResult result = MessageBox.Show("Hay una sesión activa. ¿Restaurar las pantallas y salir?",
                "Salir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes)
                return;
            try
            {
                _displayService.Stop();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Error al restaurar al salir.", ex);
                MessageBox.Show($"No se cerrará la aplicación para permitir otro intento de restauración.\n\n{ex.Message}",
                    "Error al restaurar", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ExitThread();
    }
}
