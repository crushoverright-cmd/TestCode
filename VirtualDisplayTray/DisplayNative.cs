using System.Runtime.InteropServices;
using System.Text;

namespace VirtualDisplayTray;

internal static class DisplayNative
{
    internal const int EnumCurrentSettings = -1;
    internal const int DisplayDeviceAttachedToDesktop = 0x00000001;
    internal const int CdsUpdateRegistry = 0x00000001;
    internal const int CdsSetPrimary = 0x00000010;
    internal const int CdsTest = 0x00000002;
    internal const int DispChangeSuccessful = 0;
    internal const int DmPosition = 0x00000020;
    internal const int DmDisplayOrientation = 0x00000080;
    internal const int DmPelsWidth = 0x00080000;
    internal const int DmPelsHeight = 0x00100000;
    internal const int DmDisplayFrequency = 0x00400000;
    internal const int DmModeFields = DmPosition | DmDisplayOrientation | DmPelsWidth | DmPelsHeight | DmDisplayFrequency;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayDevice
    {
        internal int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceString;
        internal int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string dmDeviceName;
        internal short dmSpecVersion;
        internal short dmDriverVersion;
        internal short dmSize;
        internal short dmDriverExtra;
        internal int dmFields;
        internal int dmPositionX;
        internal int dmPositionY;
        internal int dmDisplayOrientation;
        internal int dmDisplayFixedOutput;
        internal short dmColor;
        internal short dmDuplex;
        internal short dmYResolution;
        internal short dmTTOption;
        internal short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string dmFormName;
        internal short dmLogPixels;
        internal int dmBitsPerPel;
        internal int dmPelsWidth;
        internal int dmPelsHeight;
        internal int dmDisplayFlags;
        internal int dmDisplayFrequency;
        internal int dmICMMethod;
        internal int dmICMIntent;
        internal int dmMediaType;
        internal int dmDitherType;
        internal int dmReserved1;
        internal int dmReserved2;
        internal int dmPanningWidth;
        internal int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayDevices(string? device, uint deviceNumber, ref DisplayDevice displayDevice, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplaySettingsEx(string deviceName, int modeNum, ref DevMode devMode, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int ChangeDisplaySettingsEx(string deviceName, ref DevMode devMode, IntPtr hwnd, uint flags, IntPtr lParam);

    internal static DevMode NewDevMode()
    {
        var mode = new DevMode
        {
            dmDeviceName = new string('\0', 32),
            dmFormName = new string('\0', 32),
            dmSize = (short)Marshal.SizeOf<DevMode>()
        };
        return mode;
    }
}
