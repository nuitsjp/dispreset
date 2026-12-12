using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DisPreset.Windows;

internal sealed class PresetHotKeys : IDisposable
{
    private const int HotKeyMessage = 0x0312;
    private const int FirstHotKeyId = 0x5D00;
    private const uint ZeroKey = 0x30;
    private const uint Alt = 0x0001;
    private const uint Control = 0x0002;
    private const uint Shift = 0x0004;
    private const uint NoRepeat = 0x4000;
    private readonly HwndSource _source;
    private readonly Action<int> _pressed;
    private readonly bool[] _registered = new bool[10];
    private bool _disposed;

    internal PresetHotKeys(HwndSource source, Action<int> pressed)
    {
        _source = source;
        _pressed = pressed;
        source.AddHook(OnMessage);
        source.Disposed += SourceDisposed;
    }

    internal bool TryRegister(int digit)
    {
        if (_disposed || (uint)digit >= _registered.Length)
        {
            return false;
        }

        // 同じ HWND と ID で RegisterHotKey を重ねると、元の登録も残る。
        if (!_registered[digit])
        {
            _registered[digit] = RegisterHotKey(
                _source.Handle, FirstHotKeyId + digit, Alt | Control | Shift | NoRepeat, ZeroKey + (uint)digit);
        }

        return _registered[digit];
    }

    internal void Unregister(int digit)
    {
        if ((uint)digit < _registered.Length && _registered[digit])
        {
            _registered[digit] = false;
            var handle = _source.Handle;
            if (handle != IntPtr.Zero)
            {
                UnregisterHotKey(handle, FirstHotKeyId + digit);
            }
        }
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var id = wParam.ToInt64();
        if (message == HotKeyMessage && id >= FirstHotKeyId && id < FirstHotKeyId + _registered.Length)
        {
            var digit = (int)id - FirstHotKeyId;
            if (_registered[digit])
            {
                handled = true;
                _source.Dispatcher.InvokeAsync(() =>
                {
                    if (_registered[digit])
                    {
                        _pressed(digit);
                    }
                });
            }
        }

        return IntPtr.Zero;
    }

    private void SourceDisposed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _source.Disposed -= SourceDisposed;
        _source.RemoveHook(OnMessage);
        for (var digit = 0; digit < _registered.Length; digit++)
        {
            Unregister(digit);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
