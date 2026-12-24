# Virtual Display Tray

Aplicación ligera para Windows 10/11 (.NET 8, WinForms) que reside en el área de notificación. Guarda la configuración de los monitores, pone un display virtual como principal mientras dura la sesión y restaura la disposición anterior al detenerla.

## Instalar un controlador de monitor virtual

Recomendado: [Virtual Display Driver de VirtualDrivers](https://github.com/VirtualDrivers/Virtual-Display-Driver), mantenido por MikeTheTech. Tiene paquetes firmados para Windows 10/11:

1. Descarga el paquete o la aplicación de control desde [la última versión oficial](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/latest). No uses mirrors ni paquetes de drivers de terceros.
2. Sigue el [inicio rápido/manual de instalación oficial](https://github.com/VirtualDrivers/Virtual-Display-Driver#quick-start). La instalación requiere aceptar el aviso de administrador de Windows.
3. En Windows, abre **Configuración → Sistema → Pantalla** y confirma que aparece el monitor virtual. Anota el nombre mostrado por el controlador.
4. Para la opción de habilitar/deshabilitar desde esta app, localiza el `InstanceId` exacto del dispositivo de clase Display desde PowerShell:

   ```powershell
   Get-PnpDevice -Class Display | Format-Table Status, FriendlyName, InstanceId -AutoSize
   ```

   No se necesita `devcon`. La app usa `Enable-PnpDevice`/`Disable-PnpDevice` con ese ID exacto y solicita UAC para cambiar el dispositivo. Si el driver ya administra sus monitores por su propia app, deja `PnpInstanceId` vacío y gestiona su disponibilidad allí.

No recomendamos `IddSampleDriver` para una instalación diaria: es un ejemplo de desarrollo y puede requerir compilar/firmar el driver. No actives el modo de prueba de Windows para instalar un paquete sin firmar.

## Compilar y ejecutar

Necesitas Windows y el SDK de .NET 8:

```powershell
dotnet build .\VirtualDisplayTray\VirtualDisplayTray.csproj -c Release
dotnet run --project .\VirtualDisplayTray\VirtualDisplayTray.csproj
```

La app crea `%LocalAppData%\VirtualDisplayTray\config.json` al primer inicio y escribe el registro en `app.log`. Ajusta el archivo desde **Ajustes**, cierra y vuelve a abrir la app para que cargue los cambios. Para publicar una carpeta autónoma que use el runtime instalado:

```powershell
dotnet publish .\VirtualDisplayTray\VirtualDisplayTray.csproj -c Release -r win-x64 --self-contained false
```

## Configuración

`VirtualDisplayTray/config.example.json` es la plantilla:

```json
{
  "VirtualDisplayNameMatch": "Virtual Display",
  "PnpInstanceId": "",
  "DisableDeviceWhenStopped": true,
  "Width": 1920,
  "Height": 1080,
  "RefreshRate": 60,
  "SteamPath": "C:\\Program Files (x86)\\Steam\\steam.exe",
  "LaunchSteamOnStart": false,
  "LaunchBigPicture": true
}
```

- `VirtualDisplayNameMatch`: texto que debe coincidir con el nombre/descripcion de un monitor virtual activo.
- `PnpInstanceId`: ID exacto obtenido con el comando anterior. Vacío desactiva el control PnP.
- `DisableDeviceWhenStopped`: `true` (predeterminado) deshabilita el dispositivo PnP al detener una sesión confirmada; `false` restaura el estado PnP original. Requiere `PnpInstanceId` y mostrará UAC.
- `RefreshRate: 0` deja la frecuencia que ya tenga el driver.
- `LaunchSteamOnStart` inicia Steam con `-silent` y, si está activado, `-gamepadui`.

## Funcionamiento y límites importantes

El inicio guarda las coordenadas, resolución, orientación y frecuencia de los displays activos; valida el modo solicitado y aplica resolución + monitor principal con `EnumDisplayDevices`, `EnumDisplaySettingsEx` y `ChangeDisplaySettingsEx`. El monitor físico queda conectado al escritorio como secundario. La app no puede obligar a todos los juegos a elegir ese display: configura el monitor principal de Windows antes de iniciar Steam, pero algunos juegos pueden recordar su propia pantalla o ignorar la pantalla principal. Configura también Sunshine para capturar el display virtual y verifica la selección en el cliente Moonlight.

El control de Sunshine/Moonlight es manual desde el menú; no se intenta inferir una sesión de red. Para audio, usa el dispositivo de audio/streaming proporcionado por Sunshine o Steam Link y selecciónalo en su configuración. Windows no ofrece una API pública y soportada para cambiar el dispositivo de salida predeterminado; por eso esta app no invoca interfaces COM no documentadas ni instala drivers de audio.

La app intenta restaurar durante un cierre ordenado y ante excepciones, y conserva `session-state.json` para recuperar el estado al siguiente inicio. Si la app se mata a la fuerza o Windows se bloquea, ejecuta la app de nuevo o invoca:

```powershell
& "C:\ruta\publicada\VirtualDisplayTray.exe" --restore
```

`--restore` vuelve a aplicar el estado guardado y termina sin abrir el icono de bandeja. La restauración automática no puede ejecutarse si el equipo pierde energía, Windows deja de responder o el archivo de estado no está disponible; no es una garantía contra fallos del sistema/driver. Guarda el trabajo antes de probar cambios de pantalla y mantén disponible una forma de acceder al equipo localmente.
