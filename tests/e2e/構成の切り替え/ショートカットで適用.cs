using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using DisPreset.View;
using Xunit;
using MenuItem = System.Windows.Controls.MenuItem;

namespace DisPreset.E2eTests;

internal static class ShortcutScenario
{
    private const int Alt = 0x0001;
    private const int Control = 0x0002;
    private const int TopRowZeroKey = 0x30;

    internal static async Task RunAsync(string file)
    {
        // 分岐条件
        var displays = new SimulatedDisplays();
        var store = new PresetStore(file);
        store.Put(new Preset("作業", displays.Full), null);
        store.Put(new Preset("会議", displays.Full), null);
        using var host = new HwndSource(new HwndSourceParameters("DisPreset.E2eTests") { WindowStyle = 0 });
        bool TryRegister(int digit) => RegisterHotKey(host.Handle, digit, Alt | Control, (uint)(TopRowZeroKey + digit));
        void Unregister(int digit) => Assert.True(UnregisterHotKey(host.Handle, digit));

        var keys = Enumerable.Range(0, 10).Where(TryRegister).Take(2).ToArray();
        Assert.Equal(2, keys.Length);
        var available = keys[0];
        var occupied = keys[1];
        Unregister(available);

        // 手順1
        var window = new MainWindow(store, displays, () => displays.Connected) { ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        window.Presets.SelectedIndex = 0;
        SelectShortcut(window, available);
        var shortcutLabel = $"Ctrl + Alt + {available}";
        Assert.Equal(shortcutLabel, window.ShortcutCaption.Text);
        Assert.False(TryRegister(available));
        Assert.Equal(available, ReadAssignment(file));
        var trayItem = window.Tray.Menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "作業");
        Assert.Equal(shortcutLabel, trayItem.ShortcutKeyDisplayString);

        // 手順2
        SelectShortcut(window, occupied);
        Assert.Contains("別の数字", window.Status.Text, StringComparison.Ordinal);
        Assert.Equal(available, ReadAssignment(file));
        window.Presets.SelectedIndex = 1;
        Program.Click(window.Shortcut);
        Assert.False(FindItem(window, available).IsEnabled);
        window.Shortcut.ContextMenu.IsOpen = false;
        Exit(window);
        Assert.True(TryRegister(available));

        // 起動時にほかのアプリが先に登録していた場合も保存済みの設定を維持する。
        var blockedStore = new PresetStore(file);
        var blocked = new MainWindow(blockedStore, displays, () => displays.Connected);
        blocked.StartInTray();
        Assert.Contains("使用不可", blockedStore.Items[0].ShortcutLabel, StringComparison.Ordinal);
        await NotifyAsync(blocked, available);
        Assert.Equal(0, displays.Commits);
        Assert.Equal(available, ReadAssignment(file));
        Exit(blocked);
        Unregister(available);

        // 手順3
        var tray = new MainWindow(new PresetStore(file), displays, () => displays.Connected) { ShowActivated = false };
        tray.StartInTray();
        Assert.False(tray.IsVisible);
        Assert.False(TryRegister(available));
        await NotifyAsync(tray, available);
        Assert.Equal(1, displays.Commits);
        Assert.Equal("作業", tray.RestoreTarget.Text);
        Assert.False(tray.IsVisible);

        // 受け入れ条件
        tray.Tray.Menu.Items.OfType<ToolStripMenuItem>().First().PerformClick();
        tray.UpdateLayout();
        tray.Presets.SelectedIndex = 0;
        SelectShortcut(tray, null);
        Assert.Null(ReadAssignment(file));
        Assert.True(TryRegister(available));
        await NotifyAsync(tray, available);
        Assert.Equal(1, displays.Commits);
        Exit(tray);
        Unregister(available);
        Unregister(occupied);
        Console.WriteLine("ショートカットの設定・競合回避・サインイン時の復元と常駐中の切り替え・解除 OK");
    }

    private static void Exit(MainWindow window) =>
        window.Tray.Menu.Items.OfType<ToolStripMenuItem>().Last().PerformClick();

    private static int? ReadAssignment(string file)
    {
        var store = new PresetStore(file);
        store.Load();
        return store.Items[0].ShortcutDigit;
    }

    private static void SelectShortcut(MainWindow window, int? digit)
    {
        Program.Click(window.Shortcut);
        var menu = window.Shortcut.ContextMenu;
        var item = FindItem(window, digit);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    private static MenuItem FindItem(MainWindow window, int? digit) =>
        window.Shortcut.ContextMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, digit));

    // キー入力を他のアプリに送らず、テスト対象の HWND にだけ WM_HOTKEY を送る。
    private static async Task NotifyAsync(MainWindow window, int digit)
    {
        const int hotKey = 0x0312;
        const int firstId = 0x5D00;
        var handle = new WindowInteropHelper(window).Handle;
        SendMessageW(handle, hotKey, new IntPtr(firstId + digit), new IntPtr(((TopRowZeroKey + digit) << 16) | Alt | Control));
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
