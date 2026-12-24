# Informe de revisión de seguridad: VirtualDisplayTray

**Alcance:** `VirtualDisplayTray` (estado del árbol de trabajo revisado el 24 de diciembre de 2026).

**Resultado:** se identificaron los riesgos y recomendaciones siguientes. Este informe no modifica ni corrige el código.

| # | Severidad | Archivo | Líneas | Hallazgo | Confianza |
|---|---|---|---|---|---|
| 1 | Alta | `VirtualDisplayTray/PnpDeviceController.cs` | 36-53 | El script llamado con `runas` se carga desde el directorio de la aplicación sin verificar firma o integridad. Si ese directorio permite escritura a usuarios no confiables, pueden sustituir el script antes de la elevación. | 8/10 |
| 2 | Media | `VirtualDisplayTray/scripts/Set-VirtualDisplay.ps1` | 14-32 | No hay una comprobación explícita de que el resultado contenga exactamente un dispositivo cuyo `InstanceId` coincida exactamente con el argumento. Antes de cambiar el estado, debe comprobarse existencia, unicidad e igualdad ordinal del identificador devuelto. | 9/10 |
| 3 | Media | `VirtualDisplayTray/PnpDeviceController.cs` | 56-60 | Tras la llamada elevada se acepta el código de salida, pero no se vuelve a consultar y validar el estado efectivo del dispositivo. | 8/10 |
| 4 | Media | `VirtualDisplayTray/DisplaySessionService.cs` | 140-180 | La restauración aplica los modos secuencialmente; puede quedar parcial si falla un monitor. En ese caso conserva el archivo de sesión y no continúa con la restauración PnP dentro de ese intento. | 8/10 |
| 5 | Media | `VirtualDisplayTray/DisplaySessionService.cs` | 206-214 | `DISP_CHANGE_RESTART` se trata como error. Debe conservarse y mostrarse como estado que requiere reinicio, sin asumir que el cambio no tuvo efecto. | 7/10 |
| 6 | Media | `VirtualDisplayTray/Program.cs` | 48-53 | Estado y logs usan `%LocalAppData%`; al ejecutar `--restore` bajo otra cuenta por UAC, esa cuenta puede resolver otra carpeta y no encontrar la sesión original. Se recomienda una ubicación compartida y protegida, o pasar explícitamente la ruta de estado de la sesión. | 9/10 |
| 7 | Baja | `VirtualDisplayTray/DisplayNative.cs` | 67-76 | Las declaraciones P/Invoke incluyen `SetLastError=true`, pero no se registra contexto Win32 adicional cuando fallan las enumeraciones. `ChangeDisplaySettingsEx` ya devuelve códigos `DISP_CHANGE_*`; su valor de retorno debe seguir siendo la fuente principal para ese método. | 8/10 |

## Recomendaciones

1. Instalar la aplicación y su script en una carpeta protegida por ACL de administrador, o sustituir el script elevado por un helper firmado y verificar su integridad antes de ejecutarlo.
2. En PowerShell, enumerar dispositivos de clase Display, filtrar por igualdad exacta del `InstanceId` y exigir exactamente un resultado. Revisar el estado inicial esperado y volver a consultarlo después de habilitar o deshabilitar.
3. Guardar la sesión antes de cualquier cambio; restaurar primero el monitor físico principal, conservar el estado si algún modo falla y no deshabilitar el adaptador virtual hasta confirmar la restauración principal.
4. Tratar `DISP_CHANGE_RESTART` como operación pendiente de reinicio y documentar recuperación si Windows cambia los índices o no vuelve a enumerar un display.
5. Usar una ruta de estado determinista accesible de forma segura bajo el mismo contexto de usuario/elevación; comprobar y registrar los códigos de retorno y el estado de pantalla antes y después de cada operación.

## Verificación y límites

El proyecto había compilado en configuración Release para `net8.0-windows` sin errores ni warnings en el entorno disponible. La manipulación real de monitores, los códigos de retorno del driver, UAC, el estado PnP y la recuperación ante pantalla negra no se han probado en un equipo Windows 10 físico. El directorio actual del proyecto contiene cambios de código no incluidos en este commit.
