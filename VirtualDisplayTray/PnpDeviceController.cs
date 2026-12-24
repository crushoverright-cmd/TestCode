using System.Diagnostics;
using System.ComponentModel;

namespace VirtualDisplayTray;

internal sealed class PnpDeviceController
{
    public bool CheckInstalled(string instanceId)
    {
        ProcessResult result = RunScript("Status", instanceId, elevated: false);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"No se encontró el dispositivo PnP '{instanceId}'. {result.Output}".Trim());
        return result.Output.Trim().Equals("Enabled", StringComparison.OrdinalIgnoreCase);
    }

    public void SetEnabled(string instanceId, bool enabled)
    {
        try
        {
            ProcessResult result = RunScript(enabled ? "Enable" : "Disable", instanceId, elevated: true);
            if (result.ExitCode != 0)
                throw new InvalidOperationException($"PowerShell no pudo {(enabled ? "habilitar" : "deshabilitar")} el dispositivo: {result.Output}".Trim());
            AppLogger.Info($"Dispositivo PnP {(enabled ? "habilitado" : "deshabilitado")}: {instanceId}");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("Se canceló la solicitud de elevación de Windows; no se modificó el dispositivo.", ex);
        }
    }

    private static ProcessResult RunScript(string action, string instanceId, bool elevated)
    {
        if (!File.Exists(AppPaths.DriverScript))
            throw new FileNotFoundException("No se encuentra el script de control PnP junto a la aplicación.", AppPaths.DriverScript);

        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = elevated,
            Verb = elevated ? "runas" : "",
            CreateNoWindow = !elevated,
            RedirectStandardOutput = !elevated,
            RedirectStandardError = !elevated,
            WindowStyle = elevated ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("RemoteSigned");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(AppPaths.DriverScript);
        start.ArgumentList.Add("-Action");
        start.ArgumentList.Add(action);
        start.ArgumentList.Add("-InstanceId");
        start.ArgumentList.Add(instanceId);

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("No se pudo iniciar PowerShell.");
        if (elevated)
        {
            process.WaitForExit();
            return new ProcessResult(process.ExitCode, "");
        }

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return new ProcessResult(process.ExitCode, string.Join(" ", new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }

    private sealed record ProcessResult(int ExitCode, string Output);
}
