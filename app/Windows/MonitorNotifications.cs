using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DisPreset.Windows;

internal sealed class MonitorNotifications : IDisposable
{
    private const int DeviceChangeMessage = 0x0219;
    private const int DeviceArrival = 0x8000;
    private const int DeviceRemovalComplete = 0x8004;
    private const int DeviceInterface = 5;
    private const int NotifyWindowHandle = 0;
    private static readonly Guid _monitorInterface = new("E6F07B5F-EE97-4A90-B076-33F57BF4EAA7");
    private readonly HwndSource _source;
    private readonly Action<bool> _changed;
    private IntPtr _registration;

    internal MonitorNotifications(HwndSource source, Action<bool> changed)
    {
        _source = source;
        _changed = changed;
        var filter = new DeviceInterfaceFilter
        {
            Size = Marshal.SizeOf<DeviceInterfaceFilter>(),
            Type = DeviceInterface,
            Class = _monitorInterface
        };
        _registration = RegisterDeviceNotificationW(source.Handle, ref filter, NotifyWindowHandle);
        if (_registration == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "ディスプレイの着脱通知を登録できません。");
        }

        source.AddHook(OnMessage);
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == DeviceChangeMessage && wParam.ToInt64() is DeviceArrival or DeviceRemovalComplete && IsMonitor(lParam))
        {
            _changed(true);
        }

        return IntPtr.Zero;
    }

    private static bool IsMonitor(IntPtr data) =>
        data != IntPtr.Zero && Marshal.ReadInt32(data) >= Marshal.SizeOf<DeviceInterfaceFilter>() &&
        Marshal.PtrToStructure<DeviceInterfaceFilter>(data) is { Type: DeviceInterface } device && device.Class == _monitorInterface;

    public void Dispose()
    {
        if (_registration == IntPtr.Zero)
        {
            return;
        }

        _source.RemoveHook(OnMessage);
        UnregisterDeviceNotification(_registration);
        _registration = IntPtr.Zero;
    }

    // DEV_BROADCAST_DEVICEINTERFACE_W。名前は登録には不要で、通知側では可変長になる。
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterfaceFilter
    {
        internal int Size;
        internal int Type;
        internal int Reserved;
        internal Guid Class;
        internal ushort Name;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr RegisterDeviceNotificationW(IntPtr recipient, ref DeviceInterfaceFilter filter, int flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterDeviceNotification(IntPtr registration);
}
