using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using DisPreset.View;
using DisPreset.Windows;
using Xunit;
using ToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;

namespace DisPreset.E2eTests;

internal static class SignInScenario
{
    internal static void Run(string file)
    {
        // 開始条件
        var displays = new SimulatedDisplays();
        var startup = new SimulatedStartup();
        var store = new PresetStore(file);
        store.Put(new Preset("会議", displays.Full), null);
        var first = new MainWindow(store, displays, () => displays.Connected, startup) { ShowActivated = false };
        first.Show();
        first.UpdateLayout();
        Assert.False(first.SignInEnabled.IsChecked);

        // 手順1
        first.SignInEnabled.IsChecked = true;
        first.SignInEnabled.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(startup.Enabled);
        first.Tray.Menu.Items.OfType<ToolStripMenuItem>().Last().PerformClick();

        // 手順2
        var tray = new MainWindow(new PresetStore(file), displays, () => displays.Connected, startup) { ShowActivated = false };
        tray.StartInTray();
        Assert.False(tray.IsVisible);
        Assert.True(tray.SignInEnabled.IsChecked);
        Assert.Equal(0, displays.Commits);
        var items = tray.Tray.Menu.Items.OfType<ToolStripMenuItem>().ToArray();
        Assert.Single(items, item => item.Text == "会議").PerformClick();
        Assert.Equal(1, displays.Commits);
        Assert.False(tray.IsVisible);

        // 手順3
        items[0].PerformClick();
        tray.UpdateLayout();
        Assert.True(tray.IsVisible);
        Assert.Single(tray.Presets.Items);
        Assert.Equal(displays.Full.Displays.Length, tray.Displays.Items.Count);
        tray.SignInEnabled.IsChecked = false;
        tray.SignInEnabled.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // 受け入れ条件
        Assert.False(startup.Enabled);
        Assert.True(tray.IsVisible);
        Assert.Equal(1, displays.Commits);
        items[items.Length - 1].PerformClick();
        Console.WriteLine("自動起動のオン・非表示で起動・トレイからの適用と表示・オフ OK");
    }

    private sealed class SimulatedStartup : ISignInStartup
    {
        public bool Enabled { get; set; }
    }
}
